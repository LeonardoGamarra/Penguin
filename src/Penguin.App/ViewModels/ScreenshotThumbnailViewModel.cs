using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Penguin.App.Infrastructure;
using Penguin.Core.Entities;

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
    public string FilePath { get; }
    public DateTime TakenAtUtc { get; }
    public string TakenAtFormatted { get; }
    public ImageSource? Thumbnail { get; }

    private ImageSource? _fullImage;
    /// <summary>Carregada sob demanda (só quando o visualizador abre essa foto), não pra todas as miniaturas da fileira -- evita decodificar todas as screenshots do jogo em resolução alta de uma vez.</summary>
    public ImageSource? FullImage => _fullImage ??= LoadImage(FilePath, decodePixelWidth: 1920);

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
        Thumbnail = LoadImage(FilePath, decodePixelWidth: 320);
        _caption = screenshot.Caption;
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
