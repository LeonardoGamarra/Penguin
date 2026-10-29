using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App;

/// <summary>
/// Popup "NOVA TAG" (botão "+ Tag" das Memórias): só nome, cor e Criar. Ao criar,
/// o popup fecha. Criada a tag, ela aparece nos chips de filtro e no submenu
/// "Tags" do clique direito.
/// </summary>
public partial class TagsPanel : UserControl
{
    private readonly TagCatalog _catalog;

    /// <summary>Popup que hospeda o painel -- mantido aberto enquanto um aviso de erro está na frente (senão perder o foco fecharia o popup).</summary>
    public Popup? Host { get; set; }

    public TagsPanel(TagCatalog catalog)
    {
        InitializeComponent();
        _catalog = catalog;
        Loaded += (_, _) => NewNameTextBox.Focus();
    }

    private void OnCreateClick(object sender, RoutedEventArgs e) => CreateFromInputs();

    private void OnNewNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CreateFromInputs();
            e.Handled = true;
        }
    }

    private void CreateFromInputs()
    {
        var swatch = NewColorListBox.SelectedItem as TagSwatch;
        var error = _catalog.TryCreate(NewNameTextBox.Text, swatch?.Hex ?? TagPalette.DefaultHex, out _);
        if (error is not null)
        {
            ShowError(error);
            NewNameTextBox.Focus();
            return;
        }

        if (Host is not null)
            Host.IsOpen = false;
    }

    private void ShowError(string messageKey)
    {
        var host = Host;
        var previous = host?.StaysOpen ?? false;
        if (host is not null) host.StaysOpen = true;
        try
        {
            MessageBox.Show(Window.GetWindow(this), Loc.Instance.Format(messageKey, TagCatalog.MaxNameLength),
                Loc.Instance["Tags_WindowTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (host is not null) host.StaysOpen = previous;
        }
    }

    /// <summary>Abre o painel num popup ancorado em anchor (alinhado à direita dele).</summary>
    public static void ShowPopup(FrameworkElement anchor, TagCatalog catalog)
    {
        var panel = new TagsPanel(catalog);
        var popup = new Popup
        {
            Child = panel,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            HorizontalOffset = anchor.ActualWidth - panel.Width - 12,
        };

        panel.Host = popup;
        popup.IsOpen = true;
    }
}
