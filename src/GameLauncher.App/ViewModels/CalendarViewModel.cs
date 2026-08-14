using System.Collections.ObjectModel;
using System.Globalization;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Grade de mês (estilo agenda) mostrando, dentro de cada dia, os jogos
/// mais jogados naquele dia — o "calendário de rotina gamer". Suporta
/// selecionar um ou mais dias (clique/Ctrl+clique/Shift+clique) pra ver
/// estatísticas do período selecionado.
/// </summary>
public class CalendarViewModel : ObservableObject
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    // WPF não renderiza emoji colorido em TextBlock/Run (usa glyph
    // monocromático da fonte de fallback) — por isso o ranking usa uma
    // bolinha colorida com essas cores em vez de emoji de medalha.
    private static readonly string[] MedalColors = { "#FFD700", "#C0C0C0", "#CD7F32" };

    /// <summary>Quantos jogos mostrar por dia antes de resumir em "+N jogos".</summary>
    private const int GamesShownPerDay = 3;

    /// <summary>Quantos jogos mostrar no ranking do período antes de resumir.</summary>
    private const int TopGamesShownInPeriod = 3;

    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;

    /// <summary>
    /// Datas selecionadas — sobrevive à troca de mês exibido de propósito,
    /// pra dar pra comparar dias de meses diferentes se o usuário quiser.
    /// </summary>
    private readonly HashSet<DateTime> _selectedDates = new();
    private DateTime? _selectionAnchor;

    public ObservableCollection<CalendarDayViewModel> Days { get; } = new();
    public ObservableCollection<DayBarViewModel> DayBars { get; } = new();
    public ObservableCollection<GameDistributionViewModel> TopGamesInPeriod { get; } = new();

    /// <summary>Disparado sempre que a seleção muda — a view usa isso pra rolar até as estatísticas.</summary>
    public event EventHandler? SelectionChanged;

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

    private bool _hasSelection;
    public bool HasSelection
    {
        get => _hasSelection;
        private set => SetField(ref _hasSelection, value);
    }

    private string _totalPlaytimeFormatted = string.Empty;
    public string TotalPlaytimeFormatted
    {
        get => _totalPlaytimeFormatted;
        private set => SetField(ref _totalPlaytimeFormatted, value);
    }

    private string _averagePerDayFormatted = string.Empty;
    public string AveragePerDayFormatted
    {
        get => _averagePerDayFormatted;
        private set => SetField(ref _averagePerDayFormatted, value);
    }

    private string _topGameSummary = string.Empty;
    public string TopGameSummary
    {
        get => _topGameSummary;
        private set => SetField(ref _topGameSummary, value);
    }

    private string _daysPlayedSummary = string.Empty;
    public string DaysPlayedSummary
    {
        get => _daysPlayedSummary;
        private set => SetField(ref _daysPlayedSummary, value);
    }

    private int _otherGamesCount;
    public int OtherGamesCount
    {
        get => _otherGamesCount;
        private set
        {
            SetField(ref _otherGamesCount, value);
            RaisePropertyChanged(nameof(HasOtherGames));
            RaisePropertyChanged(nameof(OtherGamesText));
        }
    }

    public bool HasOtherGames => OtherGamesCount > 0;
    public string OtherGamesText => OtherGamesCount == 1 ? "1 outro jogo" : $"{OtherGamesCount} outros jogos";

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
                isSelected: _selectedDates.Contains(date.Date),
                allGames,
                GamesShownPerDay));
        }
    }

    /// <summary>
    /// Clique simples troca a seleção pro dia clicado; Ctrl+clique
    /// adiciona/remove esse dia da seleção; Shift+clique seleciona o
    /// intervalo entre o último dia âncora e o clicado.
    /// </summary>
    public void SelectDay(DateTime date, bool isCtrlHeld, bool isShiftHeld)
    {
        date = date.Date;

        if (isShiftHeld && _selectionAnchor is { } anchor)
        {
            _selectedDates.Clear();
            foreach (var d in DateRange(anchor, date))
                _selectedDates.Add(d);
        }
        else if (isCtrlHeld)
        {
            if (!_selectedDates.Add(date))
                _selectedDates.Remove(date);
            _selectionAnchor = date;
        }
        else
        {
            _selectedDates.Clear();
            _selectedDates.Add(date);
            _selectionAnchor = date;
        }

        foreach (var day in Days)
            day.IsSelected = _selectedDates.Contains(day.Date);

        RecomputeSelectionStats();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private static IEnumerable<DateTime> DateRange(DateTime start, DateTime end)
    {
        if (start > end) (start, end) = (end, start);
        for (var d = start; d <= end; d = d.AddDays(1))
            yield return d;
    }

    private void RecomputeSelectionStats()
    {
        HasSelection = _selectedDates.Count > 0;
        if (!HasSelection)
        {
            DayBars.Clear();
            TopGamesInPeriod.Clear();
            OtherGamesCount = 0;
            return;
        }

        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var perGameTotals = new Dictionary<Guid, TimeSpan>();
        var dayTotals = new List<(DateTime Date, TimeSpan Total)>();
        var daysWithPlay = 0;

        foreach (var date in _selectedDates.OrderBy(d => d))
        {
            var playtimes = _sessionRepository.GetPlaytimeByDay(date);
            var dayTotalTicks = playtimes.Sum(p => p.Duration.Ticks);
            var dayTotal = TimeSpan.FromTicks(dayTotalTicks);
            dayTotals.Add((date, dayTotal));
            if (dayTotal > TimeSpan.Zero)
                daysWithPlay++;

            foreach (var playtime in playtimes)
                perGameTotals[playtime.GameId] = perGameTotals.GetValueOrDefault(playtime.GameId) + playtime.Duration;
        }

        var totalPlaytime = TimeSpan.FromTicks(dayTotals.Sum(d => d.Total.Ticks));
        var averagePerDay = TimeSpan.FromTicks(totalPlaytime.Ticks / _selectedDates.Count);

        TotalPlaytimeFormatted = FormatDuration(totalPlaytime);
        AveragePerDayFormatted = FormatDuration(averagePerDay);
        DaysPlayedSummary = $"{daysWithPlay} de {_selectedDates.Count}";

        var orderedGames = perGameTotals.OrderByDescending(kv => kv.Value).ToList();
        TopGameSummary = orderedGames.Count > 0
            ? $"{GameName(games, orderedGames[0].Key)} — {FormatDuration(orderedGames[0].Value)}"
            : "—";

        var maxDayTicks = dayTotals.Count > 0 ? dayTotals.Max(d => d.Total.Ticks) : 0;
        DayBars.Clear();
        foreach (var (date, total) in dayTotals)
            DayBars.Add(new DayBarViewModel(date, total, maxDayTicks));

        TopGamesInPeriod.Clear();
        for (var i = 0; i < Math.Min(TopGamesShownInPeriod, orderedGames.Count); i++)
        {
            var (gameId, duration) = orderedGames[i];
            TopGamesInPeriod.Add(new GameDistributionViewModel(i + 1, MedalColors[i], GameName(games, gameId), duration));
        }
        OtherGamesCount = Math.Max(0, orderedGames.Count - TopGamesShownInPeriod);
    }

    private static string GameName(IReadOnlyDictionary<Guid, Game> games, Guid gameId) =>
        games.TryGetValue(gameId, out var game) ? game.Name : "(jogo removido)";

    internal static string FormatDuration(TimeSpan duration) => duration.TotalHours >= 1
        ? $"{(int)duration.TotalHours}h {duration.Minutes:00}m"
        : $"{duration.Minutes}m";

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

/// <summary>
/// Um dia na grade do calendário — pode ser de fora do mês exibido
/// (preenchimento de semana). Precisa ser observável porque IsSelected
/// muda em resposta a clique sem precisar reconstruir a grade inteira.
/// </summary>
public class CalendarDayViewModel : ObservableObject
{
    public CalendarDayViewModel(
        DateTime date, bool isInCurrentMonth, bool isToday, bool isFuture, bool isSelected,
        IReadOnlyList<DailyEntryViewModel> allGames, int gamesShownPerDay)
    {
        Date = date;
        IsInCurrentMonth = isInCurrentMonth;
        IsToday = isToday;
        IsFuture = isFuture;
        _isSelected = isSelected;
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

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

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
    public string DurationFormatted => CalendarViewModel.FormatDuration(Duration);
}

/// <summary>Uma barra na lista "tempo jogado por dia" do período selecionado.</summary>
public class DayBarViewModel
{
    public DayBarViewModel(DateTime date, TimeSpan duration, long maxDurationTicks)
    {
        Date = date;
        Duration = duration;
        BarRatio = maxDurationTicks > 0 ? (double)duration.Ticks / maxDurationTicks : 0;
    }

    public DateTime Date { get; }
    public int DayNumber => Date.Day;
    public TimeSpan Duration { get; }

    /// <summary>0 a 1 — proporção em relação ao dia com mais tempo jogado no período.</summary>
    public double BarRatio { get; }

    public string DurationFormatted => CalendarViewModel.FormatDuration(Duration);
}

/// <summary>Um item no ranking "jogos mais jogados no período".</summary>
public class GameDistributionViewModel
{
    public GameDistributionViewModel(int rank, string medalColor, string gameName, TimeSpan duration)
    {
        Rank = rank;
        MedalColor = medalColor;
        GameName = gameName;
        Duration = duration;
    }

    public int Rank { get; }
    public string MedalColor { get; }
    public string GameName { get; }
    public TimeSpan Duration { get; }
    public string DurationFormatted => CalendarViewModel.FormatDuration(Duration);
}
