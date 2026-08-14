using System.Collections.ObjectModel;
using System.Globalization;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Grade de mês (estilo agenda) mostrando, dentro de cada dia, os jogos
/// mais jogados naquele dia — o "calendário de rotina gamer".
/// </summary>
public class CalendarViewModel : ObservableObject
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    /// <summary>Quantos jogos mostrar por dia antes de resumir em "+N jogos".</summary>
    private const int GamesShownPerDay = 3;

    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;

    public ObservableCollection<CalendarDayViewModel> Days { get; } = new();

    /// <summary>Cabeçalho dos dias da semana, segunda a domingo (mesma ordem da grade).</summary>
    public IReadOnlyList<string> WeekdayHeaders { get; } =
        new[] { "Segunda-feira", "Terça-feira", "Quarta-feira", "Quinta-feira", "Sexta-feira", "Sábado", "Domingo" };

    public RelayCommand PreviousMonthCommand { get; }
    public RelayCommand NextMonthCommand { get; }
    public RelayCommand TodayCommand { get; }

    private DateTime _displayedMonth;
    public DateTime DisplayedMonth
    {
        get => _displayedMonth;
        private set
        {
            SetField(ref _displayedMonth, value);
            RaisePropertyChanged(nameof(MonthLabel));
            LoadMonth();
        }
    }

    public string MonthLabel => DisplayedMonth.ToString("MMMM 'de' yyyy", PtBr);

    public CalendarViewModel(IGameRepository gameRepository, ISessionRepository sessionRepository)
    {
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;

        PreviousMonthCommand = new RelayCommand(() => DisplayedMonth = DisplayedMonth.AddMonths(-1));
        NextMonthCommand = new RelayCommand(() => DisplayedMonth = DisplayedMonth.AddMonths(1));
        TodayCommand = new RelayCommand(() => DisplayedMonth = FirstDayOfMonth(DateTime.Today));

        _displayedMonth = FirstDayOfMonth(DateTime.Today);
        LoadMonth();
    }

    private static DateTime FirstDayOfMonth(DateTime date) => new(date.Year, date.Month, 1);

    /// <summary>
    /// A grade sempre mostra semanas completas (segunda a domingo), então
    /// alguns dias do mês anterior/seguinte aparecem esmaecidos preenchendo
    /// a primeira/última semana — igual qualquer calendário de agenda.
    /// </summary>
    private void LoadMonth()
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);

        var firstOfMonth = DisplayedMonth;
        var lastOfMonth = firstOfMonth.AddMonths(1).AddDays(-1);
        var gridStart = StartOfWeek(firstOfMonth);
        var gridEnd = EndOfWeek(lastOfMonth);

        Days.Clear();
        for (var date = gridStart; date <= gridEnd; date = date.AddDays(1))
        {
            var playtimes = _sessionRepository.GetPlaytimeByDay(date);

            var allGames = playtimes
                .Select(p => new DailyEntryViewModel(
                    games.TryGetValue(p.GameId, out var game) ? game.Name : "(jogo removido)", p.Duration))
                .ToList();

            Days.Add(new CalendarDayViewModel(
                date,
                isInCurrentMonth: date.Month == firstOfMonth.Month,
                isToday: date.Date == DateTime.Today,
                isFuture: date.Date > DateTime.Today,
                allGames,
                GamesShownPerDay));
        }
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var offset = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-offset).Date;
    }

    private static DateTime EndOfWeek(DateTime date)
    {
        var offset = ((int)DayOfWeek.Sunday - (int)date.DayOfWeek + 7) % 7;
        return date.AddDays(offset).Date;
    }
}

/// <summary>Um dia na grade do calendário — pode ser de fora do mês exibido (preenchimento de semana).</summary>
public class CalendarDayViewModel
{
    public CalendarDayViewModel(
        DateTime date, bool isInCurrentMonth, bool isToday, bool isFuture,
        IReadOnlyList<DailyEntryViewModel> allGames, int gamesShownPerDay)
    {
        Date = date;
        IsInCurrentMonth = isInCurrentMonth;
        IsToday = isToday;
        IsFuture = isFuture;
        TopGames = allGames.Take(gamesShownPerDay).ToList();
        OverflowCount = Math.Max(0, allGames.Count - gamesShownPerDay);

        // Tooltip com a lista completa (não só o top N mostrado no card) —
        // null quando não há nada jogado, pra não aparecer um balão vazio.
        TooltipText = allGames.Count > 0
            ? string.Join(Environment.NewLine, allGames.Select(g => $"{g.GameName} — {g.DurationFormatted}"))
            : null;
    }

    public DateTime Date { get; }
    public int DayNumber => Date.Day;
    public bool IsInCurrentMonth { get; }
    public bool IsToday { get; }
    public bool IsFuture { get; }

    /// <summary>Dias fora do mês atual ou ainda no futuro ficam visualmente esmaecidos.</summary>
    public bool IsDimmed => IsFuture || !IsInCurrentMonth;

    public IReadOnlyList<DailyEntryViewModel> TopGames { get; }
    public int OverflowCount { get; }
    public bool HasOverflow => OverflowCount > 0;
    public string OverflowText => OverflowCount == 1 ? "+1 jogo" : $"+{OverflowCount} jogos";

    public string? TooltipText { get; }
}

public class DailyEntryViewModel
{
    public DailyEntryViewModel(string gameName, TimeSpan duration)
    {
        GameName = gameName;
        Duration = duration;
    }

    public string GameName { get; }
    public TimeSpan Duration { get; }
    public string DurationFormatted => Duration.TotalHours >= 1
        ? $"{(int)Duration.TotalHours}h {Duration.Minutes:00}m"
        : $"{Duration.Minutes}m";
}
