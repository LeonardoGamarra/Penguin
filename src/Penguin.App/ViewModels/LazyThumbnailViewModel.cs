using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Penguin.App.Infrastructure;
using Penguin.Infrastructure.Diagnostics;
using Penguin.Infrastructure.Screenshots;

namespace Penguin.App.ViewModels;

/// <summary>
/// Miniatura de screenshot que só existe na memória enquanto alguém precisa dela (ver IThumbnailLease). Antes, cada
/// screenshot decodificava a própria miniatura assim que era criada: com ~1500 screenshots isso eram ~350 MB de
/// bitmaps parados, mesmo sem a galeria aberta. Agora a galeria "pega" a miniatura quando ela está perto da área
/// visível (ver LazyThumbnails) e a "solta" quando sai; a decodificação sai do cache em disco (ScreenshotThumbnailCache),
/// então carregar de novo é rápido.
/// </summary>
public abstract class LazyThumbnailViewModel : ObservableObject, IThumbnailLease
{
    public abstract string FilePath { get; }

    private ImageSource? _thumbnail;
    /// <summary>Null enquanto ninguém a pegou (ou até o carregamento em background terminar).</summary>
    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        private set => SetField(ref _thumbnail, value);
    }

    private int _thumbnailUsers;
    private int _thumbnailVersion;

    public void AcquireThumbnail()
    {
        if (++_thumbnailUsers == 1 && _thumbnail is null)
            _ = LoadThumbnailAsync();
    }

    public void ReleaseThumbnail()
    {
        if (_thumbnailUsers == 0)
            return;

        if (--_thumbnailUsers == 0)
        {
            _thumbnailVersion++; // um carregamento em andamento deixa de valer
            Thumbnail = null;
        }
    }

    private async Task LoadThumbnailAsync()
    {
        var version = ++_thumbnailVersion;
        var image = await Task.Run(LoadThumbnailImage);
        RunOnUiThread(() =>
        {
            if (version == _thumbnailVersion && _thumbnailUsers > 0)
                Thumbnail = image;
        });
    }

    private ImageSource? LoadThumbnailImage()
    {
        if (!File.Exists(FilePath))
            return null;

        try
        {
            var cachedPath = ScreenshotThumbnailCache.GetOrCreate(ScreenshotThumbnailCache.GetDefaultCacheDirectory(), FilePath);
            return LoadBitmap(cachedPath, decodePixelWidth: 320);
        }
        catch (Exception ex)
        {
            // Cache falhou por algum motivo (ex.: formato exótico que o System.Drawing não abre) -- cai pro caminho antigo,
            // decodificando o original direto. Mais lento, mas nunca deixa a miniatura simplesmente sumir por causa disso.
            FileLogger.LogException($"[LazyThumbnailViewModel] Falha ao gerar miniatura cacheada de '{FilePath}'", ex);
            return LoadBitmap(FilePath, decodePixelWidth: 320);
        }
    }

    private static ImageSource? LoadBitmap(string filePath, int decodePixelWidth)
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
