using System.Windows;
using System.Windows.Controls;
using GameLauncher.App.ViewModels;

namespace GameLauncher.App;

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
}
