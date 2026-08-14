using System.Windows;
using System.Windows.Controls;
using GameLauncher.App.ViewModels;
using Microsoft.Win32;

namespace GameLauncher.App;

public partial class LibraryView : UserControl
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public LibraryView()
    {
        InitializeComponent();
    }

    private void OnAddManualGameClick(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);

        var fileDialog = new OpenFileDialog
        {
            Title = "Selecione o executável do jogo",
            Filter = "Executáveis (*.exe)|*.exe",
        };

        if (fileDialog.ShowDialog(owner) != true)
            return;

        var suggestedName = System.IO.Path.GetFileNameWithoutExtension(fileDialog.FileName);
        var nameDialog = new AddManualGameWindow(fileDialog.FileName, suggestedName) { Owner = owner };

        if (nameDialog.ShowDialog() != true)
            return;

        ViewModel.AddManualGame(nameDialog.ExecutablePath, nameDialog.GameName);
    }

    private void OnPlayGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.LaunchGameCommand.Execute(gameViewModel);
    }

    private void OnOpenScreenshotsFolderClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.OpenScreenshotsFolderCommand.Execute(gameViewModel);
    }

    private void OnRemoveGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var owner = Window.GetWindow(this);
        var result = MessageBox.Show(
            owner,
            $"Remover '{gameViewModel.Name}' da biblioteca? Isso não desinstala o jogo, só tira ele do nosso controle (incluindo o histórico de tempo jogado e screenshots).",
            "Remover jogo",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result == MessageBoxResult.Yes)
            ViewModel.RemoveGame(gameViewModel);
    }
}
