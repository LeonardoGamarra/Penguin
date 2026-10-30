using System.Windows.Media;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;

namespace Penguin.App.ViewModels;

/// <summary>Uma linha de "Jogos recentes" do menu da bandeja.</summary>
public sealed class TrayRecentGame
{
    public TrayRecentGame(GameViewModel game, string subtitle)
    {
        Game = game;
        Name = game.Name;
        Cover = game.CoverImage;
        Subtitle = subtitle;
    }

    public GameViewModel Game { get; }
    public string Name { get; }
    public ImageSource? Cover { get; }
    public string Subtitle { get; }
}

/// <summary>
/// Dados do menu da bandeja (ver TrayMenuWindow): jogo rodando agora, os últimos jogos e o interruptor das
/// screenshots automáticas (espelha MainViewModel). Remontado toda vez que o menu abre (ver Refresh).
/// </summary>
public sealed class TrayMenuViewModel : ObservableObject
{
    private const int RecentGamesShown = 3;

    private readonly MainViewModel _library;

    public TrayMenuViewModel(MainViewModel library)
    {
        _library = library;
        _library.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.AutoScreenshotEnabled))
                RaisePropertyChanged(nameof(AutoScreenshotEnabled));
        };
    }

    public bool AutoScreenshotEnabled
    {
        get => _library.AutoScreenshotEnabled;
        set
        {
            if (_library.AutoScreenshotEnabled != value)
                _library.AutoScreenshotEnabled = value;
        }
    }

    private string _runningText = string.Empty;
    public string RunningText
    {
        get => _runningText;
        private set => SetField(ref _runningText, value);
    }

    private bool _hasRunning;
    public bool HasRunning
    {
        get => _hasRunning;
        private set => SetField(ref _hasRunning, value);
    }

    private IReadOnlyList<TrayRecentGame> _recentGames = Array.Empty<TrayRecentGame>();
    public IReadOnlyList<TrayRecentGame> RecentGames
    {
        get => _recentGames;
        private set
        {
            SetField(ref _recentGames, value);
            RaisePropertyChanged(nameof(HasNoRecent));
        }
    }

    public bool HasNoRecent => _recentGames.Count == 0;

    /// <summary>Relê o estado atual da biblioteca (jogo rodando, últimos jogados) -- chamado a cada abertura do menu.</summary>
    public void Refresh()
    {
        var running = _library.Games.FirstOrDefault(g => g.IsRunning);
        HasRunning = running is not null;
        RunningText = running is null
            ? string.Empty
            : Loc.Instance.Format("Tray_Running", running.Name, CalendarViewModel.FormatDuration(DateTime.UtcNow - (running.RunningSince ?? DateTime.UtcNow)));

        RecentGames = _library.Games
            .Where(g => g.LastPlayedAt is not null && !g.IsHidden && !g.IsUninstalled)
            .OrderByDescending(g => g.LastPlayedAt)
            .Take(RecentGamesShown)
            .Select(g => new TrayRecentGame(g, Subtitle(g)))
            .ToList();

        RaisePropertyChanged(nameof(AutoScreenshotEnabled));
    }

    private static string Subtitle(GameViewModel game)
    {
        var playtime = CalendarViewModel.FormatDuration(game.TotalPlaytime);
        var daysAgo = (DateTime.Today - game.LastPlayedAt!.Value.ToLocalTime().Date).Days;
        return daysAgo switch
        {
            <= 0 => Loc.Instance.Format("Tray_PlayedToday", playtime),
            1 => Loc.Instance.Format("Tray_PlayedYesterday", playtime),
            _ => Loc.Instance.Format("Tray_PlayedDaysAgo", daysAgo, playtime),
        };
    }
}
