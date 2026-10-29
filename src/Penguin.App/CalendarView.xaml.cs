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

        var dialog = new ScreenshotCaptionWindow(screenshot.Caption) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            viewModel.SetMemoryCaption(screenshot, dialog.Caption);
    }

    /// <summary>Monta o submenu de tags a cada abertura (as tags e os checks mudam) -- ver TagMenuBuilder; mesma ideia do menu das Memórias.</summary>
    private void OnMemoryTagsMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: MemoryScreenshotViewModel screenshot } menu && DataContext is CalendarViewModel viewModel)
            TagMenuBuilder.Populate(menu, viewModel.TagCatalog, viewModel.GetTagTargets(screenshot), Window.GetWindow(this));
    }
}
