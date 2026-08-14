using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.App.ViewModels;

public class MainViewModel : ObservableObject
{
    private readonly IReadOnlyList<IPlatformScanner> _scanners;
    private readonly IReadOnlyDictionary<Platform, IGameLauncher> _launchersByPlatform;
    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly IProcessWatcher _processWatcher;

    public ObservableCollection<GameViewModel> Games { get; } = new();

    public RelayCommand RefreshLibraryCommand { get; }
    public RelayCommand<GameViewModel> LaunchGameCommand { get; }

    private string _statusMessage = "Pronto.";
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetField(ref _statusMessage, value);
    }

    public MainViewModel(
        IReadOnlyList<IPlatformScanner> scanners,
        IReadOnlyList<IGameLauncher> launchers,
        IGameRepository gameRepository,
        ISessionRepository sessionRepository,
        IProcessWatcher processWatcher)
    {
        _scanners = scanners;
        _launchersByPlatform = launchers.ToDictionary(l => l.Platform);
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;
        _processWatcher = processWatcher;

        RefreshLibraryCommand = new RelayCommand(RefreshLibrary);
        LaunchGameCommand = new RelayCommand<GameViewModel>(LaunchGame);

        _processWatcher.GameStarted += OnGameStarted;
        _processWatcher.GameStopped += OnGameStopped;

        foreach (var launcher in launchers)
            launcher.LaunchStatusChanged += OnLaunchStatusChanged;

        LoadFromDatabase();
        _processWatcher.SetWatchedLibrary(Games.Select(g => g.Game).ToList());
        _processWatcher.Start();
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
