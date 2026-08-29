using System.Drawing;
using System.Drawing.Imaging;
using Penguin.Infrastructure.Screenshots;
using Xunit;

namespace Penguin.Tests;

public class ScreenshotThumbnailCacheTests : IDisposable
{
    private readonly string _originalDir = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-orig-{Guid.NewGuid()}");
    private readonly string _cacheDir = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-cache-{Guid.NewGuid()}");

    public void Dispose()
    {
        if (Directory.Exists(_originalDir))
            Directory.Delete(_originalDir, recursive: true);
        if (Directory.Exists(_cacheDir))
            Directory.Delete(_cacheDir, recursive: true);
    }

    /// <summary>Cria um PNG "original" simples de verdade em disco -- o cache precisa decodificar/redimensionar um arquivo de imagem real (System.Drawing.Image.FromFile), não dá pra simular com bytes soltos.</summary>
    private string CreateFakeOriginal(int width = 1920, int height = 1080)
    {
        Directory.CreateDirectory(_originalDir);
        var path = Path.Combine(_originalDir, $"{Guid.NewGuid()}.png");
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
            graphics.Clear(Color.CornflowerBlue);
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }

    [Fact]
    public void GetOrCreate_GeneratesSmallJpegThumbnail_WithCorrectWidth()
    {
        var original = CreateFakeOriginal(1920, 1080);

        var cachedPath = ScreenshotThumbnailCache.GetOrCreate(_cacheDir, original);

        Assert.True(File.Exists(cachedPath));
        Assert.Equal(".jpg", Path.GetExtension(cachedPath));

        using var thumbnail = Image.FromFile(cachedPath);
        Assert.Equal(320, thumbnail.Width);
        // Proporção 16:9 preservada (1920x1080 -> 320x180).
        Assert.Equal(180, thumbnail.Height);

        // A miniatura cacheada é ordens de magnitude menor que o original
        // full-res -- é literalmente o objetivo do cache (evitar
        // redecodificar/reprocessar o arquivo grande a cada abertura).
        Assert.True(new FileInfo(cachedPath).Length < new FileInfo(original).Length);
    }

    [Fact]
    public void GetOrCreate_CalledTwice_ReusesCachedFileInsteadOfRegenerating()
    {
        var original = CreateFakeOriginal();

        var firstPath = ScreenshotThumbnailCache.GetOrCreate(_cacheDir, original);
        var firstWriteTime = File.GetLastWriteTimeUtc(firstPath);

        var secondPath = ScreenshotThumbnailCache.GetOrCreate(_cacheDir, original);

        Assert.Equal(firstPath, secondPath);
        Assert.Equal(firstWriteTime, File.GetLastWriteTimeUtc(secondPath));
    }

    [Fact]
    public void GetOrCreate_ForDifferentOriginals_ProducesDifferentCachedFiles()
    {
        var originalA = CreateFakeOriginal();
        var originalB = CreateFakeOriginal();

        var cachedA = ScreenshotThumbnailCache.GetOrCreate(_cacheDir, originalA);
        var cachedB = ScreenshotThumbnailCache.GetOrCreate(_cacheDir, originalB);

        Assert.NotEqual(cachedA, cachedB);
        Assert.True(File.Exists(cachedA));
        Assert.True(File.Exists(cachedB));
    }

    [Fact]
    public void Remove_DeletesCachedThumbnail_CalledBeforeOriginalIsDeleted()
    {
        // Ordem importa: o nome do arquivo cacheado depende da data de
        // modificação do original (ver ScreenshotThumbnailCache), então
        // Remove só acha o arquivo certo se for chamado ANTES do original
        // sumir -- é assim que GameDetailViewModel/MemoriesViewModel usam.
        var original = CreateFakeOriginal();
        var cachedPath = ScreenshotThumbnailCache.GetOrCreate(_cacheDir, original);
        Assert.True(File.Exists(cachedPath));

        ScreenshotThumbnailCache.Remove(_cacheDir, original);

        Assert.False(File.Exists(cachedPath));
    }

    [Fact]
    public void Remove_WithNoCachedThumbnail_DoesNothing()
    {
        var original = CreateFakeOriginal();

        // Nunca gerada -- não deve lançar exceção.
        ScreenshotThumbnailCache.Remove(_cacheDir, original);
    }

    [Fact]
    public void GetOrCreate_ForNarrowImage_NeverProducesZeroHeight()
    {
        // Caso degenerado (imagem mais estreita que a miniatura, ou quase
        // quadrada invertida) -- a conta de altura proporcional não pode
        // arredondar pra 0 e gerar um Bitmap inválido.
        var original = CreateFakeOriginal(10, 2000);

        var cachedPath = ScreenshotThumbnailCache.GetOrCreate(_cacheDir, original);

        using var thumbnail = Image.FromFile(cachedPath);
        Assert.True(thumbnail.Height > 0);
    }
}
