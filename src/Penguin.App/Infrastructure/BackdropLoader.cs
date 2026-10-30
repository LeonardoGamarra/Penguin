using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Penguin.Infrastructure.CoverArt;

namespace Penguin.App.Infrastructure;

/// <summary>
/// Prepara o fundo da página do jogo (hero e capa) já desfocado e em cache de disco (ver ImageBlurCache), pra a
/// janela só desenhar um bitmap em vez de rodar um BlurEffect ao vivo sobre uma área grande. A análise do hero
/// (claridade/detalhe, que decide opacidade e desfoque) também fica guardada: abrir a mesma página de novo
/// só lê o arquivo pronto, sem reanalisar. Tudo aqui é bloqueante: chamar de uma thread de background.
/// </summary>
public static class BackdropLoader
{
    // O hero aparece com ~800-1300 px de largura na janela; 1280 guarda nitidez de sobra. O raio do BlurEffect antigo
    // era medido na tela, então vira um pouco maior aqui (a imagem em cache é um pouco maior que a exibida).
    private const int HeroWidth = 1280;
    private const double HeroRadiusScale = 1.3;

    // A capa borrada (raio 45 na tela) é só uma mancha de cor: 320 px de largura bastam, com o raio proporcional.
    private const int CoverWidth = 320;
    private const double CoverRadius = 13;

    public sealed record Hero(ImageSource Image, double Opacity);

    /// <summary>Hero pronto pra exibir (já desfocado, se o detalhe da imagem pedir) e a opacidade que ele deve ter.</summary>
    public static Hero? LoadHero(string heroPath)
    {
        var cacheDirectory = ImageBlurCache.GetDefaultCacheDirectory();
        var metaPath = Path.Combine(cacheDirectory, MetaFileName(heroPath));

        if (!TryReadMeta(metaPath, out var opacity, out var radius))
        {
            var analysed = Decode(heroPath, HeroWidth);
            if (analysed is null)
                return null;

            var analysis = HeroAnalysis.Measure(analysed);
            opacity = Math.Clamp(0.9 - (analysis.Brightness - 0.32) * 1.1, 0.4, 0.9);
            radius = Math.Clamp((analysis.Detail - 0.018) * 250, 0, 10) * HeroRadiusScale;

            Directory.CreateDirectory(cacheDirectory);
            File.WriteAllText(metaPath, string.Create(CultureInfo.InvariantCulture, $"{opacity:0.####};{radius:0.####}"));

            if (radius < 0.5)
                return new Hero(analysed, opacity);
        }

        if (radius < 0.5)
            return Decode(heroPath, HeroWidth) is { } sharp ? new Hero(sharp, opacity) : null;

        var blurredPath = ImageBlurCache.GetOrCreate(cacheDirectory, heroPath, HeroWidth, radius, "hero");
        return Decode(blurredPath, HeroWidth) is { } blurred ? new Hero(blurred, opacity) : null;
    }

    /// <summary>Capa já desfocada pra o fundo da página quando não existe hero; null se a capa não existe ou não abre.</summary>
    public static ImageSource? LoadBlurredCover(string? coverPath)
    {
        if (string.IsNullOrWhiteSpace(coverPath) || !File.Exists(coverPath))
            return null;

        try
        {
            var path = ImageBlurCache.GetOrCreate(ImageBlurCache.GetDefaultCacheDirectory(), coverPath, CoverWidth, CoverRadius, "cover");
            return Decode(path, CoverWidth);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static BitmapImage? Decode(string path, int width)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = width;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool TryReadMeta(string metaPath, out double opacity, out double radius)
    {
        opacity = radius = 0;
        try
        {
            if (!File.Exists(metaPath))
                return false;

            var parts = File.ReadAllText(metaPath).Split(';');
            return parts.Length == 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out opacity)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out radius);
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Mesmo critério do ImageBlurCache: caminho + data de modificação do hero.</summary>
    private static string MetaFileName(string heroPath)
    {
        var input = $"{Path.GetFullPath(heroPath).ToLowerInvariant()}|{File.GetLastWriteTimeUtc(heroPath).Ticks}|meta";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)))[..32] + ".meta";
    }
}
