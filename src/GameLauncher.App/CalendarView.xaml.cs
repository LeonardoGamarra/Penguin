using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GameLauncher.App.ViewModels;
using GameLauncher.Infrastructure.Diagnostics;

namespace GameLauncher.App;

public partial class CalendarView : UserControl
{
    public CalendarView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CalendarViewModel oldViewModel)
            oldViewModel.SelectionChanged -= OnSelectionChanged;

        if (e.NewValue is CalendarViewModel newViewModel)
            newViewModel.SelectionChanged += OnSelectionChanged;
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

    /// <summary>
    /// Rola até o painel de estatísticas quando a seleção muda — precisa
    /// de Dispatcher.BeginInvoke porque a Visibility do painel (que acabou
    /// de virar Visible pelo binding) só é aplicada no layout depois deste
    /// evento, e BringIntoView não funciona em algo ainda Collapsed.
    /// </summary>
    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                StatsPanel.BringIntoView();
            }
            catch (Exception ex)
            {
                FileLogger.LogException("[CalendarView] BringIntoView", ex);
            }
        }), DispatcherPriority.Loaded);
    }
}
