using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
/// QUALQUER subpasta dentro de Vídeos\NVIDIA\, e descobre onde ele
/// caiu depois -- isso acha o arquivo certo de primeira, sem precisar
/// testar candidato por candidato (o que exigiria várias esperas
/// seguidas, ou pior, vários Alt+F1 -- mais telas capturadas à toa).
/// Uma vez descoberta, a pasta é cacheada em Game.NvidiaScreenshotFolderName
/// (ver GameScreenshotService) só como referência/diagnóstico e pra
/// permitir correção manual (ver MainViewModel.EditNvidiaScreenshotFolder)
/// quando a pasta de verdade não bate com nenhum candidato conhecido.
/// </summary>
public class NvidiaOverlayScreenshotCapturer
{
    private const ushort VK_MENU = 0x12; // Alt
    private const ushort VK_F1 = 0x70;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    /// <summary>
    /// Simula Alt+F1 e move o PNG resultante pro destino pedido.
    /// </summary>
    /// <param name="windowHandle">Janela do jogo -- só usada pra resolver o processo dono (nome do executável), não pra recortar nada (a NVIDIA já entrega a imagem certa).</param>
    /// <param name="outputFilePath">Onde salvar o resultado (mesma convenção usada pelo GdiScreenshotCapturer).</param>
    /// <param name="gameDisplayName">Nome cadastrado do jogo -- um dos candidatos usados só pra decidir se cacheia a pasta encontrada, não influencia a busca em si.</param>
    /// <param name="cachedFolderName">Pasta já conhecida de uma captura anterior ou escolhida manualmente pelo usuário -- se ainda existir e tiver o arquivo novo, evita precisar reclassificar.</param>
    /// <param name="resolvedFolderName">Pasta onde o arquivo realmente apareceu, se ela bater com algum candidato conhecido (pra cachear) -- null se não achou nada pra cachear (mesmo com captura bem-sucedida).</param>
    public bool CaptureWindow(IntPtr windowHandle, string outputFilePath, string? gameDisplayName, string? cachedFolderName, out string? resolvedFolderName)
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
        var candidates = BuildCandidates(cachedFolderName, gameDisplayName, ResolveProcessFileName(windowHandle));
        if (candidates.Any(candidate => string.Equals(candidate, actualFolderName, StringComparison.OrdinalIgnoreCase)))
        {
            resolvedFolderName = actualFolderName;
        }
        else
        {
            FileLogger.Log($"[NvidiaOverlayScreenshotCapturer] Captura apareceu em '{actualFolderName}', que não bate com nenhum nome conhecido pra esse jogo -- não vou cachear. Se isso se repetir toda vez, considere selecionar a pasta manualmente na página do jogo.");
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputFilePath)!);
            // Move, não copia -- o arquivo original da NVIDIA não precisa
            // continuar existindo depois de virar "o" screenshot do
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

    /// <summary>Candidatos conhecidos pra esse jogo, na ordem de confiança (cache > nome do jogo > nome do executável) -- só usados pra decidir se a pasta onde o arquivo realmente caiu deve ser cacheada, não pra escolher onde procurar.</summary>
    private static List<string> BuildCandidates(string? cachedFolderName, string? gameDisplayName, string? processFileName)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(cachedFolderName))
            candidates.Add(cachedFolderName);
        if (!string.IsNullOrWhiteSpace(gameDisplayName))
            candidates.Add(gameDisplayName);
        if (processFileName is not null)
            candidates.Add(processFileName.ToLowerInvariant());
        return candidates;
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
            // e a pasta da NVIDIA (quando usa o executável) usa o nome
            // COM ".exe", em minúsculo.
            return process.MainModule?.ModuleName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Processo pode ter fechado entre achar a janela e chegar aqui,
            // ou ser de outro usuário/elevado (acesso negado ao MainModule).
            return null;
        }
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
