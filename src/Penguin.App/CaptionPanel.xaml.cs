using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Penguin.App;

/// <summary>
/// Popup de legenda de uma screenshot, ancorado na própria miniatura (substitui a janela
/// ScreenshotCaptionWindow): Ctrl+Enter salva, Esc cancela, clicar fora cancela. Legenda em
/// branco vira null ("remover legenda", ver IScreenshotRepository.SetCaption).
/// </summary>
public partial class CaptionPanel : UserControl
{
    private readonly Action<string?> _onSave;
    private Popup? _host;

    private CaptionPanel(string? current, Action<string?> onSave)
    {
        InitializeComponent();
        _onSave = onSave;
        CaptionTextBox.Text = current ?? string.Empty;
        Loaded += (_, _) =>
        {
            CaptionTextBox.Focus();
            CaptionTextBox.CaretIndex = CaptionTextBox.Text.Length;
        };
    }

    /// <summary>A miniatura onde o menu de contexto foi aberto (o item de menu clicado sabe a qual ContextMenu pertence).</summary>
    public static FrameworkElement? MenuTarget(object menuItem) =>
        ((menuItem as MenuItem)?.Parent as ContextMenu)?.PlacementTarget as FrameworkElement;

    /// <summary>Abre o popup sobre target. Adiado até o menu de contexto terminar de fechar (senão o foco dele fecha o popup na hora).</summary>
    public static void ShowFor(FrameworkElement target, string? current, Action<string?> onSave)
    {
        target.Dispatcher.BeginInvoke(new Action(() =>
        {
            var panel = new CaptionPanel(current, onSave);
            var popup = new Popup
            {
                Child = panel,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                PlacementTarget = target,
                Placement = PlacementMode.Relative,
                HorizontalOffset = Math.Max(0, target.ActualWidth * 0.12),
                VerticalOffset = Math.Max(0, target.ActualHeight * 0.25),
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
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Save();
            e.Handled = true;
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => Save();

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private void Save()
    {
        var text = CaptionTextBox.Text;
        _onSave(string.IsNullOrWhiteSpace(text) ? null : text.Trim());
        Close();
    }

    private void Close()
    {
        if (_host is not null)
            _host.IsOpen = false;
    }
}
