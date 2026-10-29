using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Penguin.App.Infrastructure;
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

    /// <summary>Monta o submenu de tags a cada abertura (as tags e os checks mudam) -- ver TagMenuBuilder; o alvo é a selecionada(s) se a clicada faz parte da seleção.</summary>
    private void OnTagsMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: MemoryScreenshotViewModel screenshot } menu)
            TagMenuBuilder.Populate(menu, ViewModel.TagCatalog, ViewModel.GetTagTargets(screenshot), Window.GetWindow(this));
    }

    private void OnManageTagsClick(object sender, RoutedEventArgs e) =>
        new TagsWindow(ViewModel.TagCatalog) { Owner = Window.GetWindow(this) }.ShowDialog();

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

    /// <summary>
    /// Ctrl+clique liga/desliga a seleção da miniatura (destaque azul, ver
    /// estilo do ScreenshotThumbnailTemplate) sem abrir o visualizador;
    /// clique normal continua abrindo no visualizador como sempre. Delete
    /// com pelo menos uma selecionada apaga todas de uma vez, mesmo que
    /// espalhadas entre jogos diferentes (ver OnMemoriesViewKeyDown).
    /// </summary>
    private void OnThumbnailClick(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        if (Keyboard.Modifiers == ModifierKeys.Control)
            screenshot.IsSelected = !screenshot.IsSelected;
        else
            ViewModel.OpenViewerCommand.Execute(screenshot);
    }

    /// <summary>Delete apaga todas as screenshots marcadas via Ctrl+clique -- não faz nada se nenhuma estiver selecionada, pra não atrapalhar Delete usado em outro lugar (ex.: editando texto na busca).</summary>
    private void OnMemoriesViewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || !ViewModel.HasSelection)
            return;

        DeleteSelectionWithConfirmation();
        e.Handled = true;
    }

    private void OnDeleteSelectionClick(object sender, RoutedEventArgs e) => DeleteSelectionWithConfirmation();

    private void OnClearSelectionClick(object sender, RoutedEventArgs e) => ViewModel.ClearSelection();

    private void OnAllTagsClick(object sender, RoutedEventArgs e) => ViewModel.ClearTagFilters();

    /// <summary>"+ Adicionar tag" da barra de seleção: abre o mesmo menu de tags do clique direito (ver TagMenuBuilder), com as screenshots marcadas como alvo.</summary>
    private void OnAddTagToSelectionClick(object sender, RoutedEventArgs e)
    {
        var button = (FrameworkElement)sender;
        var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        TagMenuBuilder.Populate(menu.Items, ViewModel.TagCatalog, ViewModel.GetSelectedIds(), Window.GetWindow(this));
        menu.IsOpen = true;
    }

    private void DeleteSelectionWithConfirmation()
    {
        var selectedCount = ViewModel.SelectedCount;
        var owner = Window.GetWindow(this);
        var result = MessageBox.Show(
            owner,
            Loc.Instance.Format("Dialog_DeleteMultipleScreenshotsMessageFormat", selectedCount),
            Loc.Instance["Dialog_DeleteScreenshotTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            ViewModel.DeleteSelectedScreenshots();
    }
}
