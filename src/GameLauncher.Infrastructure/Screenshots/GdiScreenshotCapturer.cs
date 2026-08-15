using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Captura a região de tela ocupada por uma janela usando GDI
/// (BitBlt via Graphics.CopyFromScreen). Funciona bem para janelas
/// normais e, na prática, também para fullscreen (testado com sucesso
/// mesmo em modo exclusivo em pelo menos um jogo) — mas não há garantia
/// para todo jogo/engine, já que essa técnica lê o compositor de tela do
/// Windows, não o buffer da GPU diretamente.
///
/// Limitação conhecida: as cores capturadas podem sair um pouco menos
/// saturadas que o que aparece na tela (observado mesmo sem HDR ativo) —
/// provavelmente o BitBlt não respeita o perfil de cor (ICC) do monitor.
/// Não afeta o objetivo principal (guardar a lembrança), mas vale saber.
/// Se algum dia isso incomodar de verdade, a solução correta seria trocar
/// para Windows.Graphics.Capture (API mais moderna, mesma usada pelo Xbox
/// Game Bar, com tratamento de cor mais robusto) — bem mais trabalho de
/// integrar (WinRT interop).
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

        try
        {
            using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(width, height));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(outputFilePath)!);
            bitmap.Save(outputFilePath, ImageFormat.Png);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or ExternalException or IOException)
        {
            // BitBlt pode falhar (não lançar false, lançar exceção mesmo)
            // pra algumas janelas -- ex.: jogos que usam apresentação DXGI
            // "flip model" mesmo em modo janela, que às vezes o compositor
            // do Windows não deixa capturar via GDI comum. Vira "não
            // consegui capturar" (mensagem de status já existente) em vez
            // de derrubar o app inteiro com o diálogo de erro genérico.
            FileLogger.LogException($"[GdiScreenshotCapturer] CaptureWindow falhou (handle {windowHandle}, {width}x{height})", ex);
            return false;
        }
    }
}
