using System.Collections.ObjectModel;
using System.Globalization;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.App.ViewModels;

public enum CalendarViewMode
{
    Month,
    Week,
    Year,
}

/// <summary>Item de exibição pro seletor Mês/Semana/Ano.</summary>
public record CalendarViewModeOption(string Label, CalendarViewMode Mode)
{
    public override string ToString() => Label;
}

/// <summary>
/// Calendário de rotina gamer, com três visões (Mês, Semana, Ano) que
/// compartilham a mesma seleção de dias e o mesmo painel de estatísticas
/// do período selecionado.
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
    /// Datas selecionadas — sobrevive à troca de período exibido de
    /// propósito, pra dar pra comparar dias de meses/semanas diferentes
    /// se o usuário quiser.
    /// </summary>
    private readonly HashSet<DateTime> _selectedDates = new();
    private DateTime? _selectionAnchor;

    /// <summary>
    /// Data-âncora do período atualmente exibido — o significado depende
    /// do modo: primeiro dia do mês (Mês), um dia qualquer da semana
    /// (Semana), ou 1º de janeiro do ano (Ano).
    /// </summary>
    private DateTime _periodAnchor;

    public ObservableCollection<CalendarDayViewModel> Days { get; } = new();
    public ObservableCollection<MonthTileViewModel> MonthTiles { get; } = new();
    public ObservableCollection<DayBarViewModel> DayBars { get; } = new();
    public ObservableCollection<GameDistributionViewModel> TopGamesInPeriod { get; } = new();

    /// <summary>Disparado sempre que a seleção muda — a view usa isso pra rolar até as estatísticas.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Cabeçalho dos dias da semana, segunda a domingo (mesma ordem da grade) — usado nas visões Mês e Semana.</summary>
    public IReadOnlyList<string> WeekdayHeaders { get; } =
        new[] { "Segunda-feira", "Terça-feira", "Quarta-feira", "Quinta-feira", "Sexta-feira", "Sábado", "Domingo" };

    public IReadOnlyList<CalendarViewModeOption> ViewModeOptions { get; } =
    [
        new CalendarViewModeOption("Mês", CalendarViewMode.Month),
        new CalendarViewModeOption("Semana", CalendarViewMode.Week),
        new CalendarViewModeOption("Ano", CalendarViewMode.Year),
    ];

    private CalendarViewModeOption _selectedViewModeOption;
    public CalendarViewModeOption SelectedViewModeOption
    {
        get => _selectedViewModeOption;
        set
        {
            SetField(ref _selectedViewModeOption, value);
            RaisePropertyChanged(nameof(IsDayGridView));
            RaisePropertyChanged(nameof(IsYearView));
            ReloadPeriod();
        }
    }

    private CalendarViewMode ViewMode => SelectedViewModeOption.Mode;

    /// <summary>Visões Mês e Semana usam a mesma grade de dias; só Ano usa os blocos de mês.</summary>
    public bool IsDayGridView => ViewMode != CalendarViewMode.Year;
    public bool IsYearView => ViewMode == CalendarViewMode.Year;

    public RelayCommand PreviousCommand { get; }
    public RelayCommand NextCommand { get; }
    public RelayCommand TodayCommand { get; }

    public string PeriodLabel => ViewMode switch
    {
        CalendarViewMode.Week => FormatWeekLabel(StartOfWeek(_periodAnchor)),
        CalendarViewMode.Year => _periodAnchor.Year.ToString(),
        _ => _periodAnchor.ToString("MMMM 'de' yyyy", PtBr),
    };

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

        _selectedViewModeOption = ViewModeOptions[0];

        PreviousCommand = new RelayCommand(() => Navigate(-1));
        NextCommand = new RelayCommand(() => Navigate(1));
        TodayCommand = new RelayCommand(() =>
        {
            _periodAnchor = AnchorFor(DateTime.Today, ViewMode);
            ReloadPeriod();
        });

        _periodAnchor = AnchorFor(DateTime.Today, ViewMode);
        ReloadPeriod();
    }

    /// <summary>Troca pro mês clicado num bloco da visão Ano.</summary>
    public void DrillIntoMonth(DateTime monthStart)
    {
        _periodAnchor = FirstDayOfMonth(monthStart);
        SelectedViewModeOption = ViewModeOptions[0]; // "Mês" -- o setter já recarrega o período
    }

    private static DateTime FirstDayOfMonth(DateTime date) => new(date.Year, date.Month, 1);

    private static DateTime AnchorFor(DateTime date, CalendarViewMode mode) => mode switch
    {
        CalendarViewMode.Year => new DateTime(date.Year, 1, 1),
        _ => FirstDayOfMonth(date),
    };

    private void Navigate(int direction)
    {
        _periodAnchor = ViewMode switch
        {
            CalendarViewMode.Week => _periodAnchor.AddDays(7 * direction),
            CalendarViewMode.Year => _periodAnchor.AddYears(direction),
            _ => _periodAnchor.AddMonths(direction),
        };
        ReloadPeriod();
    }

    private void ReloadPeriod()
    {
        RaisePropertyChanged(nameof(PeriodLabel));

        if (ViewMode == CalendarViewMode.Year)
            LoadYear();
        else if (ViewMode == CalendarViewMode.Week)
            LoadDayGrid(StartOfWeek(_periodAnchor), StartOfWeek(_periodAnchor).AddDays(6), treatAllAsInPeriod: true);
        else
            LoadDayGrid(StartOfWeek(_periodAnchor), EndOfWeek(_periodAnchor.AddMonths(1).AddDays(-1)), treatAllAsInPeriod: false);
    }

    /// <summary>
    /// Popula Days pra visão Mês (grade completa, semanas de fora do mês
    /// esmaecidas) ou Semana (os 7 dias já são o período inteiro, nada
    /// fica esmaecido por "estar fora do mês").
    /// </summary>
    private void LoadDayGrid(DateTime gridStart, DateTime gridEnd, bool treatAllAsInPeriod)
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var currentMonth = FirstDayOfMonth(_periodAnchor).Month;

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
                isInCurrentMonth: treatAllAsInPeriod || date.Month == currentMonth,
                isToday: date.Date == DateTime.Today,
                isFuture: date.Date > DateTime.Today,
                isSelected: _selectedDates.Contains(date.Date),
                allGames,
                GamesShownPerDay));
        }
    }

    /// <summary>Popula MonthTiles pra visão Ano: um bloco por mês, com o total jogado e o jogo mais jogado daquele mês.</summary>
    private void LoadYear()
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var year = _periodAnchor.Year;
        var currentMonthAnchor = FirstDayOfMonth(DateTime.Today);

        MonthTiles.Clear();
        for (var month = 1; month <= 12; month++)
        {
            var monthStart = new DateTime(year, month, 1);
            var monthEnd = monthStart.AddMonths(1).AddDays(-1);
            var perGameTotals = new Dictionary<Guid, TimeSpan>();
            var monthTotal = TimeSpan.Zero;

            for (var date = monthStart; date <= monthEnd; date = date.AddDays(1))
            {
                if (date > DateTime.Today)
                    break;

                foreach (var playtime in _sessionRepository.GetPlaytimeByDay(date))
                {
                    monthTotal += playtime.Duration;
                    perGameTotals[playtime.GameId] = perGameTotals.GetValueOrDefault(playtime.GameId) + playtime.Duration;
                }
            }

            var topGame = perGameTotals.OrderByDescending(kv => kv.Value).FirstOrDefault();
            var topGameName = topGame.Key != Guid.Empty ? GameName(games, topGame.Key) : null;

            MonthTiles.Add(new MonthTileViewModel(
                monthStart,
                monthTotal,
                topGameName,
                isCurrentMonth: monthStart == currentMonthAnchor,
                isFuture: monthStart > currentMonthAnchor));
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

    private static string FormatWeekLabel(DateTime weekStart)
    {
        var weekEnd = weekStart.AddDays(6);
        return weekStart.Month == weekEnd.Month
            ? $"{weekStart:d} – {weekEnd:d 'de' MMMM 'de' yyyy}"
            : $"{weekStart:d 'de' MMM} – {weekEnd:d 'de' MMM 'de' yyyy}";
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

/// <summary>Um bloco de mês na visão Ano — clicável, entra na visão Mês daquele mês.</summary>
public class MonthTileViewModel
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    public MonthTileViewModel(DateTime monthStart, TimeSpan totalPlaytime, string? topGameName, bool isCurrentMonth, bool isFuture)
    {
        MonthStart = monthStart;
        MonthLabel = monthStart.ToString("MMMM", PtBr);
        TotalPlaytime = totalPlaytime;
        TopGameName = topGameName;
        IsCurrentMonth = isCurrentMonth;
        IsFuture = isFuture;
    }

    public DateTime MonthStart { get; }
    public string MonthLabel { get; }
    public TimeSpan TotalPlaytime { get; }
    public bool HasPlaytime => TotalPlaytime > TimeSpan.Zero;
    public string TotalPlaytimeFormatted => CalendarViewModel.FormatDuration(TotalPlaytime);
    public string? TopGameName { get; }
    public bool IsCurrentMonth { get; }
    public bool IsFuture { get; }
}
