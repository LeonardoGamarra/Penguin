using System.Windows;
using System.Windows.Input;
using Penguin.App.Localization;
using Penguin.Infrastructure.ProcessTracking;

namespace Penguin.App;

/// <summary>Item exibido na lista -- só formata RunningProcessInfo pro DataTemplate, sem lógica de negócio.</summary>
public class ProcessListItem
{
    public required RunningProcessInfo Process { get; init; }

    /// <summary>True quando o nome do processo parece com o nome do jogo (palpite; ver SelectProcessWindow.LooksLikeGame).</summary>
    public bool IsLikely { get; init; }

    public string ProcessName => Process.ProcessName;
    public string Initials => Process.ProcessName.Length >= 2 ? Process.ProcessName[..2].ToUpperInvariant() : Process.ProcessName.ToUpperInvariant();
    public string PidText => $"PID {Process.Pid}";
    public string DisplayPath => Process.ExecutablePath ?? "";
    public Visibility LikelyVisibility => IsLikely ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WindowTitleVisibility => string.IsNullOrWhiteSpace(Process.WindowTitle) ? Visibility.Collapsed : Visibility.Visible;
}

/// <summary>
/// Deixa o usuário escolher manualmente qual processo em execução
/// corresponde a um jogo -- pro caso do detector automático não achar (ou
/// achar errado) o executável dentro da pasta do jogo (ver
/// MainViewModel.SetProcessFromRunningInstance). Duas abas: a lista dos
/// processos com janela aberta no momento (com um selo "provável" no que
/// parece o do jogo, já selecionado) ou informar o PID direto (fallback pra
/// quando o processo não tem janela ainda).
/// </summary>
public partial class SelectProcessWindow : Window
{
    private readonly string? _gameName;
    private IReadOnlyList<RunningProcessInfo> _allProcesses = Array.Empty<RunningProcessInfo>();

    public string? SelectedExecutablePath { get; private set; }

    /// <summary>
    /// Preenchido em vez de SelectedExecutablePath quando o processo foi
    /// encontrado (pelo PID) mas o caminho do executável não pôde ser lido
    /// -- ver OnUsePidClick. Quem abre esta janela checa qual dos dois
    /// veio preenchido.
    /// </summary>
    public string? SelectedProcessNameOnly { get; private set; }

    public SelectProcessWindow(string? gameName = null)
    {
        _gameName = gameName;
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

        var items = _allProcesses
            .Where(p => filter.Length == 0 ||
                        p.ProcessName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                        (p.WindowTitle?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false))
            .Select(p => new ProcessListItem { Process = p, IsLikely = LooksLikeGame(p) })
            .OrderByDescending(i => i.IsLikely)
            .ThenBy(i => i.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        ProcessListBox.ItemsSource = items;
        if (items.Count > 0 && items[0].IsLikely)
            ProcessListBox.SelectedIndex = 0;

        EmptyListTextBlock.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountTextBlock.Text = Loc.Instance.Format("SelectProcess_CountFormat", items.Count, _allProcesses.Count);
    }

    /// <summary>
    /// Palpite pro selo "provável": compara o nome do processo com o nome do jogo ignorando
    /// maiúsculas, espaços e símbolos -- vale se um contém o outro, ou se compartilham uma
    /// palavra com 4+ letras. Pode errar (nem todo jogo tem executável com nome parecido).
    /// </summary>
    private bool LooksLikeGame(RunningProcessInfo process)
    {
        if (string.IsNullOrWhiteSpace(_gameName))
            return false;

        var game = Normalize(_gameName);
        var proc = Normalize(process.ProcessName);
        if (game.Length < 3 || proc.Length < 3)
            return false;

        if (proc.Contains(game) || game.Contains(proc))
            return true;

        var gameWords = _gameName.Split(new[] { ' ', '-', ':', '_', '.', '™', '®' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize).Where(w => w.Length >= 4);
        return gameWords.Any(w => proc.Contains(w));
    }

    private static string Normalize(string text) =>
        new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private void OnTabChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        // Dispara já durante o InitializeComponent, antes dos outros elementos existirem.
        if (PidPanel is null || ListHeader is null)
            return;

        var pidTab = PidTab.IsSelected;
        PidPanel.Visibility = pidTab ? Visibility.Visible : Visibility.Collapsed;
        ListHeader.Visibility = pidTab ? Visibility.Collapsed : Visibility.Visible;
        ProcessListBox.Visibility = pidTab ? Visibility.Collapsed : Visibility.Visible;
        SelectButton.Visibility = pidTab ? Visibility.Collapsed : Visibility.Visible;
        CountTextBlock.Visibility = pidTab ? Visibility.Collapsed : Visibility.Visible;

        if (pidTab)
            PidTextBox.Focus();
        else
            SearchTextBox.Focus();
    }

    private void OnSearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ApplyFilter();

    private void OnRefreshClick(object sender, RoutedEventArgs e) => RefreshList();

    private void OnListBoxDoubleClick(object sender, MouseButtonEventArgs e) => TryConfirmSelection();

    private void OnSelectClick(object sender, RoutedEventArgs e) => TryConfirmSelection();

    private void OnPidKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnUsePidClick(sender, e);
            e.Handled = true;
        }
    }

    private void TryConfirmSelection()
    {
        if (ProcessListBox.SelectedItem is not ProcessListItem item)
        {
            ThemedDialog.Show(this, Loc.Instance["SelectProcess_NoSelectionMessage"], Loc.Instance["SelectProcess_Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SelectedExecutablePath = item.DisplayPath;
        DialogResult = true;
    }

    private void OnUsePidClick(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(PidTextBox.Text?.Trim(), out var pid))
        {
            ThemedDialog.Show(this, Loc.Instance["SelectProcess_InvalidPidMessage"], Loc.Instance["SelectProcess_Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var process = RunningProcessLister.TryGetByPid(pid);
        if (process is null)
        {
            ThemedDialog.Show(this, Loc.Instance["SelectProcess_PidNotFoundMessage"], Loc.Instance["SelectProcess_Title"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (process.ExecutablePath is null)
        {
            // Processo existe (o PID bateu e o nome veio -- informação
            // básica, não exige privilégio nenhum), mas o caminho completo
            // não pôde ser lido -- quase sempre porque o jogo roda elevado
            // (como administrador) e o Penguin não. Sem o caminho pra
            // confirmar, a detecção de sessão cai pra "só pelo nome"
            // (ProcessWatcher já sabe fazer isso), que é menos preciso
            // (pode confundir com outro processo de mesmo nome) -- por
            // isso pede confirmação em vez de usar direto.
            var confirmed = ThemedDialog.Show(
                this,
                Loc.Instance.Format("SelectProcess_AccessDeniedMessageFormat", process.ProcessName),
                Loc.Instance["SelectProcess_Title"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes;

            if (!confirmed)
                return;

            SelectedProcessNameOnly = $"{process.ProcessName}.exe";
            DialogResult = true;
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
