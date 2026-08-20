using System.Runtime.InteropServices;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.Infrastructure.Interop;

/// <summary>
/// EXPERIMENTAL -- simula combinações de tecla via SendInput, extraído de
/// PrintScreenScreenshotCapturer pra ser reaproveitado por outros
/// capturers experimentais que também precisam disparar um atalho (ver
/// NvidiaOverlayScreenshotCapturer). Ver branch
/// experiment/printscreen-screenshot-capture.
/// </summary>
internal static class SyntheticKeyboard
{
    private const int INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint MAPVK_VK_TO_VSC = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput
    {
        public ushort VirtualKeyCode;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    // Layout real do Win32 (MOUSEINPUT/dx,dy,mouseData,dwFlags,time,dwExtraInfo)
    // -- nunca preenchida, só existe pra forçar a InputUnion abaixo a ter o
    // mesmo tamanho que o Windows espera (MOUSEINPUT é o maior membro da
    // union de verdade, 32 bytes em 64-bit; sem ela a union fica só do
    // tamanho de KeybdInput -- 24 bytes -- e SendInput lê o segundo
    // elemento do array no offset errado, retornando ERROR_INVALID_PARAMETER
    // (87), bug real encontrado e corrigido durante o experimento do
    // PrintScreenScreenshotCapturer).
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public KeybdInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public int Type;
        public InputUnion Union;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint numberOfInputs, Input[] inputs, int structSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    /// <summary>
    /// Pressiona e solta uma combinação de teclas na ordem dada (ex.:
    /// PressCombo(VK_MENU, VK_F1) simula Alt+F1) -- desce todas na ordem
    /// recebida, depois solta na ordem inversa, igual um teclado de
    /// verdade faria pra uma combinação.
    /// </summary>
    public static bool PressCombo(params ushort[] virtualKeyCodesInOrder)
    {
        var count = virtualKeyCodesInOrder.Length;
        var inputs = new Input[count * 2];

        for (var i = 0; i < count; i++)
        {
            var vk = virtualKeyCodesInOrder[i];
            var scanCode = (ushort)MapVirtualKey(vk, MAPVK_VK_TO_VSC);
            inputs[i] = new Input
            {
                Type = INPUT_KEYBOARD,
                Union = new InputUnion { Keyboard = new KeybdInput { VirtualKeyCode = vk, ScanCode = scanCode, Flags = 0 } },
            };
        }

        for (var i = 0; i < count; i++)
        {
            var vk = virtualKeyCodesInOrder[count - 1 - i];
            var scanCode = (ushort)MapVirtualKey(vk, MAPVK_VK_TO_VSC);
            inputs[count + i] = new Input
            {
                Type = INPUT_KEYBOARD,
                Union = new InputUnion { Keyboard = new KeybdInput { VirtualKeyCode = vk, ScanCode = scanCode, Flags = KEYEVENTF_KEYUP } },
            };
        }

        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (sent == inputs.Length)
            return true;

        var error = Marshal.GetLastWin32Error();
        FileLogger.Log($"[SyntheticKeyboard] SendInput só processou {sent}/{inputs.Length} evento(s) -- GetLastError={error}.");
        return false;
    }
}
