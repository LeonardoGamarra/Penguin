using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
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
    private readonly TagCatalog _tagCatalog;

    private List<GameMemoryGroupViewModel> _allGroups = new();
    // Reaproveitados entre recargas (Refresh roda a cada abertura da aba): o que já
    // existe fica como está e só o que mudou no banco entra/sai da tela.
    private readonly Dictionary<Guid, GameMemoryGroupViewModel> _groupsByGame = new();
    private Dictionary<Guid, MemoryScreenshotViewModel> _memoryById = new();
    private readonly Dictionary<Guid, TagFilterItem> _filterItems = new();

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
            ApplyFilter(refreshViews: false);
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

            // Ao abrir, congela a lista que a faixa de miniaturas do visualizador mostra.
            if (_selectedScreenshot is null && value is not null)
            {
                _viewerItems = FlatVisibleScreenshots;
                RaisePropertyChanged(nameof(ViewerItems));
            }

            SetField(ref _selectedScreenshot, value);
            RaisePropertyChanged(nameof(IsViewerOpen));
            RaisePropertyChanged(nameof(CanGoToPrevious));
            RaisePropertyChanged(nameof(CanGoToNext));
            RaiseViewerChanged();
        }
    }

    // ---- Contrato do ScreenshotViewer (controle compartilhado por Memórias, Calendário e página do jogo) ----
    private IReadOnlyList<MemoryScreenshotViewModel> _viewerItems = Array.Empty<MemoryScreenshotViewModel>();
    public IReadOnlyList<MemoryScreenshotViewModel> ViewerItems => _viewerItems;

    /// <summary>A foto aberta; o setter existe pra faixa de miniaturas (clicar numa miniatura troca a foto).</summary>
    public object? ViewerCurrent
    {
        get => SelectedScreenshot;
        set
        {
            if (value is MemoryScreenshotViewModel memory)
                SelectedScreenshot = memory;
        }
    }

    public string ViewerGameName => SelectedScreenshot?.GameName ?? string.Empty;
    public string ViewerCounterText
    {
        get
        {
            var index = SelectedScreenshot is null ? -1 : _viewerItems.ToList().IndexOf(SelectedScreenshot);
            return index < 0 ? string.Empty : $"{index + 1} / {_viewerItems.Count}";
        }
    }

    public RelayCommand ViewerCloseCommand => CloseViewerCommand;
    public RelayCommand ViewerPreviousCommand => PreviousCommand;
    public RelayCommand ViewerNextCommand => NextCommand;
    public bool CanViewerGoPrevious => CanGoToPrevious;
    public bool CanViewerGoNext => CanGoToNext;

    private void RaiseViewerChanged()
    {
        RaisePropertyChanged(nameof(ViewerCurrent));
        RaisePropertyChanged(nameof(ViewerGameName));
        RaisePropertyChanged(nameof(ViewerCounterText));
        RaisePropertyChanged(nameof(CanViewerGoPrevious));
        RaisePropertyChanged(nameof(CanViewerGoNext));
    }

    public bool IsViewerOpen => SelectedScreenshot is not null;

    public bool CanGoToPrevious => SelectedScreenshot is not null && FlatIndexOf(SelectedScreenshot) > 0;
    public bool CanGoToNext => SelectedScreenshot is not null && FlatIndexOf(SelectedScreenshot) < FlatVisibleScreenshots.Count - 1;

    public MemoriesViewModel(IGameRepository gameRepository, IScreenshotRepository screenshotRepository, TagCatalog tagCatalog)
    {
        _gameRepository = gameRepository;
        _screenshotRepository = screenshotRepository;
        _tagCatalog = tagCatalog;
        _tagCatalog.Changed += (_, _) => OnTagsChanged();

        RebuildTagFilters();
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
        //
        // As miniaturas e os grupos que já existiam são reaproveitados: abrir
        // a aba de novo só acrescenta/remove o que mudou no banco, em vez de
        // refazer (e redesenhar) a galeria inteira.
        var previousMemories = _memoryById;
        var memories = new Dictionary<Guid, MemoryScreenshotViewModel>();
        var groups = new List<GameMemoryGroupViewModel>();

        foreach (var byGame in allScreenshots.Where(s => games.ContainsKey(s.GameId)).GroupBy(s => s.GameId))
        {
            var name = games[byGame.Key].Name;

            // A ordem dentro de cada grupo já vem "mais recente primeiro"
            // porque GetAll() ordena por taken_at DESC e GroupBy preserva
            // a ordem original dos itens de cada grupo.
            var list = byGame.Select(s =>
            {
                if (!previousMemories.TryGetValue(s.Id, out var memory) || memory.GameName != name)
                    memory = CreateMemory(s, name);
                memories[s.Id] = memory;
                return memory;
            }).ToList();

            if (!_groupsByGame.TryGetValue(byGame.Key, out var group))
                _groupsByGame[byGame.Key] = group = new GameMemoryGroupViewModel(byGame.Key, name, PassesTagFilter);

            group.GameName = name;
            group.Sync(list);
            groups.Add(group);
        }

        var liveGameIds = groups.Select(g => g.GameId).ToHashSet();
        foreach (var gone in _groupsByGame.Keys.Where(id => !liveGameIds.Contains(id)).ToList())
            _groupsByGame.Remove(gone);

        _memoryById = memories;
        _allGroups = groups.OrderByDescending(g => g.LatestTakenAt).ToList();

        ApplyFilter(refreshViews: false);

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
            {
                _screenshotRepository.Delete(id);
                _memoryById.Remove(id);
            }
            _tagCatalog.ForgetScreenshots(orphanIds);

            foreach (var group in _allGroups.ToList())
            {
                foreach (var screenshot in group.Screenshots.Where(s => orphanIds.Contains(s.ScreenshotId)).ToList())
                    group.Remove(screenshot);

                if (group.Screenshots.Count == 0)
                {
                    _allGroups.Remove(group);
                    _groupsByGame.Remove(group.GameId);
                    Groups.Remove(group);
                }
            }

            RaisePropertyChanged(nameof(HasNoScreenshotsAtAll));
            RaisePropertyChanged(nameof(HasNoSearchResults));
        });
    }

    public TagCatalog TagCatalog => _tagCatalog;

    /// <summary>Chips de filtro por tag, um por tag existente -- ligar um mostra só as screenshots que têm ALGUMA das tags ligadas (e as outras somem).</summary>
    public ObservableCollection<TagFilterItem> TagFilters { get; } = new();

    private readonly HashSet<Guid> _activeTagFilterIds = new();
    private bool _clearingFilters;
    private bool HasActiveTagFilter => _activeTagFilterIds.Count > 0;

    private bool _showOnlyFavorites;
    /// <summary>Chip "Favoritas": mostra só as screenshots com estrela (combina com o filtro de tags: precisa passar nos dois).</summary>
    public bool ShowOnlyFavorites
    {
        get => _showOnlyFavorites;
        set
        {
            if (_showOnlyFavorites == value)
                return;

            SetField(ref _showOnlyFavorites, value);
            ApplyFilter(refreshViews: true);
        }
    }

    /// <summary>True se a screenshot passa nos filtros atuais (favoritas e tags; sem filtro ligado, todas passam).</summary>
    private bool PassesTagFilter(MemoryScreenshotViewModel screenshot) =>
        (!ShowOnlyFavorites || screenshot.IsFavorite)
        && (!HasActiveTagFilter || screenshot.Tags.Any(t => _activeTagFilterIds.Contains(t.Id)));

    private MemoryScreenshotViewModel CreateMemory(Screenshot screenshot, string gameName)
    {
        var memory = new MemoryScreenshotViewModel(screenshot, gameName);
        _tagCatalog.ApplyTo(memory.ScreenshotId, memory.Tags);
        memory.SelectionChanged += (_, _) => RaiseSelectionChanged();
        memory.FavoriteToggleRequested += (_, _) => ToggleFavorite(memory);
        return memory;
    }

    /// <summary>
    /// Estrela / menu de contexto: se a clicada faz parte da seleção (Ctrl+clique) vale pra todas as
    /// marcadas, senão só pra ela. O novo valor é o oposto do da clicada.
    /// </summary>
    public void ToggleFavorite(MemoryScreenshotViewModel clicked)
    {
        var favorite = !clicked.IsFavorite;
        var selected = FlatVisibleScreenshots.Where(s => s.IsSelected).ToList();
        var targets = clicked.IsSelected && selected.Count > 0 ? selected : new List<MemoryScreenshotViewModel> { clicked };

        _screenshotRepository.SetFavorite(targets.Select(s => s.ScreenshotId), favorite);
        foreach (var target in targets)
            target.IsFavorite = favorite;

        // Com o chip "Favoritas" ligado, desfavoritar tira a miniatura da tela na hora.
        if (ShowOnlyFavorites)
            ApplyFilter(refreshViews: true);
    }

    /// <summary>Quantas screenshots estão marcadas (Ctrl+clique) -- é o que a barra de seleção mostra.</summary>
    public int SelectedCount => _memoryById.Values.Count(s => s.IsSelected);
    public bool HasSelection => SelectedCount > 0;

    public string SelectedLabel => SelectedCount == 0
        ? Loc.Instance["Memories_SelectedNone"]
        : SelectedCount == 1
        ? Loc.Instance["Memories_SelectedOne"]
        : Loc.Instance.Format("Memories_SelectedManyFormat", SelectedCount);

    private void RaiseSelectionChanged()
    {
        RaisePropertyChanged(nameof(SelectedCount));
        RaisePropertyChanged(nameof(HasSelection));
        RaisePropertyChanged(nameof(SelectedLabel));
    }

    /// <summary>Ids das screenshots marcadas -- alvo do "+ Adicionar tag" da barra de seleção.</summary>
    public IReadOnlyList<Guid> GetSelectedIds() =>
        _memoryById.Values.Where(s => s.IsSelected).Select(s => s.ScreenshotId).ToList();

    private MemoryScreenshotViewModel? _selectionAnchor;

    /// <summary>Ctrl+clique: liga/desliga a screenshot e a torna o ponto de partida de um Ctrl+Shift+clique.</summary>
    public void ToggleSelection(MemoryScreenshotViewModel screenshot)
    {
        screenshot.IsSelected = !screenshot.IsSelected;
        _selectionAnchor = screenshot;
    }

    /// <summary>Ctrl+Shift+clique: marca todas as screenshots visíveis entre o último ponto de clique e esta (na ordem da tela, inclusive as duas). Sem ponto anterior, só marca esta.</summary>
    public void SelectRange(MemoryScreenshotViewModel screenshot)
    {
        var flat = FlatVisibleScreenshots;
        var from = _selectionAnchor is null ? -1 : flat.ToList().IndexOf(_selectionAnchor);
        var to = flat.ToList().IndexOf(screenshot);
        if (from < 0 || to < 0)
        {
            ToggleSelection(screenshot);
            return;
        }

        for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
            flat[i].IsSelected = true;
    }

    public void ClearSelection()
    {
        foreach (var screenshot in _memoryById.Values.Where(s => s.IsSelected).ToList())
            screenshot.IsSelected = false;
    }

    private bool _isDeleteMode;
    /// <summary>Modo "apagar tag": enquanto ligado, clicar numa tag a apaga (em vez de filtrar/aplicar). Esc, clicar de novo no botão ou fora cancela.</summary>
    public bool IsDeleteMode
    {
        get => _isDeleteMode;
        set
        {
            if (_isDeleteMode == value)
                return;

            SetField(ref _isDeleteMode, value);
            RaisePropertyChanged(nameof(DeleteModeLabel));
        }
    }

    public string DeleteModeLabel => Loc.Instance[IsDeleteMode ? "Memories_DeleteTagCancel" : "Memories_DeleteTag"];

    /// <summary>Apaga a tag (e as ligações dela); o modo apagar continua ligado pra apagar outras em sequência.</summary>
    public void DeleteTag(TagFilterItem item)
    {
        _tagCatalog.Delete(item.Tag);
    }

    /// <summary>True enquanto nenhum filtro de tag está ligado -- é o chip "Todas" aceso.</summary>
    public bool AllTagsActive => !HasActiveTagFilter;

    /// <summary>Chip "Todas": desliga todos os filtros de tag.</summary>
    public void ClearTagFilters()
    {
        _clearingFilters = true;
        try
        {
            foreach (var item in TagFilters.Where(f => f.IsActive).ToList())
                item.IsActive = false;
        }
        finally
        {
            _clearingFilters = false;
        }

        ApplyFilter(refreshViews: true);
    }

    /// <summary>Tag criada/renomeada/recolorida/apagada, ou ligada/desligada de screenshots: atualiza as tags de cada miniatura, os chips de filtro e a lista visível.</summary>
    private void OnTagsChanged()
    {
        // Só atualiza o que mudou: as etiquetas de cada miniatura (coleções
        // pequenas, no lugar), os chips (um por tag, reaproveitados) e, se há
        // filtro de tags ligado, quais miniaturas cada fileira mostra. Nunca
        // refaz a lista de grupos -- era isso que travava a tela.
        foreach (var screenshot in _memoryById.Values)
            _tagCatalog.ApplyTo(screenshot.ScreenshotId, screenshot.Tags);

        var droppedActiveFilter = RebuildTagFilters();
        ApplyFilter(refreshViews: droppedActiveFilter || HasActiveTagFilter);
    }

    /// <summary>Alinha os chips com o catálogo reaproveitando os existentes (por tag) e descartando filtros de tags apagadas. True se algum filtro ligado deixou de existir.</summary>
    private bool RebuildTagFilters()
    {
        var existingIds = _tagCatalog.Tags.Select(t => t.Id).ToHashSet();
        var droppedActive = _activeTagFilterIds.RemoveWhere(id => !existingIds.Contains(id)) > 0;

        foreach (var goneId in _filterItems.Keys.Where(id => !existingIds.Contains(id)).ToList())
            _filterItems.Remove(goneId);

        var desired = new List<TagFilterItem>();
        foreach (var tag in _tagCatalog.Tags)
        {
            if (!_filterItems.TryGetValue(tag.Id, out var item))
            {
                item = new TagFilterItem(tag, _activeTagFilterIds.Contains(tag.Id));
                var created = item;
                item.ActiveChanged += (_, _) =>
                {
                    if (created.IsActive) _activeTagFilterIds.Add(created.Tag.Id);
                    else _activeTagFilterIds.Remove(created.Tag.Id);

                    if (!_clearingFilters)
                        ApplyFilter(refreshViews: true);
                };
                _filterItems[tag.Id] = item;
            }
            desired.Add(item);
        }

        ObservableCollectionBatcher.SyncOrdered(TagFilters, desired);
        return droppedActive;
    }


    /// <summary>Quais screenshots um clique direito atinge: todas as marcadas (Ctrl+clique) se a clicada faz parte da seleção; senão só a clicada.</summary>
    public IReadOnlyList<Guid> GetTagTargets(MemoryScreenshotViewModel clicked)
    {
        var selected = FlatVisibleScreenshots.Where(s => s.IsSelected).ToList();
        var targets = clicked.IsSelected && selected.Count > 0 ? selected : new List<MemoryScreenshotViewModel> { clicked };
        return targets.Select(s => s.ScreenshotId).ToList();
    }

    /// <summary>
    /// Decide quais grupos aparecem (busca por jogo + filtro de tags) e
    /// ajusta Groups no lugar, sem esvaziar. refreshViews: reavalia o filtro
    /// de tags dentro de cada fileira (só as que de fato mudam são redesenhadas).
    /// </summary>
    private void ApplyFilter(bool refreshViews = true)
    {
        RaisePropertyChanged(nameof(AllTagsActive));

        if (refreshViews)
        {
            foreach (var group in _allGroups)
                group.RefreshTagFilter();
        }

        IEnumerable<GameMemoryGroupViewModel> matches = string.IsNullOrWhiteSpace(SearchText)
            ? _allGroups
            : _allGroups.Where(g => g.GameName.Contains(SearchText, StringComparison.OrdinalIgnoreCase));

        if (HasActiveTagFilter || ShowOnlyFavorites)
            matches = matches.Where(g => g.Screenshots.Any(PassesTagFilter));

        ObservableCollectionBatcher.SyncOrdered(Groups, matches.ToList());

        RaisePropertyChanged(nameof(HasNoScreenshotsAtAll));
        RaisePropertyChanged(nameof(HasNoSearchResults));

        // A foto aberta no visualizador pode ter saído da lista filtrada
        // (busca mudou) -- fecha em vez de deixar um estado inconsistente.
        if (SelectedScreenshot is not null && FlatIndexOf(SelectedScreenshot) < 0)
            SelectedScreenshot = null;
    }

    private IReadOnlyList<MemoryScreenshotViewModel> FlatVisibleScreenshots =>
        Groups.SelectMany(g => g.Screenshots).Where(PassesTagFilter).ToList();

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
        _tagCatalog.ForgetScreenshots(new[] { screenshot.ScreenshotId });

        _memoryById.Remove(screenshot.ScreenshotId);
        RaiseSelectionChanged();
        var group = _allGroups.FirstOrDefault(g => g.Screenshots.Contains(screenshot));
        group?.Remove(screenshot);
        if (group is not null && group.Screenshots.Count == 0)
        {
            _allGroups.Remove(group);
            _groupsByGame.Remove(group.GameId);
            Groups.Remove(group);
        }

        RaisePropertyChanged(nameof(HasNoScreenshotsAtAll));
        RaisePropertyChanged(nameof(HasNoSearchResults));

        if (IsViewerOpen)
        {
            _viewerItems = FlatVisibleScreenshots;
            RaisePropertyChanged(nameof(ViewerItems));
        }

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
public class GameMemoryGroupViewModel : ObservableObject
{
    private readonly Func<MemoryScreenshotViewModel, bool>? _tagFilter;
    private int _visibleVersion;

    /// <summary>Grupo "solto" (Calendário): já nasce com as screenshots, sem filtro de tags.</summary>
    public GameMemoryGroupViewModel(string gameName, IEnumerable<MemoryScreenshotViewModel> screenshots)
        : this(Guid.Empty, gameName, null)
    {
        Sync(screenshots as IReadOnlyList<MemoryScreenshotViewModel> ?? screenshots.ToList());
    }

    /// <summary>Grupo de Memórias: vive entre recargas e é atualizado por Sync; tagFilter esconde (só na tela) as que não passam.</summary>
    public GameMemoryGroupViewModel(Guid gameId, string gameName, Func<MemoryScreenshotViewModel, bool>? tagFilter)
    {
        GameId = gameId;
        _gameName = gameName;
        _tagFilter = tagFilter;
    }

    public Guid GameId { get; }

    private string _gameName;
    public string GameName
    {
        get => _gameName;
        set => SetField(ref _gameName, value);
    }

    /// <summary>Todas as screenshots do jogo (fonte da verdade: apagar, órfãs e contagem mexem aqui).</summary>
    public ObservableCollection<MemoryScreenshotViewModel> Screenshots { get; } = new();

    /// <summary>
    /// O que a fileira de fato desenha: Screenshots depois do filtro de tags.
    /// Coleção própria, ajustada em lotes (a grade usa WrapPanel, que não
    /// virtualiza -- mostrar centenas de miniaturas de uma vez, como ao
    /// voltar pra "Todas", travava a UI numa única passada de layout).
    /// </summary>
    public ObservableCollection<MemoryScreenshotViewModel> VisibleScreenshots { get; } = new();

    /// <summary>Screenshots já vêm ordenadas mais recente primeiro (ver MemoriesViewModel.Load) -- a mais recente do grupo decide a ordem dos grupos entre si.</summary>
    public DateTime LatestTakenAt { get; private set; }

    /// <summary>Deixa o grupo com exatamente estas screenshots, na ordem dada (mais recente primeiro), mexendo só no que mudou.</summary>
    public void Sync(IReadOnlyList<MemoryScreenshotViewModel> desired)
    {
        LatestTakenAt = desired.Count > 0 ? desired[0].TakenAtUtc : DateTime.MinValue;
        ObservableCollectionBatcher.SyncOrdered(Screenshots, desired);
        RefreshTagFilter();
    }

    /// <summary>Tira a screenshot do grupo e da fileira na hora (apagar, órfã).</summary>
    public void Remove(MemoryScreenshotViewModel screenshot)
    {
        Screenshots.Remove(screenshot);
        VisibleScreenshots.Remove(screenshot);
    }

    /// <summary>Reavalia o filtro de tags e ajusta a fileira (o que sai, sai na hora; o que entra, em lotes).</summary>
    public void RefreshTagFilter()
    {
        var desired = _tagFilter is null ? Screenshots.ToList() : Screenshots.Where(_tagFilter).ToList();
        if (desired.SequenceEqual(VisibleScreenshots))
            return;

        var version = ++_visibleVersion;
        _ = ObservableCollectionBatcher.SyncOrderedStaggered(VisibleScreenshots, desired, () => version != _visibleVersion);
    }
}

/// <summary>Uma screenshot na galeria de Memórias -- miniatura pra grade, imagem em resolução maior (carregada só quando aberta) pro visualizador.</summary>
public class MemoryScreenshotViewModel : ObservableObject
{
    public Guid ScreenshotId { get; }

    /// <summary>Tags desta screenshot, mantidas pelo TagCatalog (ver TagCatalog.ApplyTo) -- é o que as miniaturas desenham como etiquetas coloridas.</summary>
    public ObservableCollection<TagViewModel> Tags { get; } = new();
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

    private bool _isFavorite;
    /// <summary>Estrela de favorita -- quem persiste é o ViewModel dono (Memórias/Calendário, via FavoriteToggleRequested); aqui é só o valor exibido.</summary>
    public bool IsFavorite
    {
        get => _isFavorite;
        set
        {
            SetField(ref _isFavorite, value);
            RaisePropertyChanged(nameof(FavoriteMenuText));
        }
    }

    /// <summary>Texto do item de menu / dica da estrela -- muda de sentido conforme o estado.</summary>
    public string FavoriteMenuText => Loc.Instance[IsFavorite ? "Game_RemoveFavorite" : "Game_AddFavorite"];

    /// <summary>Clique na estrela da miniatura -- o ViewModel dono escuta e persiste.</summary>
    public RelayCommand ToggleFavoriteCommand { get; }

    public event EventHandler? FavoriteToggleRequested;

    private bool _isSelected;
    /// <summary>Ctrl+clique liga/desliga -- ver MemoriesView.OnThumbnailClick e MemoriesViewModel.DeleteSelectedScreenshots (Delete apaga todas as marcadas de uma vez).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
                return;

            SetField(ref _isSelected, value);
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Disparado quando IsSelected muda -- a barra de seleção das Memórias conta as marcadas a partir daqui.</summary>
    public event EventHandler? SelectionChanged;

    public MemoryScreenshotViewModel(Screenshot screenshot, string gameName)
    {
        ScreenshotId = screenshot.Id;
        FilePath = screenshot.FilePath;
        GameName = gameName;
        TakenAtUtc = screenshot.TakenAt;
        TakenAtFormatted = screenshot.TakenAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        _caption = screenshot.Caption;
        _isFavorite = screenshot.IsFavorite;
        ToggleFavoriteCommand = new RelayCommand(() => FavoriteToggleRequested?.Invoke(this, EventArgs.Empty));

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
