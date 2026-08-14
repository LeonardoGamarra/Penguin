using System.Windows;
using System.Windows.Controls;
using GameLauncher.App.ViewModels;

namespace GameLauncher.App;

public partial class MemoriesView : UserControl
{
    public MemoriesView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Abre a screenshot no visualizador de imagens padrão do Windows --
    /// mesma ideia do menu de contexto da página de detalhes (ver
    /// LibraryView.OnScreenshotThumbnailClick).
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
}
