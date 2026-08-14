using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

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

    /// <summary>Tenta tirar um screenshot do jogo. Retorna null se o jogo não tem uma janela visível encontrável.</summary>
    public Screenshot? TryCapture(Game game)
    {
        var windowHandle = FindGameWindowHandle(game);
        if (windowHandle == IntPtr.Zero)
            return null;

        var gameDir = GetGameScreenshotsDirectory(game);
        var fileName = $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png";
        var filePath = Path.Combine(gameDir, fileName);

        if (!_capturer.CaptureWindow(windowHandle, filePath))
            return null;

        var screenshot = new Screenshot
        {
            GameId = game.Id,
            TakenAt = DateTime.Now,
            FilePath = filePath,
        };
        _repository.Add(screenshot);
        return screenshot;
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
            return IntPtr.Zero;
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
