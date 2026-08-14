using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GameLauncher.App.ViewModels;
using Microsoft.Win32;

namespace GameLauncher.App;

public partial class LibraryView : UserControl
{
    private double _lastKnownViewportWidth = 900;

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

    private void OnScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _lastKnownViewportWidth = e.NewSize.Width;
    }

    /// <summary>
    /// "N por linha" é uma conveniência sobre o slider de tamanho: calcula
    /// a largura de card que faz N caberem na largura visível agora. Como
    /// o WrapPanel reflui livremente, isso é só uma estimativa boa o
    /// suficiente pra achar um tamanho de partida — a divisória exata pode
    /// variar um pixel ou dois pela barra de rolagem/arredondamento.
    /// </summary>
    private void SetColumnsPreset(int columns)
    {
        const double cardHorizontalMargin = 16; // Margin="8" de cada lado do card
        var rawWidth = (_lastKnownViewportWidth - columns * cardHorizontalMargin) / columns;
        ViewModel.TileWidth = Math.Clamp(rawWidth, 110, 360);
    }

    private void OnPreset3Click(object sender, RoutedEventArgs e) => SetColumnsPreset(3);
    private void OnPreset4Click(object sender, RoutedEventArgs e) => SetColumnsPreset(4);
    private void OnPreset5Click(object sender, RoutedEventArgs e) => SetColumnsPreset(5);
}
