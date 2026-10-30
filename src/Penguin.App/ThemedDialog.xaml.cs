using System.Windows;
using System.Windows.Input;
using Penguin.App.Localization;

namespace Penguin.App;

/// <summary>
/// Substituto escuro e arredondado do MessageBox do Windows, com a mesma assinatura de Show:
/// a ação negativa (Não/Cancelar) fica à esquerda e a positiva (Sim/OK) à direita. Esc = negativa.
/// </summary>
public partial class ThemedDialog : Window
{
    private MessageBoxResult _leftResult;
    private MessageBoxResult _middleResult;
    private MessageBoxResult _rightResult;

    public MessageBoxResult Result { get; private set; }

    private ThemedDialog(string message, string title, MessageBoxButton buttons)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;

        switch (buttons)
        {
            case MessageBoxButton.YesNo:
                Configure("Dialog_No", MessageBoxResult.No, "Dialog_Yes", MessageBoxResult.Yes);
                break;
            case MessageBoxButton.YesNoCancel:
                Configure("Dialog_Cancel", MessageBoxResult.Cancel, "Dialog_Yes", MessageBoxResult.Yes);
                MiddleButton.Content = Loc.Instance["Dialog_No"];
                _middleResult = MessageBoxResult.No;
                MiddleButton.Visibility = Visibility.Visible;
                LeftButton.Style = (Style)FindResource("PillButton"); // 3 botões: Cancelar neutro, Não vermelho
                break;
            case MessageBoxButton.OKCancel:
                Configure("Dialog_Cancel", MessageBoxResult.Cancel, "Dialog_Ok", MessageBoxResult.OK);
                break;
            default:
                // Só OK: um botão só, à direita.
                LeftButton.Visibility = Visibility.Collapsed;
                RightButton.Content = Loc.Instance["Dialog_Ok"];
                _rightResult = MessageBoxResult.OK;
                Result = MessageBoxResult.OK;
                return;
        }

        Result = _leftResult;
    }

    private void Configure(string leftKey, MessageBoxResult left, string rightKey, MessageBoxResult right)
    {
        // Positivo em verde, negativo em vermelho.
        RightButton.Style = (Style)FindResource("SuccessPillButton");
        LeftButton.Style = (Style)FindResource("DangerPillButton");
        MiddleButton.Style = (Style)FindResource("DangerPillButton");
        LeftButton.Content = Loc.Instance[leftKey];
        _leftResult = left;
        RightButton.Content = Loc.Instance[rightKey];
        _rightResult = right;
    }

    public static MessageBoxResult Show(string message, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None) =>
        Show(null, message, title, buttons, image);

    public static MessageBoxResult Show(Window? owner, string message, string title, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage image = MessageBoxImage.None)
    {
        var dialog = new ThemedDialog(message, title, buttons);

        if (owner is { IsLoaded: true })
            dialog.Owner = owner;
        else
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        dialog.ShowDialog();
        return dialog.Result;
    }

    private void OnLeftClick(object sender, RoutedEventArgs e) => Finish(_leftResult);

    private void OnMiddleClick(object sender, RoutedEventArgs e) => Finish(_middleResult);

    private void OnRightClick(object sender, RoutedEventArgs e) => Finish(_rightResult);

    private void Finish(MessageBoxResult result)
    {
        Result = result;
        Close();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Finish(LeftButton.Visibility == Visibility.Visible ? _leftResult : MessageBoxResult.OK);
            e.Handled = true;
        }
    }

    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not System.Windows.Controls.Primitives.ButtonBase)
            DragMove();
    }
}
