using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Penguin.App.Infrastructure;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Penguin.Infrastructure.Diagnostics;
using Penguin.Infrastructure.Screenshots;

namespace Penguin.App.ViewModels;

/// <summary>
/// Galeria de screenshots ("Memórias") de todos os jogos, fora da página
/// de detalhes -- busca por jogo, agrupado por jogo (mais recente
/// primeiro), com um visualizador em tela cheia dentro do próprio app
/// (clique numa miniatura) e navegação entre as fotos visíveis no momento.
/// </summary>
public class MemoriesViewModel : ObservableObject
{
    private readonly IGameRepository _gameRepository;
    private readonly IScreenshotRepository _screenshotRepository;

    private List<GameMemoryGroupViewModel> _allGroups = new();

    public ObservableCollection<GameMemoryGroupViewModel> Groups { get; } = new();

    public RelayCommand<MemoryScreenshotViewModel> OpenViewerCommand { get; }
    public RelayCommand CloseViewerCommand { get; }
    public RelayCommand PreviousCommand { get; }
    public RelayCommand NextCommand { get; }

    /// <summary>Botão "Atualizar" -- recarrega do banco na hora, sem precisar trocar de aba e voltar (que já recarrega sozinho, ver ShellViewModel).</summary>
    public RelayCommand RefreshCommand { get; }

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            SetField(ref _searchText, value);
            ApplyFilter();
        }
    }

    /// <summary>True quando não existe NENHUMA screenshot no app inteiro ainda -- distingue de "a busca não achou nada" (ver HasNoSearchResults).</summary>
    public bool HasNoScreenshotsAtAll => _allGroups.Count == 0;

    /// <summary>True quando existem screenshots, mas a busca atual não bateu com nenhum jogo.</summary>
    public bool HasNoSearchResults => _allGroups.Count > 0 && Groups.Count == 0;

    private MemoryScreenshotViewModel? _selectedScreenshot;
    public MemoryScreenshotViewModel? SelectedScreenshot
    {
        get => _selectedScreenshot;
        private set
        {
            // Solta a full-res da foto que está deixando de ser exibida
            // ANTES de trocar -- ponto único por onde a foto aberta no
            // visualizador muda (seta, trocar de foto, fechar), então
            // cobre os três casos sem precisar duplicar em cada um (ver
            // MemoryScreenshotViewModel.UnloadFullImage).
            if (!ReferenceEquals(_selectedScreenshot, value))
                _selectedScreenshot?.UnloadFullImage();

            SetField(ref _selectedScreenshot, value);
            RaisePropertyChanged(nameof(IsViewerOpen));
            RaisePropertyChanged(nameof(CanGoToPrevious));
            RaisePropertyChanged(nameof(CanGoToNext));
        }
    }

    public bool IsViewerOpen => SelectedScreenshot is not null;

    public bool CanGoToPrevious => SelectedScreenshot is not null && FlatIndexOf(SelectedScreenshot) > 0;
    public bool CanGoToNext => SelectedScreenshot is not null && FlatIndexOf(SelectedScreenshot) < FlatVisibleScreenshots.Count - 1;

    public MemoriesViewModel(IGameRepository gameRepository, IScreenshotRepository screenshotRepository)
    {
        _gameRepository = gameRepository;
        _screenshotRepository = screenshotRepository;

        OpenViewerCommand = new RelayCommand<MemoryScreenshotViewModel>(vm => SelectedScreenshot = vm);
        CloseViewerCommand = new RelayCommand(() => SelectedScreenshot = null);
        PreviousCommand = new RelayCommand(() => Navigate(-1));
        NextCommand = new RelayCommand(() => Navigate(1));
        RefreshCommand = new RelayCommand(Refresh);

        Load();
    }

    /// <summary>
    /// Recarrega tudo do banco -- chamado toda vez que a aba Memórias é
    /// aberta (ver ShellViewModel), não só na primeira vez, pra mostrar
    /// screenshots tiradas depois que o app abriu sem precisar reiniciar.
    /// </summary>
    public void Refresh() => Load();

    private void Load()
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var allScreenshots = _screenshotRepository.GetAll();

        // A checagem de órfãos (arquivo apagado manualmente do disco) fica
        // pra depois, em background (ver CleanupOrphansAsync) -- rodar
        // File.Exists síncrono pra cada screenshot aqui (centenas, no caso
        // de uma biblioteca grande) travava a UI por um instante toda vez
        // que a galeria abria, mesmo com as miniaturas já cacheadas.
        _allGroups = allScreenshots
            .Where(s => games.ContainsKey(s.GameId))
            .GroupBy(s => s.GameId)
            // A ordem dentro de cada grupo já vem "mais recente primeiro"
            // porque GetAll() ordena por taken_at DESC e GroupBy preserva
            // a ordem original dos itens de cada grupo.
            .Select(g => new GameMemoryGroupViewModel(games[g.Key].Name, g.Select(s => new MemoryScreenshotViewModel(s, games[g.Key].Name))))
            .OrderByDescending(g => g.LatestTakenAt)
            .ToList();

        ApplyFilter();

        _ = CleanupOrphansAsync(allScreenshots);
    }

    /// <summary>
    /// Verifica em background se o arquivo de cada screenshot ainda
    /// existe no disco e remove da tela (e do banco) as que sumiram --
    /// separado de Load() de propósito, pra não bloquear a UI com
    /// centenas de checagens de disco síncronas antes da galeria aparecer
    /// (ver Load()). Silenciosamente não faz nada se a galeria foi
    /// recarregada (Refresh/troca de aba) antes de terminar -- os
    /// screenshots checados aqui já não são os mesmos objetos de
    /// _allGroups nesse caso, então o Contains simplesmente não bate.
    /// </summary>
    private async Task CleanupOrphansAsync(IReadOnlyList<Screenshot> screenshots)
    {
        var orphanIds = await Task.Run(() => screenshots.Where(s => !File.Exists(s.FilePath)).Select(s => s.Id).ToHashSet());
        if (orphanIds.Count == 0)
            return;

        RunOnUiThread(() =>
        {
            foreach (var id in orphanIds)
                _screenshotRepository.Delete(id);

            foreach (var group in _allGroups.ToList())
            {
                foreach (var screenshot in group.Screenshots.Where(s => orphanIds.Contains(s.ScreenshotId)).ToList())
                    group.Screenshots.Remove(screenshot);

                if (group.Screenshots.Count == 0)
                {
                    _allGroups.Remove(group);
                    Groups.Remove(group);
                }
            }

            RaisePropertyChanged(nameof(HasNoScreenshotsAtAll));
            RaisePropertyChanged(nameof(HasNoSearchResults));
        });
    }

    private void ApplyFilter()
    {
        Groups.Clear();

        var matches = string.IsNullOrWhiteSpace(SearchText)
            ? _allGroups
            : _allGroups.Where(g => g.GameName.Contains(SearchText, StringComparison.OrdinalIgnoreCase));

        foreach (var group in matches)
            Groups.Add(group);

        RaisePropertyChanged(nameof(HasNoScreenshotsAtAll));
        RaisePropertyChanged(nameof(HasNoSearchResults));

        // A foto aberta no visualizador pode ter saído da lista filtrada
        // (busca mudou) -- fecha em vez de deixar um estado inconsistente.
        if (SelectedScreenshot is not null && FlatIndexOf(SelectedScreenshot) < 0)
            SelectedScreenshot = null;
    }

    private IReadOnlyList<MemoryScreenshotViewModel> FlatVisibleScreenshots =>
        Groups.SelectMany(g => g.Screenshots).ToList();

    private int FlatIndexOf(MemoryScreenshotViewModel screenshot)
    {
        var flat = FlatVisibleScreenshots;
        for (var i = 0; i < flat.Count; i++)
        {
            if (ReferenceEquals(flat[i], screenshot))
                return i;
        }
        return -1;
    }

    private void Navigate(int direction)
    {
        if (SelectedScreenshot is null)
            return;

        var flat = FlatVisibleScreenshots;
        var index = FlatIndexOf(SelectedScreenshot);
        var newIndex = index + direction;
        if (index >= 0 && newIndex >= 0 && newIndex < flat.Count)
            SelectedScreenshot = flat[newIndex];
    }

    /// <summary>
    /// Persiste a legenda (ou remove, se null/vazio) e atualiza a miniatura
    /// no lugar -- sem recarregar tudo do banco, pra não perder o estado do
    /// visualizador (se estiver aberto nessa mesma foto) nem a busca atual.
    /// </summary>
    public void SetCaption(MemoryScreenshotViewModel screenshot, string? caption)
    {
        _screenshotRepository.SetCaption(screenshot.ScreenshotId, caption);
        screenshot.Caption = caption;
    }

    /// <summary>
    /// Apaga o arquivo do disco (best-effort, igual à limpeza de órfãos em
    /// Load()) e o registro do banco, removendo a miniatura da fileira do
    /// jogo na hora (sem recarregar a galeria inteira). Se o jogo ficar
    /// sem nenhuma screenshot, o grupo inteiro some da grade. Se a
    /// screenshot apagada era a que estava aberta no visualizador, avança
    /// pra próxima (ou a anterior, se era a última) em vez de fechar --
    /// deixa continuar revisando/limpando em sequência. A confirmação com
    /// o usuário é responsabilidade da UI (code-behind), antes de chamar
    /// este método.
    /// </summary>
    public void DeleteScreenshot(MemoryScreenshotViewModel screenshot)
    {
        var wasSelected = ReferenceEquals(SelectedScreenshot, screenshot);
        var index = FlatIndexOf(screenshot);

        TryDeleteFile(screenshot.FilePath);
        _screenshotRepository.Delete(screenshot.ScreenshotId);

        var group = _allGroups.FirstOrDefault(g => g.Screenshots.Contains(screenshot));
        group?.Screenshots.Remove(screenshot);
        if (group is not null && group.Screenshots.Count == 0)
        {
            _allGroups.Remove(group);
            Groups.Remove(group);
        }

        RaisePropertyChanged(nameof(HasNoScreenshotsAtAll));
        RaisePropertyChanged(nameof(HasNoSearchResults));

        if (wasSelected)
        {
            var flat = FlatVisibleScreenshots;
            SelectedScreenshot = flat.Count == 0 ? null : flat[Math.Min(index, flat.Count - 1)];
        }
    }

    /// <summary>
    /// Apaga todas as screenshots marcadas via Ctrl+clique (ver
    /// MemoryScreenshotViewModel.IsSelected) de uma vez, mesmo que estejam
    /// espalhadas entre jogos diferentes -- chamado ao apertar Delete com
    /// pelo menos uma selecionada (ver MemoriesView). A confirmação com o
    /// usuário é responsabilidade da UI (code-behind), antes de chamar
    /// este método.
    /// </summary>
    public void DeleteSelectedScreenshots()
    {
        foreach (var screenshot in FlatVisibleScreenshots.Where(s => s.IsSelected).ToList())
            DeleteScreenshot(screenshot);
    }

    private static void TryDeleteFile(string filePath)
    {
        try
        {
            // Precisa vir ANTES de apagar o original: o nome do arquivo
            // cacheado é derivado da data de modificação dele (ver
            // ScreenshotThumbnailCache), então depois de apagado não daria
            // pra recalcular o mesmo nome e a miniatura ficaria órfã.
            if (File.Exists(filePath))
                ScreenshotThumbnailCache.Remove(ScreenshotThumbnailCache.GetDefaultCacheDirectory(), filePath);

            if (File.Exists(filePath))
                File.Delete(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FileLogger.LogException($"[MemoriesViewModel] Falha ao apagar arquivo '{filePath}'", ex);
        }
    }
}

/// <summary>Todas as screenshots de um mesmo jogo, exibidas juntas na galeria.</summary>
public class GameMemoryGroupViewModel
{
    public GameMemoryGroupViewModel(string gameName, IEnumerable<MemoryScreenshotViewModel> screenshots)
    {
        GameName = gameName;
        var list = screenshots as IReadOnlyList<MemoryScreenshotViewModel> ?? screenshots.ToList();

        // Guardado à parte (não derivado de Screenshots) porque a fileira
        // é populada em lotes (ver ObservableCollectionBatcher) -- se
        // dependesse do primeiro item já estar na coleção, a ordenação dos
        // grupos entre si (feita logo depois de construir todos, ainda
        // antes de qualquer lote ser adicionado) ficaria errada.
        LatestTakenAt = list.Count > 0 ? list[0].TakenAtUtc : DateTime.MinValue;

        // A grade usa WrapPanel (não virtualiza) -- popular tudo de uma
        // vez força o WPF a montar/organizar centenas de elementos visuais
        // numa única passada síncrona, travando a UI. Adicionar em lotes
        // deixa a grade crescer visivelmente em vez de congelar até o fim.
        Screenshots = new ObservableCollection<MemoryScreenshotViewModel>();
        _ = ObservableCollectionBatcher.AddRangeStaggered(Screenshots, list);
    }

    public string GameName { get; }

    /// <summary>ObservableCollection (não IReadOnlyList) pra DeleteScreenshot poder remover um item e a fileira refletir na hora.</summary>
    public ObservableCollection<MemoryScreenshotViewModel> Screenshots { get; }

    /// <summary>Screenshots já vêm ordenadas mais recente primeiro (ver MemoriesViewModel.Load) -- a mais recente do grupo decide a ordem dos grupos entre si.</summary>
    public DateTime LatestTakenAt { get; }
}

/// <summary>Uma screenshot na galeria de Memórias -- miniatura pra grade, imagem em resolução maior (carregada só quando aberta) pro visualizador.</summary>
public class MemoryScreenshotViewModel : ObservableObject
{
    public Guid ScreenshotId { get; }
    public string FilePath { get; }
    public string GameName { get; }
    public DateTime TakenAtUtc { get; }
    public string TakenAtFormatted { get; }

    private ImageSource? _thumbnail;
    /// <summary>
    /// Null até o carregamento em background terminar (ver construtor) --
    /// a miniatura "aparece" na tela assim que fica pronta, em vez de
    /// travar a UI decodificando todas de uma vez de forma síncrona
    /// (galerias com centenas de screenshots sentiam isso na pele).
    /// </summary>
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        private set => SetField(ref _thumbnail, value);
    }

    private ImageSource? _fullImage;
    /// <summary>
    /// Carregada sob demanda (só quando o visualizador abre essa foto),
    /// não pra todas as miniaturas da grade -- evita decodificar centenas
    /// de imagens de uma vez. Resolução nativa (decodePixelWidth 0 = sem
    /// limite): o visualizador usa Stretch="Uniform", que reduz a exibição
    /// pra caber na tela sem perder nitidez -- decodificar numa largura
    /// fixa menor que a original perderia detalhe de verdade, diferente
    /// do redimensionamento em tela (que é só exibição). Só uma foto fica
    /// decodificada em resolução nativa por vez (ver UnloadFullImage),
    /// então isso não reintroduz o vazamento de memória.
    /// </summary>
    public ImageSource? FullImage => _fullImage ??= LoadImage(FilePath, decodePixelWidth: 0);

    /// <summary>Resolução nativa da imagem ("1920×1080"), exibida junto com data/legenda no visualizador -- calculada da mesma FullImage já decodificada, sem custo extra.</summary>
    public string? Resolution => FullImage is BitmapSource { PixelWidth: > 0, PixelHeight: > 0 } bitmap
        ? $"{bitmap.PixelWidth}×{bitmap.PixelHeight}"
        : null;

    /// <summary>
    /// Solta a imagem em resolução alta da memória -- chamado quando essa
    /// deixa de ser a foto aberta no visualizador (ver
    /// MemoriesViewModel.SelectedScreenshot e CalendarViewModel
    /// .SelectedMemory, que reaproveita esta mesma classe), pra não
    /// acumular uma full-res por foto visitada à medida que se navega
    /// pelas setas. BitmapImage é gerenciado (WPF), não precisa de
    /// Dispose -- só soltar a referência já deixa o GC liberar.
    /// Decodificar de novo se a mesma foto for reaberta é rápido (é só
    /// uma imagem por vez, não centenas).
    /// </summary>
    public void UnloadFullImage() => _fullImage = null;

    private string? _caption;
    /// <summary>Legenda opcional escrita pelo usuário -- ver MemoriesViewModel.SetCaption (quem de fato persiste no banco; aqui é só o valor exibido).</summary>
    public string? Caption
    {
        get => _caption;
        set
        {
            SetField(ref _caption, value);
            RaisePropertyChanged(nameof(HasCaption));
        }
    }

    public bool HasCaption => !string.IsNullOrWhiteSpace(Caption);

    private bool _isSelected;
    /// <summary>Ctrl+clique liga/desliga -- ver MemoriesView.OnThumbnailClick e MemoriesViewModel.DeleteSelectedScreenshots (Delete apaga todas as marcadas de uma vez).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public MemoryScreenshotViewModel(Screenshot screenshot, string gameName)
    {
        ScreenshotId = screenshot.Id;
        FilePath = screenshot.FilePath;
        GameName = gameName;
        TakenAtUtc = screenshot.TakenAt;
        TakenAtFormatted = screenshot.TakenAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        _caption = screenshot.Caption;

        _ = LoadThumbnailAsync();
    }

    /// <summary>
    /// Gera/reaproveita a miniatura cacheada em disco (ver
    /// ScreenshotThumbnailCache) numa thread de background, e só depois
    /// atualiza a propriedade Thumbnail (na thread de UI) -- monta a
    /// grade/galeria inteira na hora, sem travar a UI enquanto as imagens
    /// carregam. Usada tanto pela galeria de Memórias quanto por
    /// "Lembranças" no Calendário (mesma classe, ver CalendarViewModel).
    /// </summary>
    private async Task LoadThumbnailAsync()
    {
        var image = await Task.Run(LoadThumbnailImage);
        RunOnUiThread(() => Thumbnail = image);
    }

    private ImageSource? LoadThumbnailImage()
    {
        if (!File.Exists(FilePath))
            return null;

        try
        {
            var cachedPath = ScreenshotThumbnailCache.GetOrCreate(ScreenshotThumbnailCache.GetDefaultCacheDirectory(), FilePath);
            return LoadImage(cachedPath, decodePixelWidth: 320);
        }
        catch (Exception ex)
        {
            // Cache falhou por algum motivo (ex.: formato exótico que o
            // System.Drawing não abre) -- cai pro caminho antigo,
            // decodificando o original direto. Mais lento, mas nunca
            // deixa a miniatura simplesmente sumir por causa disso.
            FileLogger.LogException($"[MemoryScreenshotViewModel] Falha ao gerar miniatura cacheada de '{FilePath}'", ex);
            return LoadImage(FilePath, decodePixelWidth: 320);
        }
    }

    private static ImageSource? LoadImage(string filePath, int decodePixelWidth)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = decodePixelWidth;
            bitmap.EndInit();
            if (bitmap.CanFreeze) bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
