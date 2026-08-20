using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Interop;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// EXPERIMENTAL (branch experiment/printscreen-screenshot-capture) --
/// alternativa promissora ao PrintScreenScreenshotCapturer (esse último
/// não resolveu o problema de fullscreen exclusivo -- ver comentário
/// nele). Em vez de ler a tela por qualquer meio nosso, simula o atalho
/// de "screenshot instantâneo" do NVIDIA Overlay (padrão Alt+F1) e
/// aguarda o PNG aparecer na pasta que a própria NVIDIA usa
/// (Vídeos\NVIDIA\&lt;nome do executável em minúsculo&gt;\).
///
/// Por que isso deveria funcionar onde os outros falharam: a captura da
/// NVIDIA acontece no nível do driver da GPU, lendo o framebuffer direto
/// da placa -- não depende do compositor do Windows (DWM) igual
/// BitBlt/clipboard/Windows.Graphics.Capture dependem, então não deveria
/// sofrer da mesma limitação em fullscreen exclusivo.
///
/// Por que isso é mais seguro que a alternativa "hook tipo OBS": aqui a
/// gente não injeta nada no processo do jogo -- só aciona um recurso que
/// já existe, assinado pela própria NVIDIA e já tratado como confiável
/// pelos anticheats (é o overlay do driver da GPU, presente em quase
/// todo PC gamer NVIDIA).
///
/// Limitações conhecidas do protótipo:
///  - Só funciona se o usuário tiver GPU NVIDIA com o Overlay
///    (GeForce Experience / app NVIDIA) instalado e habilitado.
///  - Depende do atalho configurado ser o padrão (Alt+F1) -- se o
///    usuário mudou, isso não vai disparar nada.
///  - O nome da subpasta (nome do executável em minúsculo, COM a
///    extensão .exe) foi confirmado empiricamente numa máquina só;
///    pode variar em versões diferentes do app NVIDIA.
/// </summary>
public class NvidiaOverlayScreenshotCapturer
{
    private const ushort VK_MENU = 0x12; // Alt
    private const ushort VK_F1 = 0x70;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Simula Alt+F1 e espera o PNG novo aparecer na pasta de screenshots
    /// da NVIDIA pro processo dado. Retorna o caminho do arquivo (ainda
    /// dentro da pasta da NVIDIA, não copiado) ou null se não achou nada
    /// dentro do timeout.
    /// </summary>
    public string? Capture(string processName)
    {
        var folder = GetScreenshotsFolder(processName);
        var filesBefore = Directory.Exists(folder) ? new HashSet<string>(Directory.GetFiles(folder)) : new HashSet<string>();

        if (!SyntheticKeyboard.PressCombo(VK_MENU, VK_F1))
        {
            FileLogger.Log("[NvidiaOverlayScreenshotCapturer] Falha ao simular Alt+F1.");
            return null;
        }

        var newFile = WaitForNewFile(folder, filesBefore);
        if (newFile is null)
        {
            FileLogger.Log($"[NvidiaOverlayScreenshotCapturer] Nenhum arquivo novo apareceu em '{folder}' dentro de {CaptureTimeout.TotalSeconds}s -- overlay desativado, atalho diferente do padrão (Alt+F1), ou pasta com nome diferente do esperado.");
            return null;
        }

        WaitUntilFileStable(newFile);
        return newFile;
    }

    private static string GetScreenshotsFolder(string processName) =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "NVIDIA",
            processName.ToLowerInvariant());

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
    /// arquivo já apareceu na pasta -- espera o tamanho parar de mudar
    /// (e o arquivo não estar mais travado) antes de considerar pronto,
    /// senão corre o risco de copiar um PNG pela metade.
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
