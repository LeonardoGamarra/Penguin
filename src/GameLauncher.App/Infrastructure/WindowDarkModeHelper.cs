using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GameLauncher.App.Infrastructure;

/// <summary>
/// WPF não tem suporte nativo pra pintar a barra de título de escuro — o
/// Windows desenha ela por fora da nossa árvore visual. A única forma é
/// pedir pro DWM (compositor de janelas) fazer isso, via essa flag
/// disponível a partir do Windows 10 20H1 / Windows 11.
/// </summary>
public static class WindowDarkModeHelper
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    private const int DwmwaUseImmersiveDarkModeCurrent = 20; // Windows 10 20H1+ / Windows 11
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;  // Builds antigas do Windows 10 (1809-1909)

    public static void EnableDarkTitleBar(Window window)
    {
        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
                return;

            var enabled = 1;
            var result = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeCurrent, ref enabled, sizeof(int));
            if (result != 0)
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeLegacy, ref enabled, sizeof(int));
        }
        catch (DllNotFoundException)
        {
            // Versão do Windows sem dwmapi.dll com esse suporte -- a
            // barra de título só fica no tema claro padrão, sem quebrar nada.
        }
    }
}
