using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameLauncher.App.ViewModels;

/// <summary>Uma miniatura na fileira de screenshots da página de detalhes.</summary>
public class ScreenshotThumbnailViewModel
{
    public string FilePath { get; }
    public ImageSource? Thumbnail { get; }

    public ScreenshotThumbnailViewModel(string filePath)
    {
        FilePath = filePath;
        Thumbnail = LoadThumbnail(filePath);
    }

    private static ImageSource? LoadThumbnail(string filePath)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            // Screenshots são full-res; decodificar só a largura de miniatura
            // evita carregar cada imagem inteira na memória à toa.
            bitmap.DecodePixelWidth = 320;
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
