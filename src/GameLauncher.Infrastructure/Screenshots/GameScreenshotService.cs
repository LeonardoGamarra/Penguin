using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.Infrastructure.Screenshots;

/// <summary>
/// Ponto único usado tanto pela captura manual (atalho) quanto pela
/// automática (intervalo): acha a janela do jogo, tira o screenshot,
/// organiza em disco (uma pasta por jogo) e salva o metadado no banco.
/// </summary>
public class GameScreenshotService
{
    private readonly IScreenshotCapturer _capturer;
    private readonly IScreenshotRepository _repository;
    private readonly string _screenshotsRootDirectory;

    public GameScreenshotService(IScreenshotCapturer capturer, IScreenshotRepository repository, string screenshotsRootDirectory)
    {
        _capturer = capturer;
        _repository = repository;
        _screenshotsRootDirectory = screenshotsRootDirectory;
    }

    public string GetGameScreenshotsDirectory(Game game) =>
        Path.Combine(_screenshotsRootDirectory, SanitizeFolderName(game.Name));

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

        if (!_capturer.CaptureWindow(windowHandle, filePath))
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

    /// <summary>
    /// Mesma busca de janela usada por TryCapture, exposta separadamente
    /// pra caminhos experimentais que precisam só do handle sem tirar
    /// screenshot nenhuma (ver PrintScreenScreenshotCapturer / branch
    /// experiment/printscreen-screenshot-capture).
    /// </summary>
    public static IntPtr FindWindowHandle(Game game) => FindGameWindowHandle(game);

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
