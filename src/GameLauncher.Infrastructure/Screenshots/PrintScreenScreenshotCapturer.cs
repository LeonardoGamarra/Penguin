using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Interop;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// EXPERIMENTAL — não usado em produção (ver branch
/// experiment/printscreen-screenshot-capture). Alternativa ao
/// GdiScreenshotCapturer: em vez de ler a tela diretamente via BitBlt,
/// simula a tecla Print Screen (SendInput com VK_SNAPSHOT) e lê o
/// resultado do clipboard.
///
/// Conclusão do experimento (confirmada testando até com o Print Screen
/// físico de verdade, sem nenhum código nosso envolvido): em fullscreen
/// exclusivo isso NÃO resolve o frame travado -- o jogo pode apresentar
/// direto na GPU sem passar pelo compositor do Windows (DWM), e nesse
/// caso não existe "imagem do desktop atual" pra nenhuma técnica que
/// dependa do DWM (BitBlt, clipboard do Print Screen, Windows.Graphics.Capture)
/// conseguir ler -- só um hook direto na API gráfica do jogo (like OBS
/// Game Capture) resolveria de verdade, e isso tem um custo/risco de
/// anticheat que não vale a pena pra esse projeto (ver
/// NvidiaOverlayScreenshotCapturer pra uma alternativa mais promissora).
/// Mantido só como referência histórica da investigação.
/// </summary>
public class PrintScreenScreenshotCapturer : IScreenshotCapturer
{
    private const ushort VK_SNAPSHOT = 0x2C;
    private const uint CF_BITMAP = 2;
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;

    private static readonly TimeSpan ClipboardWaitTimeout = TimeSpan.FromMilliseconds(2500);
    private static readonly TimeSpan ClipboardPollInterval = TimeSpan.FromMilliseconds(20);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern int GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(IntPtr hWndOwner);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    public bool CaptureWindow(IntPtr windowHandle, string outputFilePath)
    {
        if (windowHandle == IntPtr.Zero || !IsWindow(windowHandle))
            return false;

        if (!GetWindowRect(windowHandle, out var windowRect))
            return false;

        var width = windowRect.Right - windowRect.Left;
        var height = windowRect.Bottom - windowRect.Top;
        if (width <= 0 || height <= 0)
            return false;

        try
        {
            var sequenceBefore = GetClipboardSequenceNumber();
            SyntheticKeyboard.PressCombo(VK_SNAPSHOT);

            if (!WaitForClipboardUpdate(sequenceBefore))
            {
                FileLogger.Log($"[PrintScreenScreenshotCapturer] Clipboard não atualizou dentro do timeout ({ClipboardWaitTimeout.TotalMilliseconds}ms) -- captura abortada.");
                return false;
            }

            using var fullScreenBitmap = ReadBitmapFromClipboard();
            if (fullScreenBitmap is null)
            {
                FileLogger.Log("[PrintScreenScreenshotCapturer] Clipboard atualizou mas não continha um bitmap (outro programa pode ter capturado o Print Screen antes).");
                return false;
            }

            // O bitmap do clipboard cobre a tela virtual inteira (todos os
            // monitores), com origem no canto superior esquerdo dela -- que
            // pode não ser (0,0) se houver monitor posicionado à
            // esquerda/acima do principal. GetWindowRect já retorna
            // coordenadas nesse mesmo referencial "tela virtual", então só
            // precisa subtrair o offset da origem virtual pra recortar a
            // região certa.
            var virtualLeft = GetSystemMetrics(SM_XVIRTUALSCREEN);
            var virtualTop = GetSystemMetrics(SM_YVIRTUALSCREEN);
            var cropRect = new Rectangle(windowRect.Left - virtualLeft, windowRect.Top - virtualTop, width, height);
            var bounds = new Rectangle(0, 0, fullScreenBitmap.Width, fullScreenBitmap.Height);
            cropRect.Intersect(bounds);
            if (cropRect.Width <= 0 || cropRect.Height <= 0)
                return false;

            using var cropped = fullScreenBitmap.Clone(cropRect, PixelFormat.Format32bppArgb);
            Directory.CreateDirectory(Path.GetDirectoryName(outputFilePath)!);
            cropped.Save(outputFilePath, ImageFormat.Png);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or ExternalException or IOException)
        {
            FileLogger.LogException($"[PrintScreenScreenshotCapturer] CaptureWindow falhou (handle {windowHandle}, {width}x{height})", ex);
            return false;
        }
    }

    /// <summary>
    /// O Print Screen preenche o clipboard de forma assíncrona (é o shell
    /// do Windows quem reage à tecla, não algo síncrono ao SendInput) --
    /// por isso o polling em vez de ler o clipboard na sequência.
    /// </summary>
    private static bool WaitForClipboardUpdate(int sequenceBefore)
    {
        var deadline = DateTime.UtcNow + ClipboardWaitTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (GetClipboardSequenceNumber() != sequenceBefore)
                return true;

            Thread.Sleep(ClipboardPollInterval);
        }

        return false;
    }

    private static Bitmap? ReadBitmapFromClipboard()
    {
        if (!OpenClipboard(IntPtr.Zero))
            return null;

        try
        {
            var handle = GetClipboardData(CF_BITMAP);
            if (handle == IntPtr.Zero)
                return null;

            // Image.FromHbitmap copia os dados pra um Bitmap gerenciado --
            // não precisamos (nem devemos) liberar o HBITMAP do clipboard.
            return Image.FromHbitmap(handle);
        }
        finally
        {
            CloseClipboard();
        }
    }
}
