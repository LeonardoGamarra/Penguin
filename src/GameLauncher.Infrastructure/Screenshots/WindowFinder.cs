using System.Runtime.InteropServices;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Fallback pra achar a janela de um jogo quando Process.MainWindowHandle
/// vem vazio -- acontece com alguma frequência em janelas sem moldura/
/// barra de título (comum no modo "tela cheia em janela"/borderless
/// fullscreen), que a heurística interna do .NET não reconhece de forma
/// confiável como "janela principal" do processo.
/// </summary>
internal static class WindowFinder
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    private const uint GwOwner = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>Atalho pra um processo só -- ver overload que recebe vários.</summary>
    public static IntPtr FindLargestVisibleWindow(int processId) =>
        FindLargestVisibleWindow(new HashSet<int> { processId });

    /// <summary>
    /// Varre TODAS as janelas top-level do Windows e devolve a maior
    /// visível pertencente a QUALQUER um dos processos indicados (sem
    /// dono -- ignora popups/tooltips/diálogos filhos, que dariam a área
    /// errada). Área "maior" em vez de "primeira encontrada" porque a
    /// janela de jogo de verdade quase sempre é a maior das janelas
    /// candidatas. Aceita vários processos porque alguns launchers (ex.:
    /// o Minecraft Launcher oficial) continuam rodando em segundo plano
    /// depois de abrir o jogo de verdade num processo FILHO separado --
    /// ver GameScreenshotService/ProcessTree.
    /// </summary>
    public static IntPtr FindLargestVisibleWindow(IReadOnlyCollection<int> processIds)
    {
        var best = IntPtr.Zero;
        long bestArea = 0;

        EnumWindows((hWnd, _) =>
        {
            GetWindowThreadProcessId(hWnd, out var windowProcessId);
            if (!processIds.Contains((int)windowProcessId))
                return true;

            if (GetWindow(hWnd, GwOwner) != IntPtr.Zero)
                return true;

            if (!IsWindowVisible(hWnd))
                return true;

            if (!GetWindowRect(hWnd, out var rect))
                return true;

            var area = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
            if (area > bestArea)
            {
                bestArea = area;
                best = hWnd;
            }

            return true;
        }, IntPtr.Zero);

        return best;
    }
}
