using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Penguin.Infrastructure.CoverArt;

/// <summary>
/// Gera uma única vez a versão desfocada de uma imagem (o fundo da página do jogo) e guarda em disco, pra a
/// interface só desenhar um bitmap comum em vez de rodar um BlurEffect da GPU sobre uma área enorme o tempo todo.
/// O desfoque é um "box blur" em três passadas (aproxima um gaussiano), feito na CPU numa thread de background.
/// Como o resultado já é suave, dá pra guardá-lo em tamanho reduzido (a capa) sem perda visível.
/// </summary>
public static class ImageBlurCache
{
    public static string GetDefaultCacheDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Penguin", "BlurCache");

    /// <summary>
    /// Caminho da versão desfocada, gerando-a se ainda não existir. <paramref name="radius"/> usa a mesma escala do
    /// BlurEffect do WPF (em pixels da imagem já reduzida a <paramref name="targetWidth"/>); <paramref name="variant"/>
    /// separa usos diferentes da mesma imagem. Seguro chamar de várias threads.
    /// </summary>
    public static string GetOrCreate(string cacheDirectory, string sourcePath, int targetWidth, double radius, string variant)
    {
        var cachedPath = Path.Combine(cacheDirectory, BuildCacheFileName(sourcePath, targetWidth, radius, variant));
        if (File.Exists(cachedPath))
            return cachedPath;

        Directory.CreateDirectory(cacheDirectory);

        using var source = Image.FromFile(sourcePath);
        var width = Math.Min(targetWidth, source.Width);
        var height = Math.Max(1, (int)Math.Round(source.Height * (width / (double)source.Width)));

        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.DrawImage(source, 0, 0, width, height);
        }

        Blur(bitmap, radius);

        // Arquivo temporário + move no fim: duas threads gerando a mesma imagem nunca deixam um arquivo meio escrito à vista.
        var tempPath = $"{cachedPath}.{Guid.NewGuid():N}.tmp";
        SaveJpeg(bitmap, tempPath, quality: 88);
        File.Move(tempPath, cachedPath, overwrite: true);
        return cachedPath;
    }

    /// <summary>Apaga os desfoques guardados (ex.: ao limpar caches) -- eles se regeneram sozinhos quando a página abre de novo.</summary>
    public static void Clear(string cacheDirectory)
    {
        if (!Directory.Exists(cacheDirectory))
            return;

        foreach (var file in Directory.EnumerateFiles(cacheDirectory))
        {
            try { File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Desfoca o bitmap (24bpp) no lugar. Radius no mesmo sentido do BlurEffect: sigma ≈ radius / 3.</summary>
    public static void Blur(Bitmap bitmap, double radius)
    {
        var sigma = radius / 3.0;
        if (sigma < 0.3)
            return;

        // Largura ideal de cada uma das 3 caixas pra aproximar um gaussiano de desvio sigma.
        var boxRadius = Math.Max(1, (int)Math.Round((Math.Sqrt(4 * sigma * sigma + 1) - 1) / 2));

        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
        try
        {
            var stride = data.Stride;
            var pixels = new byte[stride * bitmap.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);

            var scratch = new byte[pixels.Length];
            for (var pass = 0; pass < 3; pass++)
            {
                BoxBlurHorizontal(pixels, scratch, bitmap.Width, bitmap.Height, stride, boxRadius);
                BoxBlurVertical(scratch, pixels, bitmap.Width, bitmap.Height, stride, boxRadius);
            }

            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    // Média móvel por soma corrida (custo independente do raio); as bordas repetem o pixel da ponta.
    private static void BoxBlurHorizontal(byte[] src, byte[] dst, int width, int height, int stride, int r)
    {
        var window = 2 * r + 1;
        for (var y = 0; y < height; y++)
        {
            var row = y * stride;
            for (var c = 0; c < 3; c++)
            {
                long sum = (long)src[row + c] * (r + 1);
                for (var i = 1; i <= r; i++)
                    sum += src[row + Math.Min(i, width - 1) * 3 + c];

                for (var x = 0; x < width; x++)
                {
                    dst[row + x * 3 + c] = (byte)(sum / window);
                    var add = Math.Min(x + r + 1, width - 1);
                    var remove = Math.Max(x - r, 0);
                    sum += src[row + add * 3 + c] - src[row + remove * 3 + c];
                }
            }
        }
    }

    private static void BoxBlurVertical(byte[] src, byte[] dst, int width, int height, int stride, int r)
    {
        var window = 2 * r + 1;
        for (var x = 0; x < width; x++)
        {
            var column = x * 3;
            for (var c = 0; c < 3; c++)
            {
                long sum = (long)src[column + c] * (r + 1);
                for (var i = 1; i <= r; i++)
                    sum += src[Math.Min(i, height - 1) * stride + column + c];

                for (var y = 0; y < height; y++)
                {
                    dst[y * stride + column + c] = (byte)(sum / window);
                    var add = Math.Min(y + r + 1, height - 1);
                    var remove = Math.Max(y - r, 0);
                    sum += src[add * stride + column + c] - src[remove * stride + column + c];
                }
            }
        }
    }

    private static void SaveJpeg(Bitmap bitmap, string path, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        bitmap.Save(path, codec, parameters);
    }

    /// <summary>Nome determinístico: caminho + data de modificação da imagem + largura, raio e variante (mudar qualquer um gera outro arquivo).</summary>
    private static string BuildCacheFileName(string sourcePath, int targetWidth, double radius, string variant)
    {
        var input = string.Create(CultureInfo.InvariantCulture,
            $"{Path.GetFullPath(sourcePath).ToLowerInvariant()}|{File.GetLastWriteTimeUtc(sourcePath).Ticks}|{targetWidth}|{radius:0.##}|{variant}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)))[..32] + ".jpg";
    }
}
