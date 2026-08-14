using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;
using GameLauncher.Infrastructure.Screenshots;

namespace GameLauncher.App.ViewModels;

public class MainViewModel : ObservableObject
{
    private readonly IReadOnlyList<IPlatformScanner> _scanners;
    private readonly IReadOnlyDictionary<Platform, IGameLauncher> _launchersByPlatform;
    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly IProcessWatcher _processWatcher;
    private readonly IScreenshotRepository _screenshotRepository;
    private readonly GameScreenshotService _screenshotService;
    private readonly AutoScreenshotScheduler _autoScreenshotScheduler;

    public ObservableCollection<GameViewModel> Games { get; } = new();

    public RelayCommand RefreshLibraryCommand { get; }
    public RelayCommand<GameViewModel> LaunchGameCommand { get; }
    public RelayCommand<GameViewModel> OpenScreenshotsFolderCommand { get; }

    /// <summary>Opções de intervalo pro screenshot automático, em minutos.</summary>
    public IReadOnlyList<int> AutoScreenshotIntervalOptions { get; } = new[] { 5, 10, 15, 30, 60 };

    private string _statusMessage = "Pronto.";
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetField(ref _statusMessage, value);
    }

    private bool _autoScreenshotEnabled;
    public bool AutoScreenshotEnabled
    {
        get => _autoScreenshotEnabled;
        set
        {
            SetField(ref _autoScreenshotEnabled, value);
            if (value)
            {
                _autoScreenshotScheduler.Start();
                StatusMessage = $"Screenshot automático ativado (a cada {_autoScreenshotIntervalMinutes}min, enquanto algum jogo estiver rodando).";
            }
            else
            {
                _autoScreenshotScheduler.Stop();
                StatusMessage = "Screenshot automático desativado.";
            }
        }
    }

    private int _autoScreenshotIntervalMinutes = 10;
    public int AutoScreenshotIntervalMinutes
    {
        get => _autoScreenshotIntervalMinutes;
        set
        {
            SetField(ref _autoScreenshotIntervalMinutes, value);
            _autoScreenshotScheduler.SetInterval(TimeSpan.FromMinutes(value));
        }
    }

    public MainViewModel(
        IReadOnlyList<IPlatformScanner> scanners,
        IReadOnlyList<IGameLauncher> launchers,
        IGameRepository gameRepository,
        ISessionRepository sessionRepository,
        IProcessWatcher processWatcher,
        IScreenshotRepository screenshotRepository,
        GameScreenshotService screenshotService,
        AutoScreenshotScheduler autoScreenshotScheduler)
    {
        _scanners = scanners;
        _launchersByPlatform = launchers.ToDictionary(l => l.Platform);
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;
        _processWatcher = processWatcher;
        _screenshotRepository = screenshotRepository;
        _screenshotService = screenshotService;
        _autoScreenshotScheduler = autoScreenshotScheduler;

        RefreshLibraryCommand = new RelayCommand(RefreshLibrary);
        LaunchGameCommand = new RelayCommand<GameViewModel>(LaunchGame);
        OpenScreenshotsFolderCommand = new RelayCommand<GameViewModel>(OpenScreenshotsFolder);

        _processWatcher.GameStarted += OnGameStarted;
        _processWatcher.GameStopped += OnGameStopped;

        foreach (var launcher in launchers)
            launcher.LaunchStatusChanged += OnLaunchStatusChanged;

        _autoScreenshotScheduler.ScreenshotCaptured += OnAutoScreenshotCaptured;

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(Games.Select(g => g.Game).ToList());
        _processWatcher.Start();
    }

    /// <summary>Disparado pelo atalho global de screenshot (ver GlobalHotkey) — tira foto de todos os jogos em execução no momento.</summary>
    public void CaptureManualScreenshot()
    {
        var runningGames = Games.Where(g => g.IsRunning).ToList();
        if (runningGames.Count == 0)
        {
            StatusMessage = "Nenhum jogo em execução pra tirar screenshot.";
            return;
        }

        foreach (var gameViewModel in runningGames)
        {
            var screenshot = _screenshotService.TryCapture(gameViewModel.Game);
            StatusMessage = screenshot is not null
                ? $"Screenshot de '{gameViewModel.Name}' salvo."
                : $"Não consegui capturar a janela de '{gameViewModel.Name}'.";
        }
    }

    private void OnAutoScreenshotCaptured(object? sender, Screenshot screenshot)
    {
        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == screenshot.GameId);
            StatusMessage = $"Screenshot automático de '{vm?.Name ?? "jogo"}' salvo.";
        });
    }

    /// <summary>Chamado ao fechar a janela principal — libera o timer do screenshot automático.</summary>
    public void Shutdown() => _autoScreenshotScheduler.Dispose();

    private void OpenScreenshotsFolder(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        var folder = _screenshotService.GetGameScreenshotsDirectory(gameViewModel.Game);
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    private void RefreshLibrary()
    {
        StatusMessage = "Procurando jogos instalados...";

        var totalDiscovered = 0;
        foreach (var scanner in _scanners)
        {
            var discoveredGames = scanner.ScanInstalledGames();
            foreach (var game in discoveredGames)
                _gameRepository.Upsert(game);

            totalDiscovered += discoveredGames.Count;
        }

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(Games.Select(g => g.Game).ToList());

        StatusMessage = $"{totalDiscovered} jogo(s) encontrado(s).";
    }

    /// <summary>
    /// Registra um jogo apontado manualmente pelo usuário (fora de
    /// qualquer scanner automático) e recarrega a biblioteca. A escolha do
    /// arquivo/nome é responsabilidade da UI (code-behind) — o ViewModel só
    /// recebe o resultado já validado.
    /// </summary>
    public void AddManualGame(string executablePath, string name)
    {
        var game = new Game
        {
            Name = name,
            Platform = Platform.Manual,
            PlatformGameId = executablePath,
            ExecutablePath = executablePath,
            ProcessName = Path.GetFileName(executablePath),
        };

        _gameRepository.Upsert(game);
        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(Games.Select(g => g.Game).ToList());

        StatusMessage = $"'{name}' adicionado à biblioteca.";
    }

    /// <summary>
    /// Remove o jogo do launcher (não desinstala nada, só tira do nosso
    /// controle) e apaga o histórico de sessões dele junto, pra não deixar
    /// dados órfãos no banco. A confirmação com o usuário é responsabilidade
    /// da UI, antes de chamar este método.
    /// </summary>
    public void RemoveGame(GameViewModel gameViewModel)
    {
        _sessionRepository.DeleteByGame(gameViewModel.Game.Id);
        _screenshotRepository.DeleteByGame(gameViewModel.Game.Id);
        _gameRepository.Delete(gameViewModel.Game.Id);

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(Games.Select(g => g.Game).ToList());

        StatusMessage = $"'{gameViewModel.Name}' removido da biblioteca.";
    }

    private void LoadFromDatabase()
    {
        Games.Clear();
        foreach (var game in _gameRepository.GetAll())
        {
            var totalPlaytime = _sessionRepository.GetTotalPlaytime(game.Id);
            Games.Add(new GameViewModel(game, totalPlaytime));
        }
    }

    private void LaunchGame(GameViewModel? gameViewModel)
    {
        if (gameViewModel is null) return;

        if (!_launchersByPlatform.TryGetValue(gameViewModel.Game.Platform, out var launcher))
        {
            StatusMessage = $"Plataforma {gameViewModel.Game.Platform} ainda não suportada para lançamento.";
            return;
        }

        try
        {
            launcher.Launch(gameViewModel.Game);
            StatusMessage = $"Iniciando {gameViewModel.Name}...";
        }
        catch (Exception ex)
        {
            // Falhas síncronas (ex.: executável não encontrado) não podem
            // derrubar a UI inteira — viram mensagem de status.
            StatusMessage = $"Falha ao iniciar {gameViewModel.Name}: {ex.Message}";
        }
    }

    private void OnLaunchStatusChanged(object? sender, string message)
    {
        FileLogger.Log($"[MainViewModel] LaunchStatusChanged recebido: {message}");
        RunOnUiThread(() => StatusMessage = message);
    }

    private void OnGameStarted(object? sender, Game game)
    {
        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == game.Id);
            if (vm is not null)
            {
                vm.IsRunning = true;
                StatusMessage = $"{vm.Name} está em execução.";
            }
        });
    }

    private void OnGameStopped(object? sender, GameSession session)
    {
        _sessionRepository.Add(session);

        RunOnUiThread(() =>
        {
            var vm = Games.FirstOrDefault(g => g.Game.Id == session.GameId);
            if (vm is not null)
            {
                vm.IsRunning = false;
                vm.TotalPlaytime = _sessionRepository.GetTotalPlaytime(session.GameId);
                StatusMessage = $"{vm.Name}: sessão de {session.Duration:hh\\:mm\\:ss} registrada.";
            }
        });
    }

    private static void RunOnUiThread(Action action)
    {
        if (Application.Current?.Dispatcher is Dispatcher dispatcher && !dispatcher.CheckAccess())
            dispatcher.Invoke(action);
        else
            action();
    }
}
