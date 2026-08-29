using System.Windows;
using System.Windows.Controls;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App;

public partial class MemoriesView : UserControl
{
    private MemoriesViewModel ViewModel => (MemoriesViewModel)DataContext;

    public MemoriesView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Abre a screenshot no visualizador de imagens padrão do Windows --
    /// mesma ideia do menu de contexto da página de detalhes (ver
    /// LibraryView.OnScreenshotOpenExternallyClick).
    /// </summary>
    private void OnOpenExternallyClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = screenshot.FilePath,
            UseShellExecute = true,
        });
    }

    /// <summary>Abre o Explorer já com o arquivo selecionado (não só a pasta) -- mesma ideia do menu de contexto da página de detalhes (ver LibraryView.OnScreenshotOpenContainingFolderClick).</summary>
    private void OnOpenContainingFolderClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{screenshot.FilePath}\"",
        });
    }

    /// <summary>Abre o diálogo de legenda pré-preenchido com a legenda atual (se tiver) -- mesma ideia do menu de contexto da página de detalhes (ver LibraryView.OnScreenshotAddCaptionClick).</summary>
    private void OnAddCaptionClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        var dialog = new ScreenshotCaptionWindow(screenshot.Caption) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            ViewModel.SetCaption(screenshot, dialog.Caption);
    }

    /// <summary>Apaga a screenshot clicada no menu de contexto da grade -- pede confirmação primeiro (irreversível, apaga o arquivo do disco).</summary>
    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        DeleteScreenshotWithConfirmation(screenshot);
    }

    /// <summary>Mesma ideia, mas a partir do botão de lixeira no visualizador em tela cheia -- mesma confirmação, mesmo destino final (ver LibraryView.OnScreenshotViewerDeleteClick).</summary>
    private void OnViewerDeleteClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedScreenshot is { } screenshot)
            DeleteScreenshotWithConfirmation(screenshot);
    }

    private void DeleteScreenshotWithConfirmation(MemoryScreenshotViewModel screenshot)
    {
        var owner = Window.GetWindow(this);
        var result = MessageBox.Show(
            owner,
            Loc.Instance["Dialog_DeleteScreenshotMessage"],
            Loc.Instance["Dialog_DeleteScreenshotTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            ViewModel.DeleteScreenshot(screenshot);
    }
}
