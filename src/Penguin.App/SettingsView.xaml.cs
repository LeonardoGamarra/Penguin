using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using Microsoft.Win32;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App;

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

    private void OnChangeScreenshotsFolderClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var owner = Window.GetWindow(this);
        var folderDialog = new OpenFolderDialog
        {
            Title = Loc.Instance["Dialog_SelectScreenshotsFolder"],
            InitialDirectory = System.IO.Directory.Exists(viewModel.ScreenshotsDirectory) ? viewModel.ScreenshotsDirectory : null,
        };

        if (folderDialog.ShowDialog(owner) != true)
            return;

        var newDirectory = folderDialog.FolderName;
        if (string.Equals(System.IO.Path.GetFullPath(newDirectory), System.IO.Path.GetFullPath(viewModel.ScreenshotsDirectory), StringComparison.OrdinalIgnoreCase))
            return;

        var migrateResult = MessageBox.Show(
            owner,
            Loc.Instance.Format("Dialog_MigrateScreenshotsMessageFormat", viewModel.ScreenshotsDirectory, newDirectory),
            Loc.Instance["Dialog_MigrateScreenshotsTitle"],
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (migrateResult == MessageBoxResult.Cancel)
            return;

        viewModel.ChangeScreenshotsDirectory(newDirectory, migrateExisting: migrateResult == MessageBoxResult.Yes);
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
