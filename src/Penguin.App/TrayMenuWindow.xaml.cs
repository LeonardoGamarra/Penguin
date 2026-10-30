using System.Windows;
using System.Windows.Input;
using Penguin.App.ViewModels;

namespace Penguin.App;

/// <summary>
/// Menu do ícone da bandeja desenhado pelo app (substitui o ContextMenuStrip do Windows Forms): jogo
/// rodando, jogos recentes com "jogar", interruptor das screenshots automáticas, Abrir e Sair. Abre junto
/// ao ícone (ver ShowAt), fecha ao perder o foco ou com Esc.
/// </summary>
public partial class TrayMenuWindow : Window
{
    private readonly TrayMenuViewModel _viewModel;
    private readonly MainViewModel _library;
    private readonly Action _open;
    private readonly Action _exit;

    public TrayMenuWindow(MainViewModel library, Action open, Action exit)
    {
        InitializeComponent();
        _library = library;
        _open = open;
        _exit = exit;
        _viewModel = new TrayMenuViewModel(library);
        DataContext = _viewModel;
    }

    /// <summary>Mostra o menu perto do cursor (a posição do clique no ícone), dentro da área de trabalho do monitor.</summary>
    public void ShowAt(System.Drawing.Point cursor)
    {
        _viewModel.Refresh();

        // Mede e posiciona fora da tela antes de exibir, pra não piscar no lugar errado.
        Left = -10000;
        Top = -10000;
        Show();
        UpdateLayout();

        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        var widthPx = ActualWidth * dpi.DpiScaleX;
        var heightPx = ActualHeight * dpi.DpiScaleY;
        var area = System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea;

        // A sombra (margem de 14) fica fora do cartão: encosta o cartão, não a janela, na borda.
        var x = Math.Clamp(cursor.X - widthPx / 2, area.Left, area.Right - widthPx);
        var y = cursor.Y > area.Top + area.Height / 2
            ? Math.Max(area.Top, area.Bottom - heightPx)
            : Math.Min(area.Bottom - heightPx, area.Top);

        Left = x / dpi.DpiScaleX;
        Top = y / dpi.DpiScaleY;
        Activate();
    }

    private void OnDeactivated(object? sender, EventArgs e) => Hide();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Hide();
    }

    private void OnRecentGameClick(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not TrayRecentGame recent)
            return;

        Hide();
        _library.LaunchGameCommand.Execute(recent.Game);
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _open();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _exit();
    }
}
