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

        CaptionPanel.ShowFor(CaptionPanel.MenuTarget(sender) ?? this, screenshot.Caption, caption => ViewModel.SetCaption(screenshot, caption));
    }


    private void OnThumbnailContextMenuOpening(object sender, ContextMenuEventArgs e) =>
        TagMenuBuilder.UpdateTagsItemVisibility((FrameworkElement)sender, ViewModel.TagCatalog);
    /// <summary>Monta o submenu de tags a cada abertura (as tags e os checks mudam) -- ver TagMenuBuilder; o alvo é a selecionada(s) se a clicada faz parte da seleção.</summary>
    private void OnTagsMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: MemoryScreenshotViewModel screenshot } menu)
            TagMenuBuilder.Populate(menu, ViewModel.TagCatalog, ViewModel.GetTagTargets(screenshot), Window.GetWindow(this));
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

    private void OnViewerDeleteRequested(object? sender, EventArgs e)
    {
        if (ViewModel.SelectedScreenshot is { } screenshot)
            DeleteScreenshotWithConfirmation(screenshot);
    }

    /// <summary>Legenda editada no próprio visualizador: persiste e atualiza a miniatura.</summary>
    private void OnViewerCaptionCommitted(object? sender, string? caption)
    {
        if (ViewModel.SelectedScreenshot is { } screenshot)
            ViewModel.SetCaption(screenshot, caption);
    }

    private void DeleteScreenshotWithConfirmation(MemoryScreenshotViewModel screenshot)
    {
        var owner = Window.GetWindow(this);
        var result = ThemedDialog.Show(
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
    private object? _pressedThumbnail;

    /// <summary>Só o clique que começou na miniatura vale (ver LibraryView.OnScreenshotThumbnailDown).</summary>
    private void OnThumbnailDown(object sender, MouseButtonEventArgs e) => _pressedThumbnail = ((FrameworkElement)sender).DataContext;

    private void OnThumbnailClick(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        if (!ReferenceEquals(_pressedThumbnail, screenshot))
            return;
        _pressedThumbnail = null;

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            ViewModel.SelectRange(screenshot);
        else if (Keyboard.Modifiers == ModifierKeys.Control)
            ViewModel.ToggleSelection(screenshot);
        else
            ViewModel.OpenViewerCommand.Execute(screenshot);
    }

    /// <summary>Esc cancela o modo apagar tag / fecha o visualizador / desfaz a seleção. Delete apaga todas as screenshots marcadas via Ctrl+clique -- não faz nada se nenhuma estiver selecionada, pra não atrapalhar Delete usado em outro lugar (ex.: editando texto na busca).</summary>
    private void OnMemoriesViewKeyDown(object sender, KeyEventArgs e)
    {
        // Esc cancela, na ordem: modo apagar tag, visualizador, seleção.
        if (e.Key == Key.Escape)
        {
            if (ViewModel.IsDeleteMode) ViewModel.IsDeleteMode = false;
            else if (ViewModel.IsViewerOpen) ViewModel.CloseViewerCommand.Execute(null);
            else if (ViewModel.HasSelection) ViewModel.ClearSelection();
            else return;

            e.Handled = true;
            return;
        }

        if (e.Key != Key.Delete || !ViewModel.HasSelection)
            return;

        DeleteSelectionWithConfirmation();
        e.Handled = true;
    }

    private void OnAllTagsClick(object sender, RoutedEventArgs e) => ViewModel.ClearTagFilters();

    /// <summary>"+ Tag": abre o popup de nova tag.</summary>
    private void OnNewTagClick(object sender, RoutedEventArgs e) =>
        TagsPanel.ShowPopup((FrameworkElement)sender, ViewModel.TagCatalog);

    /// <summary>
    /// Chip de tag com screenshots selecionadas: a tag é APLICADA ao grupo (ou
    /// tirada, se todas já a têm) em vez de virar filtro -- o clique é tratado
    /// aqui, antes de o botão alternar o filtro. Sem seleção, segue como filtro.
    /// </summary>
    private void OnTagChipMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not TagFilterItem item)
            return;

        if (ViewModel.IsDeleteMode)
        {
            ViewModel.DeleteTag(item);
            e.Handled = true;
            return;
        }

        if (!ViewModel.HasSelection)
            return;

        var targets = ViewModel.GetSelectedIds();
        ViewModel.TagCatalog.SetTag(item.Tag, targets, assigned: !ViewModel.TagCatalog.AllHave(item.Tag, targets));
        e.Handled = true;
    }

    /// <summary>Botão do meio numa tag apaga a tag direto (sem precisar do modo apagar).</summary>
    private void OnTagChipAnyMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || ((FrameworkElement)sender).DataContext is not TagFilterItem item)
            return;

        ViewModel.DeleteTag(item);
        e.Handled = true;
    }

    private void OnDeleteTagModeClick(object sender, RoutedEventArgs e) => ViewModel.IsDeleteMode = !ViewModel.IsDeleteMode;

    /// <summary>
    /// Clique em qualquer lugar: cancela o modo apagar tag (se o clique não foi numa tag nem no
    /// botão de apagar) e desfaz a seleção (se não foi numa miniatura, botão, campo de texto,
    /// barra de rolagem nem no visualizador). É Preview (túnel) porque o ScrollViewer pode
    /// engolir o clique na subida. Também puxa o foco pra esta tela quando o clique não foi num
    /// controle, pra Esc/Delete funcionarem logo depois.
    /// </summary>
    private void OnBackgroundMouseDown(object sender, MouseButtonEventArgs e)
    {
        var onButton = false;
        var onTagControl = false;
        var onTextBox = false;
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.Primitives.ButtonBase button)
            {
                onButton = true;
                if (button.DataContext is TagFilterItem || button.Name == "DeleteTagButton")
                    onTagControl = true;
            }
            else if (node is System.Windows.Controls.Primitives.TextBoxBase)
            {
                onButton = true;
                onTextBox = true;
            }
            else if (node is System.Windows.Controls.Primitives.ScrollBar)
            {
                onButton = true;
            }
        }

        if (!onButton && !onTextBox)
            Focus();

        if (ViewModel.IsDeleteMode && !onTagControl)
            ViewModel.IsDeleteMode = false;

        if (!ViewModel.HasSelection || ViewModel.IsViewerOpen || onButton)
            return;

        var context = (e.OriginalSource as FrameworkElement)?.DataContext ?? (e.OriginalSource as FrameworkContentElement)?.DataContext;
        if (context is MemoryScreenshotViewModel)
            return;

        ViewModel.ClearSelection();
    }


    private void DeleteSelectionWithConfirmation()
    {
        var selectedCount = ViewModel.SelectedCount;
        var owner = Window.GetWindow(this);
        var result = ThemedDialog.Show(
            owner,
            Loc.Instance.Format("Dialog_DeleteMultipleScreenshotsMessageFormat", selectedCount),
            Loc.Instance["Dialog_DeleteScreenshotTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            ViewModel.DeleteSelectedScreenshots();
    }
}
