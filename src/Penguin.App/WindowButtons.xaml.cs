using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;

namespace Penguin.App;

/// <summary>
/// Minimizar / maximizar-restaurar / fechar desenhados no próprio app (a janela não usa mais a barra
/// nativa). Ficam flutuando no canto superior direito, na linha do topo de cada tela.
/// </summary>
public partial class WindowButtons : UserControl
{
    // Geometrias do ícone do botão do meio: um quadrado (maximizar) ou dois quadrados sobrepostos (restaurar).
    private const string MaximizeGeometry = "M0.5,0.5 L9.5,0.5 L9.5,9.5 L0.5,9.5 Z";
    private const string RestoreGeometry = "M2.5,2.5 L9.5,2.5 L9.5,9.5 L2.5,9.5 Z M0.5,7.5 L0.5,0.5 L7.5,0.5";

    /// <summary>Mostra a barrinha à esquerda dos botões (some nas telas sem botões do app no topo, como as Configurações).</summary>
    public static readonly DependencyProperty ShowSeparatorProperty = DependencyProperty.Register(
        nameof(ShowSeparator), typeof(bool), typeof(WindowButtons),
        new PropertyMetadata(true, (d, e) => ((WindowButtons)d).Separator.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    public bool ShowSeparator
    {
        get => (bool)GetValue(ShowSeparatorProperty);
        set => SetValue(ShowSeparatorProperty, value);
    }

    public WindowButtons()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var window = Window.GetWindow(this);
            if (window is null)
                return;

            window.StateChanged += (_, _) => UpdateMaximizeIcon(window);
            UpdateMaximizeIcon(window);
        };
    }

    private void UpdateMaximizeIcon(Window window)
    {
        var maximized = window.WindowState == WindowState.Maximized;
        MaximizeIcon.Data = System.Windows.Media.Geometry.Parse(maximized ? RestoreGeometry : MaximizeGeometry);
        MaximizeButton.ToolTip = maximized ? "Restaurar" : "Maximizar";
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(Window.GetWindow(this));

    private void OnMaximizeClick(object sender, RoutedEventArgs e)
    {
        var window = Window.GetWindow(this);
        if (window.WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(window);
        else
            SystemCommands.MaximizeWindow(window);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(Window.GetWindow(this));
}
