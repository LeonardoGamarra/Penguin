using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Penguin.App;

/// <summary>
/// Popup de renomear jogo, ancorado no card do jogo (substitui a janela RenameGameWindow), no mesmo
/// estilo do CaptionPanel: Enter salva, Esc cancela, clicar fora cancela. Nome vazio não salva
/// (o botão fica apagado), em vez de abrir um MessageBox.
/// </summary>
public partial class RenamePanel : UserControl
{
    private readonly Action<string> _onSave;
    private Popup? _host;

    private RenamePanel(string current, Action<string> onSave)
    {
        InitializeComponent();
        _onSave = onSave;
        NameTextBox.Text = current;
        Loaded += (_, _) =>
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        };
    }

    /// <summary>Abre o popup sobre target, adiado até o menu de contexto terminar de fechar (senão o foco dele fecha o popup na hora).</summary>
    public static void ShowFor(FrameworkElement target, string current, Action<string> onSave)
    {
        target.Dispatcher.BeginInvoke(new Action(() =>
        {
            var panel = new RenamePanel(current, onSave);
            var popup = new Popup
            {
                Child = panel,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                PlacementTarget = target,
                Placement = PlacementMode.Relative,
                HorizontalOffset = (target.ActualWidth - panel.Width - 24) / 2,
                VerticalOffset = Math.Max(0, target.ActualHeight * 0.35),
            };
            panel._host = popup;
            popup.IsOpen = true;
        }), System.Windows.Threading.DispatcherPriority.Background);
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
            Save();
            e.Handled = true;
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) =>
        SaveButton.IsEnabled = !string.IsNullOrWhiteSpace(NameTextBox.Text);

    private void OnSaveClick(object sender, RoutedEventArgs e) => Save();

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private void Save()
    {
        var name = NameTextBox.Text.Trim();
        if (name.Length == 0)
            return;

        _onSave(name);
        Close();
    }

    private void Close()
    {
        if (_host is not null)
            _host.IsOpen = false;
    }
}
