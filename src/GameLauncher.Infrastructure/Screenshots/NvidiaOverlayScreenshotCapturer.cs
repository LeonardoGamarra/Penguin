using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Interop;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Captura via NVIDIA Overlay: simula o atalho de "screenshot instantâneo"
/// (padrão Alt+F1) e move o PNG que a própria NVIDIA salva em
/// Vídeos\NVIDIA\&lt;nome do executável em minúsculo&gt;\ pro destino que o
/// GameScreenshotService pediu -- sem deixar um segundo arquivo pra trás
/// na pasta da NVIDIA (ver GameScreenshotService.CurrentCapturer).
///
/// Por que funciona onde BitBlt/clipboard falham em fullscreen exclusivo:
/// a captura acontece no nível do driver da GPU, lendo o framebuffer
/// direto da placa -- não depende do compositor do Windows (DWM), que é
/// exatamente o que os outros métodos precisam e não têm disponível
/// nesse modo (ver PrintScreenScreenshotCapturer, removido depois de
/// confirmar isso na prática).
///
/// Limitações conhecidas:
///  - Só funciona com GPU NVIDIA e o Overlay (GeForce Experience / app
///    NVIDIA) instalado, habilitado, com o atalho no padrão (Alt+F1).
///  - O nome da subpasta (executável em minúsculo, COM a extensão .exe)
///    foi confirmado empiricamente numa máquina só -- pode variar em
///    versões diferentes do app NVIDIA.
/// </summary>
public class NvidiaOverlayScreenshotCapturer : IScreenshotCapturer
{
    private const ushort VK_MENU = 0x12; // Alt
    private const ushort VK_F1 = 0x70;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    public bool CaptureWindow(IntPtr windowHandle, string outputFilePath)
    {
        var processFileName = ResolveProcessFileName(windowHandle);
        if (processFileName is null)
        {
            FileLogger.Log($"[NvidiaOverlayScreenshotCapturer] Não consegui resolver o processo dono da janela (handle {windowHandle}).");
            return false;
        }

        var folder = GetScreenshotsFolder(processFileName);
        var filesBefore = Directory.Exists(folder) ? new HashSet<string>(Directory.GetFiles(folder)) : new HashSet<string>();

        if (!SyntheticKeyboard.PressCombo(VK_MENU, VK_F1))
        {
            FileLogger.Log("[NvidiaOverlayScreenshotCapturer] Falha ao simular Alt+F1.");
            return false;
        }

        var newFile = WaitForNewFile(folder, filesBefore);
        if (newFile is null)
        {
            FileLogger.Log($"[NvidiaOverlayScreenshotCapturer] Nenhum arquivo novo apareceu em '{folder}' dentro de {CaptureTimeout.TotalSeconds}s -- overlay desativado, atalho diferente do padrão (Alt+F1), ou pasta com nome diferente do esperado.");
            return false;
        }

        WaitUntilFileStable(newFile);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputFilePath)!);
            // Move, não copia -- o arquivo original da NVIDIA não precisa
            // continuar existindo depois que já é "o" screenshot do
            // Penguin, senão ficaria duplicado (uma cópia lá, outra aqui).
            File.Move(newFile, outputFilePath, overwrite: true);
            return true;
        }
        catch (IOException ex)
        {
            FileLogger.LogException($"[NvidiaOverlayScreenshotCapturer] Falha ao mover '{newFile}' para '{outputFilePath}'", ex);
            return false;
        }
    }

    private static string? ResolveProcessFileName(IntPtr windowHandle)
    {
        GetWindowThreadProcessId(windowHandle, out var processId);
        if (processId == 0)
            return null;

        try
        {
            using var process = Process.GetProcessById((int)processId);
            // MainModule.ModuleName vem com a extensão (ex.:
            // "Mafia3DefinitiveEdition.exe") -- Process.ProcessName não,
            // e a pasta da NVIDIA usa o nome COM ".exe".
            return process.MainModule?.ModuleName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Processo pode ter fechado entre achar a janela e chegar aqui,
            // ou ser de outro usuário/elevado (acesso negado ao MainModule).
            return null;
        }
    }

    private static string GetScreenshotsFolder(string processFileName) =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "NVIDIA",
            processFileName.ToLowerInvariant());

    private static string? WaitForNewFile(string folder, HashSet<string> filesBefore)
    {
        var deadline = DateTime.UtcNow + CaptureTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (Directory.Exists(folder))
            {
                var candidate = Directory.GetFiles(folder)
                    .Where(f => !filesBefore.Contains(f))
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (candidate is not null)
                    return candidate;
            }

            Thread.Sleep(PollInterval);
        }

        return null;
    }

    /// <summary>
    /// A NVIDIA leva um instante pra terminar de gravar o PNG depois que o
    /// arquivo já apareceu na pasta -- espera o tamanho parar de mudar (e
    /// o arquivo não estar mais travado) antes de mover, senão corre o
    /// risco de mover um PNG pela metade.
    /// </summary>
    private static void WaitUntilFileStable(string filePath)
    {
        long lastSize = -1;
        for (var i = 0; i < 20; i++) // até ~3s (20 * 150ms)
        {
            try
            {
                var size = new FileInfo(filePath).Length;
                if (size == lastSize && size > 0)
                    return;
                lastSize = size;
            }
            catch (IOException)
            {
                // arquivo ainda travado pra escrita -- tenta de novo
            }

            Thread.Sleep(150);
        }
    }
}
