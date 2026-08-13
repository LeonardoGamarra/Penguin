using System.ComponentModel;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;

namespace GameLauncher.App.ViewModels;

/// <summary>
/// Envelope de exibição em volta de um Game — mantém a entidade de domínio
/// limpa e concentra aqui só o que é responsabilidade da UI (formatação,
/// estado "está rodando agora?", etc.).
/// </summary>
public class GameViewModel : ObservableObject
{
    public Game Game { get; }

    public GameViewModel(Game game, TimeSpan totalPlaytime)
    {
        Game = game;
        _totalPlaytime = totalPlaytime;
    }

    public string Name => Game.Name;
    public string Platform => Game.Platform.ToString();

    private TimeSpan _totalPlaytime;
    public TimeSpan TotalPlaytime
    {
        get => _totalPlaytime;
        set
        {
            SetField(ref _totalPlaytime, value);
            RaisePropertyChanged(nameof(TotalPlaytimeFormatted));
        }
    }

    public string TotalPlaytimeFormatted => FormatDuration(TotalPlaytime);

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        set => SetField(ref _isRunning, value);
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
            return $"{(int)duration.TotalHours}h {duration.Minutes}min";
        return $"{duration.Minutes}min";
    }
}
