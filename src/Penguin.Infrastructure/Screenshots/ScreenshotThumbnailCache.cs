using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;

namespace Penguin.Infrastructure.Screenshots;

/// <summary>
/// Gera e cacheia em disco uma miniatura JPEG pequena (320px de largura)
/// pra cada screenshot -- decodificar o arquivo original inteiro (às
/// vezes 4K, principalmente com a captura via NVIDIA Overlay) toda vez
/// que uma página com muitas screenshots abre (página do jogo, galeria
/// de Memórias, "Lembranças" do Calendário) era a maior parte do engasgo
/// relatado: mesmo pedindo pro WPF decodificar só numa largura pequena
/// (BitmapImage.DecodePixelWidth), o decoder ainda processa o arquivo
/// original inteiro primeiro. Reaproveitar uma miniatura já pequena,
/// gerada uma única vez, é ordens de magnitude mais barato -- e some de
/// vez combinado com carregar em background (ver
/// ScreenshotThumbnailViewModel/MemoryScreenshotViewModel).
/// </summary>
public static class ScreenshotThumbnailCache
{
    private const int ThumbnailWidth = 320;

    public static string GetDefaultCacheDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Penguin", "ThumbnailCache");

    /// <summary>
    /// Retorna o caminho da miniatura cacheada, gerando-a primeiro se
    /// ainda não existir. Chamado de uma thread de background (ver
    /// ScreenshotThumbnailViewModel) -- é seguro chamar de várias threads
    /// ao mesmo tempo para arquivos diferentes.
    /// </summary>
    public static string GetOrCreate(string cacheDirectory, string originalFilePath)
    {
        var cachedPath = Path.Combine(cacheDirectory, BuildCacheFileName(originalFilePath));
        if (File.Exists(cachedPath))
            return cachedPath;

        Directory.CreateDirectory(cacheDirectory);

        using var original = Image.FromFile(originalFilePath);
        var height = Math.Max(1, (int)Math.Round(original.Height * (ThumbnailWidth / (double)original.Width)));

        using var resized = new Bitmap(ThumbnailWidth, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(resized))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.DrawImage(original, 0, 0, ThumbnailWidth, height);
        }

        // Gera num arquivo temporário com nome único e só move por cima
        // no final -- se duas threads gerarem a mesma miniatura ao mesmo
        // tempo (carregamento agora é assíncrono/paralelo), o pior caso é
        // gerar duas vezes à toa, nunca um arquivo corrompido/meio escrito
        // sendo lido por outra thread no meio do caminho.
        var tempPath = $"{cachedPath}.{Guid.NewGuid():N}.tmp";
        resized.Save(tempPath, ImageFormat.Jpeg);
        File.Move(tempPath, cachedPath, overwrite: true);

        return cachedPath;
    }

    /// <summary>Remove a miniatura cacheada de uma screenshot, se existir -- chamado ao apagar a screenshot (ver GameDetailViewModel/MemoriesViewModel.DeleteScreenshot), pra não deixar lixo acumulando no cache.</summary>
    public static void Remove(string cacheDirectory, string originalFilePath)
    {
        try
        {
            var cachedPath = Path.Combine(cacheDirectory, BuildCacheFileName(originalFilePath));
            if (File.Exists(cachedPath))
                File.Delete(cachedPath);
        }
        catch (IOException)
        {
            // Best-effort -- uma miniatura órfã presa no cache não é grave
            // o bastante pra impedir a screenshot de ser apagada de verdade.
        }
    }

    /// <summary>
    /// Nome determinístico a partir do caminho completo + data de
    /// modificação do original -- se o arquivo original algum dia for
    /// substituído por outro com o mesmo nome (não acontece hoje, mas não
    /// custa blindar), a miniatura antiga vira só uma órfã em vez de
    /// ficar desatualizada silenciosamente.
    /// </summary>
    private static string BuildCacheFileName(string originalFilePath)
    {
        var lastWriteTicks = File.GetLastWriteTimeUtc(originalFilePath).Ticks;
        var input = $"{Path.GetFullPath(originalFilePath).ToLowerInvariant()}|{lastWriteTicks}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash)[..32] + ".jpg";
    }
}
