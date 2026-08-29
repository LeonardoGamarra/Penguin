using System.Diagnostics;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Penguin.Infrastructure.Diagnostics;

namespace Penguin.Infrastructure.Screenshots;

/// <summary>
/// Ponto único usado tanto pela captura manual (atalho) quanto pela
/// automática (intervalo): acha a janela do jogo, tira o screenshot,
/// organiza em disco (uma pasta por jogo) e salva o metadado no banco.
/// </summary>
public class GameScreenshotService
{
    private readonly IScreenshotCapturer _standardCapturer;
    private readonly NvidiaOverlayScreenshotCapturer _nvidiaCapturer;
    private readonly IScreenshotRepository _repository;
    private readonly IGameRepository _gameRepository;

    /// <summary>
    /// Qual capturer usar -- vale tanto pra TryCapture chamado pelo atalho
    /// manual (F9) quanto pelo AutoScreenshotScheduler, já que os dois
    /// passam pelo mesmo GameScreenshotService. Trocável em tempo real
    /// (ver MainViewModel.SelectedScreenshotCaptureMode), sem precisar
    /// reiniciar o app.
    /// </summary>
    public ScreenshotCaptureMode CaptureMode { get; set; } = ScreenshotCaptureMode.Standard;

    /// <summary>
    /// Pasta raiz onde as próximas screenshots são salvas (uma subpasta
    /// por jogo dentro dela) -- trocável em tempo real (ver
    /// MainViewModel.ChangeScreenshotsDirectory), sem precisar reiniciar
    /// o app. Trocar isso NÃO move sozinho as screenshots já tiradas na
    /// pasta antiga -- ver ScreenshotFolderMigrator pra isso.
    /// </summary>
    public string ScreenshotsRootDirectory { get; set; }

    public GameScreenshotService(IScreenshotCapturer standardCapturer, NvidiaOverlayScreenshotCapturer nvidiaCapturer, IScreenshotRepository repository, IGameRepository gameRepository, string screenshotsRootDirectory)
    {
        _standardCapturer = standardCapturer;
        _nvidiaCapturer = nvidiaCapturer;
        _repository = repository;
        _gameRepository = gameRepository;
        ScreenshotsRootDirectory = screenshotsRootDirectory;
    }

    /// <summary>Pasta padrão (%LOCALAPPDATA%\Penguin\Screenshots) usada quando o usuário nunca escolheu outra -- ver AppSettings.ScreenshotsDirectory.</summary>
    public static string GetDefaultScreenshotsRootDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Penguin", "Screenshots");

    public string GetGameScreenshotsDirectory(Game game) =>
        Path.Combine(ScreenshotsRootDirectory, SanitizeFolderName(game.Name));

    /// <summary>Tenta tirar um screenshot do jogo. Retorna null se o jogo não tem uma janela visível encontrável, ou se a captura em si falhar.</summary>
    public Screenshot? TryCapture(Game game)
    {
        var windowHandle = FindGameWindowHandle(game);
        if (windowHandle == IntPtr.Zero)
        {
            FileLogger.Log($"[GameScreenshotService] Nenhuma janela encontrada para '{game.Name}' (processo '{game.ProcessName}') -- screenshot não tirada.");
            return null;
        }

        var gameDir = GetGameScreenshotsDirectory(game);
        var fileName = $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png";
        var filePath = Path.Combine(gameDir, fileName);

        var captured = CaptureMode == ScreenshotCaptureMode.Nvidia
            ? CaptureViaNvidia(game, filePath)
            : _standardCapturer.CaptureWindow(windowHandle, filePath);

        if (!captured)
        {
            FileLogger.Log($"[GameScreenshotService] CaptureWindow falhou para '{game.Name}' (handle {windowHandle}) -- ver log de exceção acima, se houver.");
            return null;
        }

        var screenshot = new Screenshot
        {
            GameId = game.Id,
            TakenAt = DateTime.Now,
            FilePath = filePath,
        };
        _repository.Add(screenshot);
        return screenshot;
    }

    private bool CaptureViaNvidia(Game game, string filePath)
    {
        var captured = _nvidiaCapturer.CaptureWindow(filePath, out var resolvedFolderName);

        // A pasta onde o arquivo apareceu já é prova suficiente de que é
        // a pasta certa (ver NvidiaOverlayScreenshotCapturer) -- cacheia
        // sempre que mudar, sem exigir que bata com nenhum palpite prévio.
        // Evita escrever no banco à toa quando já é a mesma de antes.
        if (captured && resolvedFolderName is not null && resolvedFolderName != game.NvidiaScreenshotFolderName)
        {
            game.NvidiaScreenshotFolderName = resolvedFolderName;
            _gameRepository.SetNvidiaScreenshotFolderName(game.Id, resolvedFolderName);
        }

        return captured;
    }

    private static IntPtr FindGameWindowHandle(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.ProcessName))
            return IntPtr.Zero;

        var nameWithoutExtension = Path.GetFileNameWithoutExtension(game.ProcessName);
        var processes = Process.GetProcessesByName(nameWithoutExtension);
        try
        {
            foreach (var process in processes)
            {
                if (process.MainWindowHandle != IntPtr.Zero)
                    return process.MainWindowHandle;
            }

            // Process.MainWindowHandle vem vazio com alguma frequência em
            // janelas sem moldura/barra de título -- comum no modo "tela
            // cheia em janela" (borderless fullscreen), que a heurística
            // interna do .NET não reconhece de forma confiável como
            // "janela principal" do processo. Fallback: procura a maior
            // janela top-level visível entre o processo rastreado E TODOS
            // os processos filhos/descendentes dele -- alguns launchers
            // (ex.: Minecraft Launcher) continuam rodando em segundo plano
            // e abrem o jogo de verdade num processo filho separado, com a
            // janela de verdade (é por isso que o tempo de jogo continua
            // sendo contado, mas o processo rastreado em si não tem janela).
            var candidateProcessIds = new HashSet<int>();
            foreach (var process in processes)
                candidateProcessIds.UnionWith(ProcessTree.GetProcessAndDescendants(process.Id));

            return WindowFinder.FindLargestVisibleWindow(candidateProcessIds);
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    private static string SanitizeFolderName(string name)
    {
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
            name = name.Replace(invalidChar, '_');
        return name;
    }
}
