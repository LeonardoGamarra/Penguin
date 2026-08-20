using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Interop;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Captura via NVIDIA Overlay: simula o atalho de "screenshot instantâneo"
/// (padrão Alt+F1) e move o PNG que a própria NVIDIA salva em
/// Vídeos\NVIDIA\&lt;alguma pasta por jogo&gt;\ pro destino que o
/// GameScreenshotService pediu.
///
/// Por que funciona onde BitBlt/clipboard falham em fullscreen exclusivo:
/// a captura acontece no nível do driver da GPU, lendo o framebuffer
/// direto da placa -- não depende do compositor do Windows (DWM), que é
/// exatamente o que os outros métodos precisam e não têm disponível
/// nesse modo (ver README, "Nota sobre captura de screenshot").
///
/// O nome da subpasta que a NVIDIA usa varia por jogo e não segue uma
/// regra única -- confirmado na prática: a maioria usa o nome do
/// executável em minúsculo (ex.: "mafia3definitiveedition.exe"), mas
/// alguns usam o nome de exibição do jogo (ex.: GTA V salva em "Grand
/// Theft Auto V Enhanced", nada a ver com o executável). Por isso, em
/// vez de adivinhar a pasta ANTES de disparar o atalho, a estratégia
/// aqui é: dispara uma vez só, espera o arquivo novo aparecer em
/// QUALQUER subpasta dentro de Vídeos\NVIDIA\, e usa a pasta onde ele
/// realmente caiu -- isso já é prova suficiente de que é a pasta certa
/// (foi lá que um arquivo novo apareceu logo depois do atalho), então é
/// cacheada direto em Game.NvidiaScreenshotFolderName (ver
/// GameScreenshotService), sem precisar bater com nenhum palpite prévio.
/// O usuário ainda pode corrigir manualmente (ver
/// MainViewModel.EditNvidiaScreenshotFolder) se algum dia a detecção
/// automática errar (ex.: outro jogo tirou print no mesmo instante).
/// </summary>
public class NvidiaOverlayScreenshotCapturer
{
    private const ushort VK_MENU = 0x12; // Alt
    private const ushort VK_F1 = 0x70;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Simula Alt+F1 e move o PNG resultante pro destino pedido.
    /// </summary>
    /// <param name="outputFilePath">Onde salvar o resultado (mesma convenção usada pelo GdiScreenshotCapturer).</param>
    /// <param name="resolvedFolderName">Subpasta dentro de Vídeos\NVIDIA\ onde o arquivo apareceu -- sempre preenchida quando a captura tem sucesso, pra o chamador cachear (ver GameScreenshotService.CaptureViaNvidia).</param>
    public bool CaptureWindow(string outputFilePath, out string? resolvedFolderName)
    {
        resolvedFolderName = null;

        var nvidiaRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "NVIDIA");
        var filesBefore = Directory.Exists(nvidiaRoot)
            ? new HashSet<string>(Directory.GetFiles(nvidiaRoot, "*", SearchOption.AllDirectories))
            : new HashSet<string>();

        if (!SyntheticKeyboard.PressCombo(VK_MENU, VK_F1))
        {
            FileLogger.Log("[NvidiaOverlayScreenshotCapturer] Falha ao simular Alt+F1.");
            return false;
        }

        var newFile = WaitForNewFile(nvidiaRoot, filesBefore);
        if (newFile is null)
        {
            FileLogger.Log($"[NvidiaOverlayScreenshotCapturer] Nenhum arquivo novo apareceu em '{nvidiaRoot}' dentro de {CaptureTimeout.TotalSeconds}s -- overlay desativado, ou atalho diferente do padrão (Alt+F1).");
            return false;
        }

        WaitUntilFileStable(newFile);

        var actualFolderName = Path.GetFileName(Path.GetDirectoryName(newFile)!);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputFilePath)!);
            // Move, não copia -- o arquivo original da NVIDIA não precisa
            // continuar existindo depois de virar "o" screenshot do
            // Penguin, senão ficaria duplicado (uma cópia lá, outra aqui).
            File.Move(newFile, outputFilePath, overwrite: true);
        }
        catch (IOException ex)
        {
            FileLogger.LogException($"[NvidiaOverlayScreenshotCapturer] Falha ao mover '{newFile}' para '{outputFilePath}'", ex);
            return false;
        }

        // Só chega aqui com a captura já garantidamente bem-sucedida -- a
        // pasta onde o arquivo apareceu é, por definição, a pasta certa
        // desse jogo (foi lá que algo novo surgiu logo após o atalho).
        resolvedFolderName = actualFolderName;
        return true;
    }

    private static string? WaitForNewFile(string nvidiaRoot, HashSet<string> filesBefore)
    {
        var deadline = DateTime.UtcNow + CaptureTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (Directory.Exists(nvidiaRoot))
            {
                var candidate = Directory.GetFiles(nvidiaRoot, "*", SearchOption.AllDirectories)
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
