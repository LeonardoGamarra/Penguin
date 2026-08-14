using System.Collections.ObjectModel;
using System.Globalization;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Mostra, para um dia selecionado, os jogos jogados naquele dia
/// ordenados do maior tempo pro menor — a base visual do "calendário de
/// rotina gamer".
/// </summary>
public class CalendarViewModel : ObservableObject
{
    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;

    public ObservableCollection<DailyEntryViewModel> Entries { get; } = new();

    public RelayCommand PreviousDayCommand { get; }
    public RelayCommand NextDayCommand { get; }
    public RelayCommand TodayCommand { get; }

    private DateTime _selectedDate;
    public DateTime SelectedDate
    {
        get => _selectedDate;
        private set
        {
            SetField(ref _selectedDate, value);
            RaisePropertyChanged(nameof(SelectedDateFormatted));
            LoadEntries();
        }
    }

    public string SelectedDateFormatted =>
        SelectedDate.ToString("dddd, d 'de' MMMM 'de' yyyy", new CultureInfo("pt-BR"));

    public string TotalPlaytimeFormatted => FormatDuration(TimeSpan.FromTicks(Entries.Sum(e => e.Duration.Ticks)));

    public CalendarViewModel(IGameRepository gameRepository, ISessionRepository sessionRepository)
    {
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;

        PreviousDayCommand = new RelayCommand(() => SelectedDate = SelectedDate.AddDays(-1));
        NextDayCommand = new RelayCommand(() => SelectedDate = SelectedDate.AddDays(1));
        TodayCommand = new RelayCommand(() => SelectedDate = DateTime.Today);

        _selectedDate = DateTime.Today;
        LoadEntries();
    }

    private void LoadEntries()
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var playtimes = _sessionRepository.GetPlaytimeByDay(SelectedDate);

        Entries.Clear();
        foreach (var playtime in playtimes)
        {
            var gameName = games.TryGetValue(playtime.GameId, out var game) ? game.Name : "(jogo removido)";
            Entries.Add(new DailyEntryViewModel(gameName, playtime.Duration));
        }

        RaisePropertyChanged(nameof(TotalPlaytimeFormatted));
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
            return $"{(int)duration.TotalHours}h {duration.Minutes}min";
        if (duration.TotalMinutes >= 1)
            return $"{duration.Minutes}min";
        return $"{duration.Seconds}s";
    }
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
        ? $"{(int)Duration.TotalHours}h {Duration.Minutes}min"
        : $"{Duration.Minutes}min";
}
