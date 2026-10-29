using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App;

/// <summary>
/// Conteúdo do popup de tags (botão "+ Adicionar tag" das Memórias e "Gerenciar
/// tags..." do menu de clique direito): cada linha liga/desliga a tag nas
/// screenshots-alvo, troca a cor (bolinha), renomeia (campo) e apaga (✕); embaixo,
/// cria uma tag nova. Tudo vai direto pro TagCatalog (e dali pro banco) na hora --
/// não há "Salvar". As linhas são refeitas a cada mudança do catálogo.
/// </summary>
public partial class TagsPanel : UserControl
{
    private readonly TagCatalog _catalog;
    private readonly Func<IReadOnlyList<Guid>> _targets;

    /// <summary>Popup que hospeda o painel -- é mantido aberto enquanto um MessageBox está na frente (senão perder o foco fecharia o popup).</summary>
    public Popup? Host { get; set; }

    public TagsPanel(TagCatalog catalog, Func<IReadOnlyList<Guid>> targets)
    {
        InitializeComponent();
        _catalog = catalog;
        _targets = targets;

        Loaded += (_, _) => _catalog.Changed += OnCatalogChanged;
        Unloaded += (_, _) => _catalog.Changed -= OnCatalogChanged;
        Rebuild();
    }

    private void OnCatalogChanged(object? sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        var targets = _targets();
        RowsList.ItemsSource = _catalog.Tags
            .Select(t => new TagAssignRow(t, targets.Count > 0, _catalog.AllHave(t, targets)))
            .ToList();

        EmptyText.Visibility = _catalog.Tags.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HintText.Visibility = targets.Count == 0 && _catalog.Tags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAssignClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TagAssignRow row })
            _catalog.SetTag(row.Tag, _targets(), assigned: !row.IsAssigned);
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

        NewNameTextBox.Clear();
        NewNameTextBox.Focus();
    }

    /// <summary>Commita o nome ao sair do campo; se for inválido (vazio/duplicado), avisa e volta pro nome de antes.</summary>
    private void OnNameLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: TagAssignRow row } box)
            return;

        var error = _catalog.TryRename(row.Tag, box.Text);
        if (error is not null)
        {
            box.Text = row.Tag.Name;
            ShowError(error);
        }
    }

    private void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox box)
        {
            box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            e.Handled = true;
        }
    }

    private void OnRowSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: TagSwatch swatch } button)
            return;

        // O Popup é pai lógico do conteúdo e herda o DataContext da linha
        // (a TagAssignRow); o botão em si tem a TagSwatch.
        DependencyObject? current = button;
        while (current is not null and not Popup)
            current = LogicalTreeHelper.GetParent(current);

        if (current is Popup { DataContext: TagAssignRow row } popup)
        {
            _catalog.Recolor(row.Tag, swatch.Hex);
            popup.IsOpen = false;
        }
    }

    private void OnDeleteTagClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: TagAssignRow row })
            return;

        var result = WithHostOpen(() => MessageBox.Show(
            Window.GetWindow(this),
            Loc.Instance.Format("Tags_DeleteConfirmFormat", row.Tag.Name, _catalog.CountScreenshotsWith(row.Tag)),
            Loc.Instance["Tags_DeleteTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning));

        if (result == MessageBoxResult.Yes)
            _catalog.Delete(row.Tag);
    }

    private void ShowError(string messageKey) =>
        WithHostOpen(() => MessageBox.Show(Window.GetWindow(this), Loc.Instance.Format(messageKey, TagCatalog.MaxNameLength), Loc.Instance["Tags_WindowTitle"], MessageBoxButton.OK, MessageBoxImage.Warning));

    private T WithHostOpen<T>(Func<T> action)
    {
        var host = Host;
        var previous = host?.StaysOpen ?? false;
        if (host is not null) host.StaysOpen = true;
        try
        {
            return action();
        }
        finally
        {
            if (host is not null) host.StaysOpen = previous;
        }
    }

    /// <summary>Abre o painel num popup ancorado em anchor (alinhado à direita dele, ou no mouse se anchor for null).</summary>
    public static void ShowPopup(FrameworkElement? anchor, TagCatalog catalog, Func<IReadOnlyList<Guid>> targets)
    {
        var panel = new TagsPanel(catalog, targets);
        var popup = new Popup
        {
            Child = panel,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
        };

        if (anchor is null)
        {
            popup.Placement = PlacementMode.MousePoint;
        }
        else
        {
            popup.PlacementTarget = anchor;
            popup.Placement = PlacementMode.Bottom;
            popup.HorizontalOffset = anchor.ActualWidth - panel.Width + 12;
        }

        panel.Host = popup;
        popup.IsOpen = true;
    }
}
