using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// EXPERIMENTAL — não usado em produção (ver branch
/// experiment/printscreen-screenshot-capture). Alternativa ao
/// GdiScreenshotCapturer: em vez de ler a tela diretamente via BitBlt,
/// simula a tecla Print Screen (SendInput com VK_SNAPSHOT) e lê o
/// resultado do clipboard — a hipótese é que o Print Screen físico
/// consegue capturar um frame "ao vivo" em jogos fullscreen exclusivo
/// onde o GdiScreenshotCapturer às vezes fica preso num frame antigo
/// (ver Game.AutoScreenshotStaleWarning), possivelmente porque o BitBlt
/// manual da GdiScreenshotCapturer é disparado por um atalho global que
/// mexe minimamente no foco da janela, enquanto o Print Screen não
/// interage com foco nenhum.
///
/// Ainda não temos confirmação de que isso realmente resolve o
/// problema, nem de que fica livre do "micro stutter" que o usuário
/// notou ao apertar Print Screen manualmente (suspeita: o engasgo vem
/// do hook do Xbox Game Bar no Print Screen, não da tecla em si) — é
/// exatamente isso que esse experimento existe pra testar.
///
/// Limitações conhecidas, de propósito não resolvidas aqui (é só o
/// protótipo pra validar a hipótese antes de decidir se vale integrar
/// de verdade):
///  - Sobrescreve o conteúdo atual do clipboard do usuário sem
///    restaurar depois.
///  - Se o Xbox Game Bar (ou outro programa) também escutar Print
///    Screen, o clipboard pode acabar com o resultado dele, não o
///    nosso — por isso o timeout curto de espera abaixo.
/// </summary>
public class PrintScreenScreenshotCapturer : IScreenshotCapturer
{
    private const int VK_SNAPSHOT = 0x2C;
    private const int INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_KEYUP = 0x0002;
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
    // (87), que foi exatamente o erro visto ao testar isso na prática).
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

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint numberOfInputs, Input[] inputs, int structSize);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern int GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    private const uint MAPVK_VK_TO_VSC = 0;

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
            PressPrintScreenKey();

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

    private static void PressPrintScreenKey()
    {
        // Preenche o scan code além do virtual key: alguns hooks de baixo
        // nível (é exatamente esse tipo de componente que reage ao Print
        // Screen pra escrever no clipboard) só reconhecem o evento se o
        // scan code também bater com o de uma tecla real -- deixar em 0
        // funciona pra maioria dos casos, mas não custa preencher direito.
        var scanCode = (ushort)MapVirtualKey(VK_SNAPSHOT, MAPVK_VK_TO_VSC);

        var inputs = new[]
        {
            new Input
            {
                Type = INPUT_KEYBOARD,
                Union = new InputUnion { Keyboard = new KeybdInput { VirtualKeyCode = VK_SNAPSHOT, ScanCode = scanCode, Flags = 0 } },
            },
            new Input
            {
                Type = INPUT_KEYBOARD,
                Union = new InputUnion { Keyboard = new KeybdInput { VirtualKeyCode = VK_SNAPSHOT, ScanCode = scanCode, Flags = KEYEVENTF_KEYUP } },
            },
        };

        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (sent != inputs.Length)
        {
            // SendInput manda 0 (ou menos que o esperado) quando o SO
            // bloqueia a injeção -- ex.: UIPI (User Interface Privilege
            // Isolation) impede um processo sem privilégio elevado de
            // injetar entrada em/perto de uma janela rodando como
            // administrador. Se o jogo testado roda elevado e o Penguin
            // não, é bem provável que seja essa a causa de o clipboard
            // nunca atualizar.
            var error = Marshal.GetLastWin32Error();
            FileLogger.Log($"[PrintScreenScreenshotCapturer] SendInput só processou {sent}/{inputs.Length} evento(s) -- GetLastError={error}. Se o jogo roda como administrador, tente rodar o Penguin como administrador também (UIPI bloqueia entrada simulada de processos com privilégio menor).");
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
