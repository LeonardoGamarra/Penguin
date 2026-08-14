using System.Windows;
using GameLauncher.App.ViewModels;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.App;

public partial class CalendarWindow : Window
{
    public CalendarWindow(IGameRepository gameRepository, ISessionRepository sessionRepository)
    {
        InitializeComponent();
        DataContext = new CalendarViewModel(gameRepository, sessionRepository);
    }
}
