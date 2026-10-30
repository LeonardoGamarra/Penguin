using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Penguin.App.Infrastructure;
using Penguin.App.ViewModels;
using Penguin.Infrastructure.Diagnostics;

namespace Penguin.App;

public partial class CalendarView : UserControl
{
    public CalendarView()
    {
        InitializeComponent();
    }

    /// <summary>Esc fecha o visualizador de lembranças; sem ele aberto, desfaz a seleção de dias/meses.</summary>
    private void OnCalendarKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || DataContext is not CalendarViewModel viewModel)
            return;

        // Esc cancela, na ordem: modo apagar tag, visualizador, lembranças marcadas, dias/meses.
        if (viewModel.IsDeleteMode)
            viewModel.IsDeleteMode = false;
        else if (viewModel.IsMemoryViewerOpen)
            viewModel.CloseMemoryViewerCommand.Execute(null);
        else if (viewModel.HasMemorySelection)
            viewModel.ClearMemorySelection();
        else if (viewModel.HasSelection)
            viewModel.ClearSelection();
        else
            return;

        e.Handled = true;
    }

    /// <summary>
    /// Clique fora cancela o modo apagar tag e, depois, desmarca as lembranças marcadas (um por clique);
    /// a seleção de dias/meses não é desfeita por clique. Também puxa o foco pra esta tela quando o clique não foi num controle, pro Esc funcionar logo depois.
    /// É Preview (túnel) porque o ScrollViewer pode engolir o clique na subida.
    /// </summary>
    private void OnBackgroundMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not CalendarViewModel viewModel)
            return;

        var onControl = false;
        var onTagControl = false;
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.TextBoxBase
                or System.Windows.Controls.Primitives.Selector or System.Windows.Controls.Primitives.ScrollBar
                or ComboBox or ComboBoxItem)
            {
                onControl = true;
            }

            if (node is System.Windows.Controls.Primitives.ButtonBase button && (button.DataContext is TagFilterItem || button.Name == "DeleteTagButton"))
                onTagControl = true;
        }

        if (!onControl)
            Focus();

        // Um clique desfaz só UMA coisa, na mesma ordem do Esc: modo apagar tag, depois
        // lembranças marcadas, depois dias/meses. Quem tem algo pendente consome o clique;
        // a seleção de dias só reage quando mais nada pode recebê-lo.
        if (viewModel.IsDeleteMode)
        {
            if (!onTagControl)
                viewModel.IsDeleteMode = false;
            return;
        }

        if (onControl || viewModel.IsMemoryViewerOpen)
            return;

        var context = (e.OriginalSource as FrameworkElement)?.DataContext ?? (e.OriginalSource as FrameworkContentElement)?.DataContext;

        // A seleção de dias/meses não é mais desfeita por clique fora (só pelo Esc ou pelo botão "Limpar seleção").
        if (viewModel.HasMemorySelection && context is not MemoryScreenshotViewModel)
            viewModel.ClearMemorySelection();
    }

    private object? _pressedMemoryThumbnail;

    /// <summary>Só o clique que começou na miniatura vale (mesma guarda da galeria de Memórias).</summary>
    private void OnMemoryThumbnailDown(object sender, MouseButtonEventArgs e) => _pressedMemoryThumbnail = ((FrameworkElement)sender).DataContext;

    /// <summary>Clique abre no visualizador; Ctrl+clique marca a lembrança; Ctrl+Shift+clique marca o intervalo.</summary>
    private void OnMemoryThumbnailClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not CalendarViewModel viewModel || ((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        if (!ReferenceEquals(_pressedMemoryThumbnail, screenshot))
            return;
        _pressedMemoryThumbnail = null;

        if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            viewModel.SelectMemoryRange(screenshot);
        else if (Keyboard.Modifiers == ModifierKeys.Control)
            viewModel.ToggleMemorySelection(screenshot);
        else
            viewModel.OpenMemoryViewerCommand.Execute(screenshot);
    }

    private void OnAllTagsClick(object sender, RoutedEventArgs e) => (DataContext as CalendarViewModel)?.ClearTagFilters();

    private void OnNewTagClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is CalendarViewModel viewModel)
            TagsPanel.ShowPopup((FrameworkElement)sender, viewModel.TagCatalog);
    }

    private void OnDeleteTagModeClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is CalendarViewModel viewModel)
            viewModel.IsDeleteMode = !viewModel.IsDeleteMode;
    }

    /// <summary>Com lembranças marcadas, clicar numa tag a APLICA (ou tira, se todas já a têm) em vez de filtrar; no modo apagar, apaga a tag.</summary>
    private void OnTagChipMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not CalendarViewModel viewModel || ((FrameworkElement)sender).DataContext is not TagFilterItem item)
            return;

        if (viewModel.IsDeleteMode)
        {
            viewModel.DeleteTag(item);
            e.Handled = true;
            return;
        }

        if (!viewModel.HasMemorySelection)
            return;

        var targets = viewModel.GetSelectedMemoryIds();
        viewModel.TagCatalog.SetTag(item.Tag, targets, assigned: !viewModel.TagCatalog.AllHave(item.Tag, targets));
        e.Handled = true;
    }

    /// <summary>Botão do meio numa tag apaga a tag direto.</summary>
    private void OnTagChipAnyMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || DataContext is not CalendarViewModel viewModel || ((FrameworkElement)sender).DataContext is not TagFilterItem item)
            return;

        viewModel.DeleteTag(item);
        e.Handled = true;
    }

    private void OnDayClick(object sender, MouseButtonEventArgs e)
    {
        try
        {
            if (DataContext is not CalendarViewModel viewModel)
                return;
            if (((FrameworkElement)sender).DataContext is not CalendarDayViewModel day)
                return;

            // Dias futuros ainda não têm nenhum dado — não faz sentido
            // selecionar (nem entrar na estatística) algo que não aconteceu.
            if (day.IsFuture)
                return;

            var isCtrlHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            var isShiftHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            viewModel.SelectDay(day.Date, isCtrlHeld, isShiftHeld);
        }
        catch (Exception ex)
        {
            FileLogger.LogException("[CalendarView] OnDayClick", ex);
        }
    }

    private void OnMonthTileClick(object sender, MouseButtonEventArgs e)
    {
        try
        {
            if (DataContext is not CalendarViewModel viewModel)
                return;
            if (((FrameworkElement)sender).DataContext is not MonthTileViewModel tile)
                return;

            // Meses futuros ainda não têm nenhum dado — mesma regra dos dias futuros.
            if (tile.IsFuture)
                return;

            var isCtrlHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            var isShiftHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            viewModel.SelectMonth(tile.MonthStart, isCtrlHeld, isShiftHeld);
        }
        catch (Exception ex)
        {
            FileLogger.LogException("[CalendarView] OnMonthTileClick", ex);
        }
    }

    /// <summary>Abre a screenshot no visualizador de imagens padrão do Windows -- mesma ideia do menu de contexto da galeria de Memórias (ver MemoriesView.OnOpenExternallyClick).</summary>
    private void OnMemoryOpenExternallyClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = screenshot.FilePath,
            UseShellExecute = true,
        });
    }

    /// <summary>Abre o Explorer já com o arquivo selecionado (não só a pasta) -- mesma ideia do menu de contexto da galeria de Memórias (ver MemoriesView.OnOpenContainingFolderClick).</summary>
    private void OnMemoryOpenContainingFolderClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{screenshot.FilePath}\"",
        });
    }

    /// <summary>Abre o diálogo de legenda pré-preenchido com a legenda atual (se tiver) -- mesma ideia do menu de contexto da galeria de Memórias (ver MemoriesView.OnAddCaptionClick).</summary>
    private void OnMemoryAddCaptionClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not MemoryScreenshotViewModel screenshot)
            return;
        if (DataContext is not CalendarViewModel viewModel)
            return;

        CaptionPanel.ShowFor(CaptionPanel.MenuTarget(sender) ?? this, screenshot.Caption, caption => viewModel.SetMemoryCaption(screenshot, caption));
    }

    /// <summary>Legenda editada no próprio visualizador: persiste e atualiza a miniatura.</summary>
    private void OnViewerCaptionCommitted(object? sender, string? caption)
    {
        if (DataContext is CalendarViewModel { SelectedMemory: { } screenshot } viewModel)
            viewModel.SetMemoryCaption(screenshot, caption);
    }


    private void OnMemoryContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (DataContext is CalendarViewModel viewModel)
            TagMenuBuilder.UpdateTagsItemVisibility((FrameworkElement)sender, viewModel.TagCatalog);
    }
    /// <summary>Monta o submenu de tags a cada abertura (as tags e os checks mudam) -- ver TagMenuBuilder; mesma ideia do menu das Memórias.</summary>
    private void OnMemoryTagsMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: MemoryScreenshotViewModel screenshot } menu && DataContext is CalendarViewModel viewModel)
            TagMenuBuilder.Populate(menu, viewModel.TagCatalog, viewModel.GetTagTargets(screenshot), Window.GetWindow(this));
    }
}
