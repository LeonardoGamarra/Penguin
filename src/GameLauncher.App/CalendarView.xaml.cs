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
            FileLogger.Log("[CalendarView] OnDayClick disparado.");

            if (DataContext is not CalendarViewModel viewModel)
            {
                FileLogger.Log("[CalendarView] DataContext não é CalendarViewModel.");
                return;
            }

            if (((FrameworkElement)sender).DataContext is not CalendarDayViewModel day)
            {
                FileLogger.Log("[CalendarView] sender.DataContext não é CalendarDayViewModel.");
                return;
            }

            var isCtrlHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            var isShiftHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            FileLogger.Log($"[CalendarView] Selecionando dia {day.Date:yyyy-MM-dd} (ctrl={isCtrlHeld}, shift={isShiftHeld}).");

            viewModel.SelectDay(day.Date, isCtrlHeld, isShiftHeld);

            FileLogger.Log("[CalendarView] SelectDay retornou sem exceção.");
        }
        catch (Exception ex)
        {
            FileLogger.LogException("[CalendarView] OnDayClick", ex);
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
        FileLogger.Log("[CalendarView] SelectionChanged recebido, agendando scroll até StatsPanel.");

        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                StatsPanel.BringIntoView();
                FileLogger.Log("[CalendarView] BringIntoView concluído.");
            }
            catch (Exception ex)
            {
                FileLogger.LogException("[CalendarView] BringIntoView", ex);
            }
        }), DispatcherPriority.Loaded);
    }
}
