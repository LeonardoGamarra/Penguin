using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GameLauncher.App.ViewModels;
using Microsoft.Win32;

namespace GameLauncher.App;

public partial class LibraryView : UserControl
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public LibraryView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>
    /// Monta a grade (jogos + card fixo "Adicionar Jogo" no final) aqui,
    /// não em XAML: CollectionContainer não é FrameworkElement, então
    /// {Binding GamesView} dentro dele não herda DataContext e falha
    /// silenciosamente — só o card de adicionar aparecia.
    /// </summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        GamesItemsControl.ItemsSource = new CompositeCollection
        {
            new CollectionContainer { Collection = viewModel.GamesView },
            AddGameTileViewModel.Instance,
        };
    }

    private void OnAddManualGame()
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

    private void OnAddGameCardClick(object sender, RoutedEventArgs e) => OnAddManualGame();

    private void OnPlayGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.LaunchGameCommand.Execute(gameViewModel);
    }

    private void OnShowDetailClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.ShowGameDetailCommand.Execute(gameViewModel);
    }

    private void OnOpenScreenshotsFolderClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.OpenScreenshotsFolderCommand.Execute(gameViewModel);
    }

    private void OnRenameGameClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameViewModel gameViewModel)
            return;

        var owner = Window.GetWindow(this);
        var dialog = new RenameGameWindow(gameViewModel.Name) { Owner = owner };

        if (dialog.ShowDialog() == true)
            ViewModel.RenameGame(gameViewModel, dialog.NewName);
    }

    /// <summary>Ocultar/desocultar é reversível com um clique só — não precisa de confirmação, diferente de remover.</summary>
    private void OnToggleHiddenClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is GameViewModel gameViewModel)
            ViewModel.ToggleHiddenCommand.Execute(gameViewModel);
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

    /// <summary>
    /// Um botão só, cuja ação depende do estado atual da campanha — tanto
    /// concluir quanto resetar pedem confirmação, porque as duas ações
    /// gravam/apagam dado permanente e não devem ser acidentais.
    /// </summary>
    private void OnCampaignButtonClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not GameDetailViewModel detail)
            return;

        var owner = Window.GetWindow(this);

        switch (detail.CampaignState)
        {
            case CampaignState.NotStarted:
                detail.StartCampaign();
                break;

            case CampaignState.InProgress:
                var completeResult = MessageBox.Show(
                    owner,
                    $"Confirma que zerou a campanha de '{detail.Game.Name}'? Isso registra a data de conclusão e o tempo jogado até aqui — não dá pra desfazer.",
                    "Concluir campanha",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (completeResult == MessageBoxResult.Yes)
                    detail.CompleteCampaign();
                break;

            case CampaignState.Completed:
                var resetResult = MessageBox.Show(
                    owner,
                    $"Resetar a campanha de '{detail.Game.Name}'? Isso apaga a data de início/fim registrada — ela deixa de contar como zerada no calendário e não dá pra desfazer.",
                    "Resetar campanha",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (resetResult == MessageBoxResult.Yes)
                    detail.ResetCampaign();
                break;
        }
    }

    /// <summary>
    /// Abre a screenshot no visualizador de imagens padrão do Windows —
    /// mais simples e mais capaz (zoom, navegação) do que construir uma
    /// janela de visualização própria, e o usuário já vai reconhecer o app.
    /// </summary>
    private void OnScreenshotThumbnailClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ScreenshotThumbnailViewModel screenshot)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = screenshot.FilePath,
            UseShellExecute = true,
        });
    }

}
