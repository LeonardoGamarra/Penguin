using System.Drawing;
using System.Drawing.Imaging;
using Penguin.Infrastructure.CoverArt;
using Xunit;

namespace Penguin.Tests;

public class ImageBlurCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"penguin-blur-{Guid.NewGuid()}");
    private readonly string _cache;

    public ImageBlurCacheTests()
    {
        Directory.CreateDirectory(_dir);
        _cache = Path.Combine(_dir, "cache");
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    /// <summary>Tabuleiro preto/branco 400x200 (bordas bem marcadas) salvo em PNG.</summary>
    private string MakeCheckerboard(string name = "src.png")
    {
        var path = Path.Combine(_dir, name);
        using var bitmap = new Bitmap(400, 200, PixelFormat.Format24bppRgb);
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                bitmap.SetPixel(x, y, ((x / 20) + (y / 20)) % 2 == 0 ? Color.Black : Color.White);
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }

    private static int Contrast(string imagePath)
    {
        using var image = new Bitmap(imagePath);
        var min = 255;
        var max = 0;
        for (var y = 0; y < image.Height; y += 3)
        {
            for (var x = 0; x < image.Width; x += 3)
            {
                var value = image.GetPixel(x, y).R;
                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
        }
        return max - min;
    }

    [Fact]
    public void GetOrCreate_BlursTheImage_AndKeepsTheAspectRatio()
    {
        var source = MakeCheckerboard();

        var blurred = ImageBlurCache.GetOrCreate(_cache, source, targetWidth: 200, radius: 24, variant: "t");

        Assert.True(File.Exists(blurred));
        using var result = new Bitmap(blurred);
        Assert.Equal(200, result.Width);
        Assert.Equal(100, result.Height);
        // Preto e branco puros viram um cinza médio: o contraste cai muito.
        Assert.True(Contrast(blurred) < 120, "o desfoque deveria derrubar o contraste do tabuleiro");
    }

    [Fact]
    public void GetOrCreate_SecondCall_ReusesTheCachedFile()
    {
        var source = MakeCheckerboard();

        var first = ImageBlurCache.GetOrCreate(_cache, source, 200, 12, "t");
        var writtenAt = File.GetLastWriteTimeUtc(first);
        var second = ImageBlurCache.GetOrCreate(_cache, source, 200, 12, "t");

        Assert.Equal(first, second);
        Assert.Equal(writtenAt, File.GetLastWriteTimeUtc(second));
        Assert.Single(Directory.GetFiles(_cache));
    }

    [Fact]
    public void GetOrCreate_DifferentRadiusOrVariant_GetsItsOwnFile()
    {
        var source = MakeCheckerboard();

        var a = ImageBlurCache.GetOrCreate(_cache, source, 200, 12, "hero");
        var b = ImageBlurCache.GetOrCreate(_cache, source, 200, 20, "hero");
        var c = ImageBlurCache.GetOrCreate(_cache, source, 200, 12, "cover");

        Assert.Equal(3, new[] { a, b, c }.Distinct().Count());
    }

    [Fact]
    public void GetOrCreate_WhenTheSourceChanges_GeneratesANewFile()
    {
        var source = MakeCheckerboard();
        var before = ImageBlurCache.GetOrCreate(_cache, source, 200, 12, "t");

        File.SetLastWriteTimeUtc(source, DateTime.UtcNow.AddMinutes(5));
        var after = ImageBlurCache.GetOrCreate(_cache, source, 200, 12, "t");

        Assert.NotEqual(before, after);
    }

    [Fact]
    public void GetOrCreate_NeverUpscalesASmallImage()
    {
        var source = MakeCheckerboard();

        var blurred = ImageBlurCache.GetOrCreate(_cache, source, targetWidth: 5000, radius: 6, variant: "t");

        using var result = new Bitmap(blurred);
        Assert.Equal(400, result.Width);
    }

    [Fact]
    public void Clear_RemovesTheCachedFiles()
    {
        var source = MakeCheckerboard();
        ImageBlurCache.GetOrCreate(_cache, source, 200, 12, "t");

        ImageBlurCache.Clear(_cache);

        Assert.Empty(Directory.GetFiles(_cache));
    }
}
