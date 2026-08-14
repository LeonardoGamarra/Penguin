using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace GameLauncher.App.Infrastructure;

/// <summary>
/// Atalho de teclado global (funciona mesmo com outra janela/jogo em
/// foco) — usado pro screenshot manual. Fica no App porque depende de
/// HwndSource (WPF), diferente do resto da lógica de screenshot que é
/// plataforma-agnóstica o suficiente pra ficar em Infrastructure.
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int WM_HOTKEY = 0x0312;

    private readonly int _id;
    private readonly IntPtr _windowHandle;
    private readonly HwndSource _source;

    public event Action? Pressed;

    /// <summary>
    /// Registra o atalho. Deve ser chamado depois que a janela já tem um
    /// handle nativo (ex.: no evento SourceInitialized), senão o registro falha.
    /// </summary>
    public GlobalHotkey(Window window, int id, ModifierKeys modifiers, Key key)
    {
        _id = id;
        _windowHandle = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(_windowHandle)
            ?? throw new InvalidOperationException("A janela ainda não tem handle nativo — registre o atalho depois de SourceInitialized.");

        _source.AddHook(WndProc);

        var virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        // Os valores do enum ModifierKeys do WPF (Alt=1, Control=2, Shift=4, Windows=8)
        // batem exatamente com as flags MOD_* do Win32 — dá pra converter direto.
        var modifierFlags = (uint)modifiers;

        if (!RegisterHotKey(_windowHandle, _id, modifierFlags, virtualKey))
            throw new InvalidOperationException("Não foi possível registrar o atalho global (outro programa já pode estar usando essa combinação).");
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == _id)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterHotKey(_windowHandle, _id);
        _source.RemoveHook(WndProc);
    }
}
