using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Penguin.App.Infrastructure;

/// <summary>
/// Mede um hero (banner de fundo da página do jogo) pra decidir o quanto escurecer e
/// desfocar: claridade média (0 a 1) e "detalhe" (diferença média entre pixels vizinhos,
/// 0 a 1: perto de 0 é liso, quanto maior mais bordas e contraste local). Só olha a parte
/// de cima da imagem (70%), que é a que fica atrás do texto.
/// </summary>
public static class HeroAnalysis
{
    public readonly record struct Result(double Brightness, double Detail);

    public static Result Measure(BitmapSource image)
    {
        const double sampleWidth = 192;
        var factor = sampleWidth / image.PixelWidth;
        var scaled = new TransformedBitmap(image, new ScaleTransform(factor, factor));
        var converted = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);

        var width = converted.PixelWidth;
        var fullHeight = converted.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * fullHeight];
        converted.CopyPixels(pixels, stride, 0);

        var height = Math.Max(2, (int)(fullHeight * 0.7));
        double Luma(int x, int y)
        {
            var i = y * stride + x * 4;
            return (0.2126 * pixels[i + 2] + 0.7152 * pixels[i + 1] + 0.0722 * pixels[i]) / 255;
        }

        double brightness = 0, detail = 0;
        for (var y = 0; y < height - 1; y++)
        {
            for (var x = 0; x < width - 1; x++)
            {
                var l = Luma(x, y);
                brightness += l;
                detail += (Math.Abs(Luma(x + 1, y) - l) + Math.Abs(Luma(x, y + 1) - l)) / 2;
            }
        }

        var count = (double)((height - 1) * (width - 1));
        return new Result(brightness / count, detail / count);
    }
}
