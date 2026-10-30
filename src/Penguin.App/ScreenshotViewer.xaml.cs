using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Penguin.App;

/// <summary>
/// Visualizador de screenshots em tela cheia, compartilhado por Memórias, Calendário e página do
/// jogo (o DataContext é o ViewModel da tela, ver o contrato "Viewer*" no XAML). Teclado: Esc
/// fecha, setas navegam, Delete pede pra apagar. A legenda é editada no próprio lugar (clique nela).
/// Apagar e salvar legenda dependem de quem hospeda (confirmação, repositório), então saem como eventos.
/// </summary>
public partial class ScreenshotViewer : UserControl
{
    /// <summary>Quem hospeda pede confirmação e apaga a foto aberta; o botão só aparece se CanDelete.</summary>
    public event EventHandler? DeleteRequested;

    /// <summary>Legenda editada no visualizador (null = removida); quem hospeda persiste (ver ViewModel.SetCaption).</summary>
    public event EventHandler<string?>? CaptionCommitted;

    public static readonly DependencyProperty CanDeleteProperty =
        DependencyProperty.Register(nameof(CanDelete), typeof(bool), typeof(ScreenshotViewer),
            new PropertyMetadata(true, (d, e) => ((ScreenshotViewer)d).DeleteButton.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    public bool CanDelete
    {
        get => (bool)GetValue(CanDeleteProperty);
        set => SetValue(CanDeleteProperty, value);
    }

    private bool _editingCaption;

    public ScreenshotViewer()
    {
        InitializeComponent();
    }

    /// <summary>Ao aparecer, pega o foco (pra Esc e as setas funcionarem sem clicar antes).</summary>
    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Dispatcher.BeginInvoke(new Action(() => Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }
        else if (_editingCaption)
        {
            EndCaptionEdit(commit: false);
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (_editingCaption)
            return;

        switch (e.Key)
        {
            case Key.Escape:
                Execute("ViewerCloseCommand");
                break;
            case Key.Left:
                Execute("ViewerPreviousCommand");
                break;
            case Key.Right:
                Execute("ViewerNextCommand");
                break;
            case Key.Delete when CanDelete:
                DeleteRequested?.Invoke(this, EventArgs.Empty);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Execute(string commandProperty)
    {
        var command = DataContext?.GetType().GetProperty(commandProperty)?.GetValue(DataContext) as ICommand;
        if (command?.CanExecute(null) == true)
            command.Execute(null);
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e) => DeleteRequested?.Invoke(this, EventArgs.Empty);

    private void OnOpenExternallyClick(object sender, RoutedEventArgs e)
    {
        var current = DataContext?.GetType().GetProperty("ViewerCurrent")?.GetValue(DataContext);
        if (current?.GetType().GetProperty("FilePath")?.GetValue(current) is not string path)
            return;

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true });
    }

    // ---- Legenda editada no próprio lugar ----

    private void OnCaptionClick(object sender, MouseButtonEventArgs e)
    {
        var current = DataContext?.GetType().GetProperty("ViewerCurrent")?.GetValue(DataContext);
        if (current is null)
            return;

        CaptionTextBox.Text = current.GetType().GetProperty("Caption")?.GetValue(current) as string ?? string.Empty;
        _editingCaption = true;
        CaptionView.Visibility = Visibility.Collapsed;
        CaptionEditor.Visibility = Visibility.Visible;
        CaptionTextBox.Focus();
        CaptionTextBox.CaretIndex = CaptionTextBox.Text.Length;
        e.Handled = true;
    }

    private void OnCaptionKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            EndCaptionEdit(commit: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            EndCaptionEdit(commit: false);
            e.Handled = true;
        }
    }

    private void OnCaptionLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndCaptionEdit(commit: true);

    private void EndCaptionEdit(bool commit)
    {
        if (!_editingCaption)
            return;

        _editingCaption = false;
        var text = CaptionTextBox.Text;
        CaptionEditor.Visibility = Visibility.Collapsed;
        CaptionView.Visibility = Visibility.Visible;
        Focus();

        if (commit)
            CaptionCommitted?.Invoke(this, string.IsNullOrWhiteSpace(text) ? null : text.Trim());
    }

    // ---- Tags da foto aberta ----

    private Penguin.App.ViewModels.TagCatalog? _catalog;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) => Rewire();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_catalog is not null)
            _catalog.Changed -= OnCatalogChanged;
        _catalog = null;
    }

    /// <summary>Acha o TagCatalog do ViewModel da tela (propriedade TagCatalog) e acompanha as mudanças dele.</summary>
    private void Rewire()
    {
        if (_catalog is not null)
            _catalog.Changed -= OnCatalogChanged;

        _catalog = DataContext?.GetType().GetProperty("TagCatalog")?.GetValue(DataContext) as Penguin.App.ViewModels.TagCatalog;
        if (_catalog is not null)
            _catalog.Changed += OnCatalogChanged;

        UpdateAddTagVisibility();
    }

    private void OnCatalogChanged(object? sender, EventArgs e) => UpdateAddTagVisibility();

    private void UpdateAddTagVisibility() =>
        AddTagButton.Visibility = _catalog is { Tags.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Menu com as tags existentes (check nas que a foto já tem); clicar liga/desliga na hora (ver TagMenuBuilder).</summary>
    private void OnAddTagClick(object sender, MouseButtonEventArgs e)
    {
        var current = DataContext?.GetType().GetProperty("ViewerCurrent")?.GetValue(DataContext);
        if (_catalog is null || current?.GetType().GetProperty("ScreenshotId")?.GetValue(current) is not Guid id)
            return;

        var menu = new ContextMenu
        {
            PlacementTarget = (FrameworkElement)sender,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
        };
        Infrastructure.TagMenuBuilder.Populate(menu.Items, _catalog, new[] { id }, Window.GetWindow(this));
        menu.IsOpen = true;
        e.Handled = true;
    }

    // ---- Faixa de miniaturas ----

    /// <summary>Roda do mouse na faixa rola pros lados (ela é horizontal).</summary>
    private void OnStripWheel(object sender, MouseWheelEventArgs e)
    {
        var viewer = FindScrollViewer(StripList);
        if (viewer is null)
            return;

        for (var i = 0; i < 3; i++)
        {
            if (e.Delta > 0) viewer.LineLeft();
            else viewer.LineRight();
        }

        e.Handled = true;
    }

    private void OnStripSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StripList.SelectedItem is { } selected)
            StripList.ScrollIntoView(selected);
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer sv)
            return sv;

        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var found = FindScrollViewer(System.Windows.Media.VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }

        return null;
    }
}
