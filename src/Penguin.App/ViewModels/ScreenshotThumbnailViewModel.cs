using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.Core.Entities;
using Penguin.Infrastructure.Diagnostics;
using Penguin.Infrastructure.Screenshots;

namespace Penguin.App.ViewModels;

/// <summary>
/// Uma miniatura na fileira de screenshots da página de detalhes --
/// mesma ideia de MemoryScreenshotViewModel (galeria de Memórias): dá pra
/// abrir num visualizador em tela cheia dentro do próprio app (ver
/// GameDetailViewModel.OpenScreenshotViewerCommand), com a imagem em
/// resolução maior carregada só quando aberta.
/// </summary>
public class ScreenshotThumbnailViewModel : ObservableObject
{
    public Guid ScreenshotId { get; }

    /// <summary>Tags desta screenshot, mantidas pelo TagCatalog (ver TagCatalog.ApplyTo) -- as etiquetas coloridas da miniatura.</summary>
    public System.Collections.ObjectModel.ObservableCollection<TagViewModel> Tags { get; } = new();
    public string FilePath { get; }
    public DateTime TakenAtUtc { get; }
    public string TakenAtFormatted { get; }

    private ImageSource? _thumbnail;
    /// <summary>
    /// Null até o carregamento em background terminar (ver construtor) --
    /// a miniatura "aparece" na tela assim que fica pronta, em vez de
    /// travar a UI decodificando todas de uma vez de forma síncrona.
    /// </summary>
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        private set => SetField(ref _thumbnail, value);
    }

    private ImageSource? _fullImage;
    /// <summary>
    /// Carregada sob demanda (só quando o visualizador abre essa foto),
    /// não pra todas as miniaturas da fileira -- evita decodificar todas
    /// as screenshots do jogo de uma vez. Resolução nativa (decodePixelWidth
    /// 0 = sem limite): o visualizador usa Stretch="Uniform", que reduz a
    /// exibição pra caber na tela sem perder nitidez -- decodificar numa
    /// largura fixa menor que a original perderia detalhe de verdade,
    /// diferente do redimensionamento em tela (que é só exibição). Só uma
    /// foto fica decodificada em resolução nativa por vez (ver
    /// UnloadFullImage), então isso não reintroduz o vazamento de memória.
    /// </summary>
    public ImageSource? FullImage => _fullImage ??= LoadImage(FilePath, decodePixelWidth: 0);

    /// <summary>Resolução nativa da imagem ("1920×1080"), exibida junto com data/legenda no visualizador -- calculada da mesma FullImage já decodificada, sem custo extra.</summary>
    public string? Resolution => FullImage is BitmapSource { PixelWidth: > 0, PixelHeight: > 0 } bitmap
        ? $"{bitmap.PixelWidth}×{bitmap.PixelHeight}"
        : null;

    /// <summary>
    /// Solta a imagem em resolução alta da memória -- chamado quando essa
    /// deixa de ser a foto aberta no visualizador (ver
    /// GameDetailViewModel.SelectedScreenshot), pra não acumular uma
    /// full-res por foto visitada à medida que se navega pelas setas.
    /// BitmapImage é gerenciado (WPF), não precisa de Dispose -- só soltar
    /// a referência já deixa o GC liberar. Decodificar de novo se a
    /// mesma foto for reaberta é rápido (é só uma imagem por vez, não
    /// centenas).
    /// </summary>
    public void UnloadFullImage() => _fullImage = null;

    private string? _caption;
    /// <summary>Legenda opcional escrita pelo usuário -- ver GameDetailViewModel.SetScreenshotCaption (quem de fato persiste no banco; aqui é só o valor exibido).</summary>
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
    /// <summary>Estrela de favorita -- quem persiste é GameDetailViewModel.ToggleScreenshotFavorite; aqui é só o valor exibido.</summary>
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

    /// <summary>Clique na estrela da miniatura -- o dono da lista (GameDetailViewModel) escuta e persiste.</summary>
    public RelayCommand ToggleFavoriteCommand { get; }

    public event EventHandler? FavoriteToggleRequested;

    private bool _isSelected;
    /// <summary>Ctrl+clique liga/desliga -- ver LibraryView.OnScreenshotThumbnailClick e GameDetailViewModel.DeleteSelectedScreenshots (Delete apaga todas as marcadas de uma vez).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public ScreenshotThumbnailViewModel(Screenshot screenshot)
    {
        ScreenshotId = screenshot.Id;
        FilePath = screenshot.FilePath;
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
    /// atualiza a propriedade Thumbnail (na thread de UI) -- constrói a
    /// fileira inteira de screenshots na hora, sem travar a UI enquanto
    /// as imagens carregam.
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
            FileLogger.LogException($"[ScreenshotThumbnailViewModel] Falha ao gerar miniatura cacheada de '{FilePath}'", ex);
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
            // Screenshots são full-res; decodificar só a largura pedida
            // evita carregar cada imagem inteira na memória à toa.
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
