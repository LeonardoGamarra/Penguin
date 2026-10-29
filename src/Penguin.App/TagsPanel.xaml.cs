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
        NewColorListBox.ItemsSource = TagPalette.Swatches.Append(TagPalette.CustomSwatch)
            .Concat(_catalog.RecentCustomColors.Select(hex => new TagSwatch(hex, TagPalette.ToBrush(hex)))).ToList();
        NewColorListBox.SelectedIndex = 0;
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
        var hex = swatch is null ? TagPalette.DefaultHex : swatch.Hex == TagPalette.CustomHex ? CurrentHex() : swatch.Hex;
        var error = _catalog.TryCreate(NewNameTextBox.Text, hex, out _);
        if (error is not null)
        {
            ShowError(error);
            NewNameTextBox.Focus();
            return;
        }

        _catalog.RememberCustomColor(hex);

        if (Host is not null)
            Host.IsOpen = false;
    }

    // ---- Seletor de cor livre (HSV) ----
    private double _hue;        // 0..360
    private double _sat = 0.8;  // 0..1
    private double _val = 0.9;  // 0..1
    private bool _dragging;

    private void OnColorSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var custom = (NewColorListBox.SelectedItem as TagSwatch)?.Hex == TagPalette.CustomHex;
        CustomPicker.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        if (custom)
            RefreshPicker();
    }

    private void OnPickerSizeChanged(object sender, SizeChangedEventArgs e) => RefreshPicker();

    private void OnPickerMouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragging = false;
        ((UIElement)sender).ReleaseMouseCapture();
    }

    private void OnSvMouse(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
            return;

        if (!_dragging)
        {
            _dragging = true;
            SvBox.CaptureMouse();
        }

        var p = e.GetPosition(SvBox);
        _sat = Math.Clamp(p.X / Math.Max(1, SvBox.ActualWidth), 0, 1);
        _val = 1 - Math.Clamp(p.Y / Math.Max(1, SvBox.ActualHeight), 0, 1);
        RefreshPicker();
    }

    private void OnHueMouse(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
            return;

        if (!_dragging)
        {
            _dragging = true;
            HueBar.CaptureMouse();
        }

        _hue = Math.Clamp(e.GetPosition(HueBar).X / Math.Max(1, HueBar.ActualWidth), 0, 1) * 360;
        RefreshPicker();
    }

    private void OnHexKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnHexCommit(sender, e);
            e.Handled = true;
        }
    }

    /// <summary>Aceita "#RRGGBB" (ou sem #) digitado e leva o seletor pra essa cor; inválido volta pra cor atual.</summary>
    private void OnHexCommit(object sender, RoutedEventArgs e)
    {
        var text = HexBox.Text.Trim().TrimStart('#');
        if (text.Length == 6 && int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var rgb))
        {
            RgbToHsv((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, out _hue, out _sat, out _val);
        }

        RefreshPicker();
    }

    /// <summary>Hex da cor atual do seletor. Cores muito claras escurecem (o texto da etiqueta é branco e sumiria).</summary>
    private string CurrentHex()
    {
        HsvToRgb(_hue, _sat, _val, out var r, out var g, out var b);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private void RefreshPicker()
    {
        if (CustomPicker.Visibility != Visibility.Visible)
            return;

        // Limita a luminosidade: baixa o brilho até o branco do texto ter contraste.
        for (var i = 0; i < 40; i++)
        {
            HsvToRgb(_hue, _sat, _val, out var r0, out var g0, out var b0);
            if ((0.2126 * r0 + 0.7152 * g0 + 0.0722 * b0) / 255 <= 0.68)
                break;
            _val -= 0.02;
        }

        HsvToRgb(_hue, 1, 1, out var hr, out var hg, out var hb);
        SvHueBrush.Color = System.Windows.Media.Color.FromRgb(hr, hg, hb);

        Canvas.SetLeft(SvMarker, _sat * SvBox.ActualWidth - 6);
        Canvas.SetTop(SvMarker, (1 - _val) * SvBox.ActualHeight - 6);
        Canvas.SetLeft(HueMarker, _hue / 360 * HueBar.ActualWidth - 3);

        var hex = CurrentHex();
        PreviewDot.Fill = TagPalette.ToBrush(hex);
        if (!HexBox.IsKeyboardFocused)
            HexBox.Text = hex;
        else if (HexBox.Text != hex)
            HexBox.Text = hex;
    }

    private static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        (double R, double G, double B) = (h % 360) switch
        {
            < 60 => (c, x, 0d),
            < 120 => (x, c, 0d),
            < 180 => (0d, c, x),
            < 240 => (0d, x, c),
            < 300 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        r = (byte)Math.Round((R + m) * 255);
        g = (byte)Math.Round((G + m) * 255);
        b = (byte)Math.Round((B + m) * 255);
    }

    private static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
    {
        double rf = r / 255d, gf = g / 255d, bf = b / 255d;
        var max = Math.Max(rf, Math.Max(gf, bf));
        var min = Math.Min(rf, Math.Min(gf, bf));
        var d = max - min;
        v = max;
        s = max == 0 ? 0 : d / max;
        if (d == 0) h = 0;
        else if (max == rf) h = 60 * (((gf - bf) / d % 6 + 6) % 6);
        else if (max == gf) h = 60 * ((bf - rf) / d + 2);
        else h = 60 * ((rf - gf) / d + 4);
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
