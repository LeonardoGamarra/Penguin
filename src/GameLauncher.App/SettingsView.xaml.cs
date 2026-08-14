using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using GameLauncher.App.Localization;
using GameLauncher.App.ViewModels;

namespace GameLauncher.App;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private void OnSteamGridDbLinkClick(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true });
        e.Handled = true;
    }

    /// <summary>Irreversível (apaga histórico de sessão de todos os jogos) -- por isso pede confirmação aqui, igual "Remover jogo" na Biblioteca, em vez de ser um Command direto.</summary>
    private void OnResetPlaytimesClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var owner = Window.GetWindow(this);
        var result = MessageBox.Show(
            owner,
            Loc.Instance["Dialog_ResetPlaytimesMessage"],
            Loc.Instance["Dialog_ResetPlaytimesTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            viewModel.ResetAllPlaytimes();
    }
}
