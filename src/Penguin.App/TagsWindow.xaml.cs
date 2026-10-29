using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App;

/// <summary>
/// Cria, renomeia, recolore e apaga tags. As alterações vão direto pro
/// TagCatalog (e dali pro banco) na hora -- não há "Salvar", e quem abriu
/// a janela já vê o resultado refletido quando ela fecha (o catálogo
/// avisa as telas que mostram screenshots).
/// </summary>
public partial class TagsWindow : Window
{
    private readonly TagCatalog _catalog;

    public TagsWindow(TagCatalog catalog)
    {
        InitializeComponent();
        _catalog = catalog;
        DataContext = catalog;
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
        if (sender is not TextBox { DataContext: TagViewModel tag } box)
            return;

        var error = _catalog.TryRename(tag, box.Text);
        if (error is not null)
        {
            ShowError(error);
            box.Text = tag.Name;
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
        // (a TagViewModel); o botão em si tem a TagSwatch.
        DependencyObject? current = button;
        while (current is not null and not Popup)
            current = LogicalTreeHelper.GetParent(current);

        if (current is Popup { DataContext: TagViewModel tag } popup)
        {
            _catalog.Recolor(tag, swatch.Hex);
            popup.IsOpen = false;
        }
    }

    private void OnDeleteTagClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: TagViewModel tag })
            return;

        var result = MessageBox.Show(
            this,
            Loc.Instance.Format("Tags_DeleteConfirmFormat", tag.Name, _catalog.CountScreenshotsWith(tag)),
            Loc.Instance["Tags_DeleteTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            _catalog.Delete(tag);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void ShowError(string messageKey) =>
        MessageBox.Show(this, Loc.Instance.Format(messageKey, TagCatalog.MaxNameLength), Loc.Instance["Tags_WindowTitle"], MessageBoxButton.OK, MessageBoxImage.Warning);
}
