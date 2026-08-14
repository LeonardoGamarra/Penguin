using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Captura a região de tela ocupada por uma janela usando GDI
/// (BitBlt via Graphics.CopyFromScreen). Funciona bem para janelas
/// normais e fullscreen "borderless" — jogos em fullscreen exclusivo
/// (DirectX) podem não ser capturados corretamente por essa técnica, já
/// que ela lê o compositor de tela do Windows, não o buffer da GPU
/// diretamente (isso exigiria Windows.Graphics.Capture, bem mais
/// complexo de integrar — fica como possível evolução futura).
/// </summary>
public class GdiScreenshotCapturer : IScreenshotCapturer
{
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

    public bool CaptureWindow(IntPtr windowHandle, string outputFilePath)
    {
        if (windowHandle == IntPtr.Zero || !IsWindow(windowHandle))
            return false;

        if (!GetWindowRect(windowHandle, out var rect))
            return false;

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
            return false;

        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(width, height));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(outputFilePath)!);
        bitmap.Save(outputFilePath, ImageFormat.Png);
        return true;
    }
}
