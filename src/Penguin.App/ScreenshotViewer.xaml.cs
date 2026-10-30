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

    private static readonly HashSet<ScreenshotViewer> VisibleViewers = new();

    /// <summary>Algum visualizador (de qualquer tela) está aberto ou não -- os botões da janela viram escuros enquanto ele está (ver MainWindow), porque o visualizador é sempre escuro.</summary>
    public static event EventHandler<bool>? AnyViewerVisibleChanged;

    /// <summary>Ao aparecer, pega o foco (pra Esc e as setas funcionarem sem clicar antes); ao sumir, sai do modo imersivo.</summary>
    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        var wasAny = VisibleViewers.Count > 0;
        if (e.NewValue is true)
            VisibleViewers.Add(this);
        else
            VisibleViewers.Remove(this);

        if (wasAny != VisibleViewers.Count > 0)
            AnyViewerVisibleChanged?.Invoke(null, VisibleViewers.Count > 0);

        if (e.NewValue is true)
        {
            Dispatcher.BeginInvoke(new Action(() => Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }
        else
        {
            if (_editingCaption)
                EndCaptionEdit(commit: false);

            SetFullscreen(false);
            SetImmersive(false);
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (_editingCaption)
            return;

        switch (e.Key)
        {
            case Key.Escape:
                // Esc sai da tela cheia (e do imersivo) primeiro; de novo, fecha o visualizador.
                if (_fullscreen) { SetFullscreen(false); SetImmersive(false); }
                else if (_immersive) SetImmersive(false);
                else Execute("ViewerCloseCommand");
                break;
            case Key.F11:
                ToggleFullscreen();
                break;
            case Key.Left:
            case Key.A:
                Execute("ViewerPreviousCommand");
                break;
            case Key.Right:
            case Key.D:
                Execute("ViewerNextCommand");
                break;
            case Key.Home:
                GoToEdge(first: true);
                break;
            case Key.End:
                GoToEdge(first: false);
                break;
            case Key.F:
                SetImmersive(!_immersive);
                break;
            case Key.Delete when CanDelete:
                DeleteRequested?.Invoke(this, EventArgs.Empty);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Home/End: vai pra primeira/última foto da lista do visualizador (a mesma da faixa de miniaturas).</summary>
    private void GoToEdge(bool first)
    {
        if (DataContext?.GetType().GetProperty("ViewerItems")?.GetValue(DataContext) is not System.Collections.IEnumerable items)
            return;

        object? target = null;
        foreach (var item in items)
        {
            target = item;
            if (first)
                break;
        }

        if (target is not null)
            DataContext.GetType().GetProperty("ViewerCurrent")?.SetValue(DataContext, target);
    }

    // ---- Modo imersivo: a print ocupa a janela; os controles só aparecem ao mexer o mouse ----

    private bool _immersive;
    private bool _fullscreen;

    /// <summary>Tela cheia de verdade (F11 e o botão do topo): imersivo + a janela cobrindo o monitor inteiro; de novo, volta.</summary>
    private void ToggleFullscreen()
    {
        if (_fullscreen)
        {
            SetFullscreen(false);
            SetImmersive(false);
        }
        else
        {
            SetImmersive(true);
            SetFullscreen(true);
        }
    }

    private void OnFullscreenClick(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void SetFullscreen(bool on)
    {
        if (_fullscreen == on)
            return;

        _fullscreen = on;
        if (Window.GetWindow(this)?.DataContext is ViewModels.ShellViewModel shell)
            shell.IsViewerFullscreen = on;
    }
    private readonly System.Windows.Threading.DispatcherTimer _hideTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _timerWired;

    private void SetImmersive(bool on)
    {
        if (_immersive == on)
            return;

        _immersive = on;

        // A janela some com a barra lateral e o rodapé (ver MainWindow) pra a print ocupar tudo.
        if (Window.GetWindow(this)?.DataContext is ViewModels.ShellViewModel shell)
            shell.IsViewerImmersive = on;

        MainImage.Margin = on ? new Thickness(0) : new Thickness(96, 76, 96, 196);
        // Sem os botões da janela (somem no imersivo), a barra do topo usa a largura toda: os botões vão pra ponta.
        TopBar.Margin = on ? new Thickness(18, 16, 18, 0) : new Thickness(18, 16, 151, 0);
        TopScrim.Visibility = BottomScrim.Visibility = on ? Visibility.Visible : Visibility.Collapsed;

        if (!_timerWired)
        {
            _hideTimer.Tick += (_, _) =>
            {
                _hideTimer.Stop();
                if (_immersive)
                    FadeChrome(visible: false);
            };
            _timerWired = true;
        }

        if (on)
        {
            ShowChromeTemporarily();
        }
        else
        {
            _hideTimer.Stop();
            Cursor = null;
            FadeChrome(visible: true);
        }

        Dispatcher.BeginInvoke(new Action(() => Focus()), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Mexer o mouse no imersivo mostra os controles (contador, ações, setas, legenda, tags, jogo/data/resolução e miniaturas) por 2 s.</summary>
    private void OnRootMouseMove(object sender, MouseEventArgs e)
    {
        if (_immersive)
            ShowChromeTemporarily();
    }

    private void ShowChromeTemporarily()
    {
        Cursor = null;
        FadeChrome(visible: true);
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void FadeChrome(bool visible)
    {
        Chrome.IsHitTestVisible = visible;
        Cursor = visible || !_immersive ? null : Cursors.None;
        Chrome.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(visible ? 1 : 0, TimeSpan.FromMilliseconds(visible ? 120 : 350)));
    }

    /// <summary>Duplo clique na print liga/desliga o modo imersivo.</summary>
    private void OnImageMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            SetImmersive(!_immersive);
            e.Handled = true;
        }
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
    private void OnAddTagClick(object sender, RoutedEventArgs e)
    {
        var current = DataContext?.GetType().GetProperty("ViewerCurrent")?.GetValue(DataContext);
        if (_catalog is null || current?.GetType().GetProperty("ScreenshotId")?.GetValue(current) is not Guid id)
            return;

        var menu = new ContextMenu
        {
            PlacementTarget = (FrameworkElement)sender,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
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
