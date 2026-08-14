using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GameLauncher.App.ViewModels;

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
        if (DataContext is not CalendarViewModel viewModel)
            return;
        if (((FrameworkElement)sender).DataContext is not CalendarDayViewModel day)
            return;

        var isCtrlHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var isShiftHeld = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        viewModel.SelectDay(day.Date, isCtrlHeld, isShiftHeld);
    }

    /// <summary>
    /// Rola até o painel de estatísticas quando a seleção muda — precisa
    /// de Dispatcher.BeginInvoke porque a Visibility do painel (que acabou
    /// de virar Visible pelo binding) só é aplicada no layout depois deste
    /// evento, e BringIntoView não funciona em algo ainda Collapsed.
    /// </summary>
    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() => StatsPanel.BringIntoView()), DispatcherPriority.Loaded);
    }
}
