using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using Penguin.App.Localization;

namespace Penguin.App;

/// <summary>
/// Popup de "Adicionar jogo", aberto sobre o card de adicionar depois de escolher o executável
/// (substitui a janela AddManualGameWindow): nome já preenchido, executável com "Trocar".
/// Enter adiciona, Esc ou clicar fora cancela.
/// </summary>
public partial class AddGamePanel : UserControl
{
    private readonly Action<string, string> _onAdd;
    private Popup? _host;
    private string _executablePath = string.Empty;
    private string _suggestedName = string.Empty;

    private AddGamePanel(string executablePath, Action<string, string> onAdd)
    {
        InitializeComponent();
        _onAdd = onAdd;
        SetExecutable(executablePath);
        Loaded += (_, _) =>
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        };
    }

    /// <summary>Seletor de arquivo nativo; null se o usuário cancelar.</summary>
    public static string? PickExecutable(Window? owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.Instance["Dialog_SelectExecutable"],
            Filter = Loc.Instance["Dialog_ExecutableFilter"],
        };

        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    /// <summary>Abre o popup sobre target, adiado pra o foco do seletor de arquivo não fechá-lo na hora.</summary>
    public static void ShowFor(FrameworkElement target, string executablePath, Action<string, string> onAdd)
    {
        target.Dispatcher.BeginInvoke(new Action(() =>
        {
            var panel = new AddGamePanel(executablePath, onAdd);
            var popup = new Popup
            {
                Child = panel,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                PlacementTarget = target,
                Placement = PlacementMode.Relative,
                HorizontalOffset = (target.ActualWidth - panel.Width - 24) / 2,
                VerticalOffset = Math.Max(0, target.ActualHeight * 0.25),
            };
            panel._host = popup;
            popup.IsOpen = true;
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void SetExecutable(string path)
    {
        var previousSuggestion = _suggestedName;
        _executablePath = path;
        _suggestedName = Path.GetFileNameWithoutExtension(path);

        // Só troca o nome se o usuário ainda não mexeu nele.
        if (NameTextBox.Text.Length == 0 || NameTextBox.Text == previousSuggestion)
            NameTextBox.Text = _suggestedName;

        var fileName = Path.GetFileName(path);
        ExeNameText.Text = fileName;
        ExePathText.Text = path;
        ExePathText.ToolTip = path;
        InitialText.Text = fileName.Length > 0 ? fileName[..1].ToUpperInvariant() : "?";
    }

    private void OnChangeClick(object sender, RoutedEventArgs e)
    {
        // O seletor de arquivo rouba o foco; sem isso o popup (StaysOpen=false) fecharia.
        if (_host is not null)
            _host.StaysOpen = true;

        var picked = PickExecutable(Application.Current.MainWindow);

        if (_host is not null)
            _host.StaysOpen = false;

        if (picked is not null)
            SetExecutable(picked);

        NameTextBox.Focus();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            Add();
            e.Handled = true;
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) =>
        AddButton.IsEnabled = !string.IsNullOrWhiteSpace(NameTextBox.Text);

    private void OnAddClick(object sender, RoutedEventArgs e) => Add();

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private void Add()
    {
        var name = NameTextBox.Text.Trim();
        if (name.Length == 0)
            return;

        _onAdd(_executablePath, name);
        Close();
    }

    private void Close()
    {
        if (_host is not null)
            _host.IsOpen = false;
    }
}
