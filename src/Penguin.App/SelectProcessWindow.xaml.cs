using System.Windows;
using Penguin.App.Localization;
using Penguin.Infrastructure.ProcessTracking;

namespace Penguin.App;

/// <summary>Item exibido na lista -- só formata RunningProcessInfo pro DataTemplate, sem lógica.</summary>
public class ProcessListItem
{
    public required RunningProcessInfo Process { get; init; }

    public string DisplayName => $"{Process.ProcessName} (PID {Process.Pid})" +
        (string.IsNullOrWhiteSpace(Process.WindowTitle) ? "" : $" — {Process.WindowTitle}");

    public string DisplayPath => Process.ExecutablePath ?? "";
}

/// <summary>
/// Deixa o usuário escolher manualmente qual processo em execução
/// corresponde a um jogo -- pro caso do detector automático não achar (ou
/// achar errado) o executável dentro da pasta do jogo (ver
/// MainViewModel.SetProcessFromRunningInstance). Duas formas de escolher:
/// lista dos processos com janela aberta no momento, ou informar o PID
/// direto (fallback pra quando o processo não tem janela ainda).
/// </summary>
public partial class SelectProcessWindow : Window
{
    private IReadOnlyList<RunningProcessInfo> _allProcesses = Array.Empty<RunningProcessInfo>();

    public string? SelectedExecutablePath { get; private set; }

    public SelectProcessWindow()
    {
        InitializeComponent();
        RefreshList();
        SearchTextBox.Focus();
    }

    private void RefreshList()
    {
        _allProcesses = RunningProcessLister.ListWithWindows();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var filter = SearchTextBox.Text?.Trim() ?? "";

        var filtered = _allProcesses.Where(p =>
            filter.Length == 0 ||
            p.ProcessName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
            (p.WindowTitle?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false));

        var items = filtered.Select(p => new ProcessListItem { Process = p }).ToList();
        ProcessListBox.ItemsSource = items;

        EmptyListTextBlock.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyFilter();

    private void OnRefreshClick(object sender, RoutedEventArgs e) => RefreshList();

    private void OnListBoxDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => TryConfirmSelection();

    private void OnSelectClick(object sender, RoutedEventArgs e) => TryConfirmSelection();

    private void TryConfirmSelection()
    {
        if (ProcessListBox.SelectedItem is not ProcessListItem item)
        {
            MessageBox.Show(this, Loc.Instance["SelectProcess_NoSelectionMessage"], Loc.Instance["SelectProcess_Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SelectedExecutablePath = item.DisplayPath;
        DialogResult = true;
    }

    private void OnUsePidClick(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(PidTextBox.Text?.Trim(), out var pid))
        {
            MessageBox.Show(this, Loc.Instance["SelectProcess_InvalidPidMessage"], Loc.Instance["SelectProcess_Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var process = RunningProcessLister.TryGetByPid(pid);
        if (process is null || process.ExecutablePath is null)
        {
            MessageBox.Show(this, Loc.Instance["SelectProcess_PidNotFoundMessage"], Loc.Instance["SelectProcess_Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SelectedExecutablePath = process.ExecutablePath;
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
