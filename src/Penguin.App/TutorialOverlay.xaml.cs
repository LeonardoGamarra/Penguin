using Brush = System.Windows.Media.Brush;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.App.ViewModels;

namespace Penguin.App;

/// <summary>
/// Boas-vindas + tour de primeiro uso (ver TutorialOverlay.xaml). Quem hospeda (MainWindow) troca de aba quando
/// um passo pede (TabRequested) e é avisado ao terminar (Finished), seja por concluir, pular ou "Agora não".
/// </summary>
public partial class TutorialOverlay : UserControl
{
    /// <param name="TargetId">Id do alvo (ver Tutorial.Target); null = sem destaque, balão no centro.</param>
    /// <param name="FallbackId">Alvo alternativo se o principal não existir na tela (ex.: biblioteca vazia).</param>
    /// <param name="Tab">Aba que precisa estar aberta; null mantém a atual.</param>
    /// <param name="Key">Prefixo das strings do passo (Tutorial_Step{Key}Kicker/Title/Text).</param>
    private sealed record Step(string? TargetId, string? FallbackId, AppTab? Tab, string Key);

    private static readonly Step[] Steps =
    {
        new("library-card", "nav-library", AppTab.Library, "Library"),
        new("library-filters", "nav-library", AppTab.Library, "Filters"),
        new("memories-favorites", "nav-memories", AppTab.Memories, "Memories"),
        new("nav-calendar", null, AppTab.Calendar, "Calendar"),
        new(null, null, null, "Tray"),
        new("settings-data", "nav-settings", AppTab.Settings, "Settings"),
    };

    private readonly RectangleGeometry _hole = new(new Rect(0, 0, 0, 0), 14, 14);
    private int _index;
    private bool _active;

    /// <summary>O passo pede outra aba aberta.</summary>
    public event EventHandler<AppTab>? TabRequested;

    /// <summary>O tutorial terminou (concluído ou dispensado).</summary>
    public event EventHandler? Finished;

    public bool IsActive => _active;

    public TutorialOverlay()
    {
        InitializeComponent();
        Outline.Data = _hole;
        PreviewKeyDown += OnOverlayKeyDown;
    }

    /// <summary>Abre pela tela de boas-vindas.</summary>
    public void Start()
    {
        _active = true;
        TourLayer.Visibility = Visibility.Collapsed;
        WelcomeLayer.Visibility = Visibility.Visible;
        Visibility = Visibility.Visible;
        Focus();
    }

    private void Close()
    {
        _active = false;
        Visibility = Visibility.Collapsed;
        WelcomeLayer.Visibility = Visibility.Collapsed;
        TourLayer.Visibility = Visibility.Collapsed;
        Finished?.Invoke(this, EventArgs.Empty);
    }

    private void OnWelcomeDeclineClick(object sender, RoutedEventArgs e) => Close();

    private void OnWelcomeStartClick(object sender, RoutedEventArgs e)
    {
        WelcomeLayer.Visibility = Visibility.Collapsed;
        TourLayer.Visibility = Visibility.Visible;
        _hole.BeginAnimation(RectangleGeometry.RectProperty, null);
        _hole.Rect = new Rect(ActualWidth / 2, ActualHeight / 2, 0, 0);
        GoTo(0);
    }

    private void OnSkipClick(object sender, RoutedEventArgs e) => Close();
    private void OnBackClick(object sender, RoutedEventArgs e) => GoTo(_index - 1);

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_index >= Steps.Length - 1)
            Close();
        else
            GoTo(_index + 1);
    }

    private void OnOverlayKeyDown(object sender, KeyEventArgs e)
    {
        if (!_active)
            return;

        var touring = TourLayer.Visibility == Visibility.Visible;
        if (e.Key == Key.Escape)
            Close();
        else if (touring && e.Key == Key.Right)
            OnNextClick(this, e);
        else if (touring && e.Key == Key.Left && _index > 0)
            GoTo(_index - 1);
        else
            return;

        e.Handled = true;
    }

    /// <summary>Engole o clique pra o app por baixo não reagir (nem a janela começar a ser arrastada).</summary>
    private void OnBlockClick(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void OnBlockWheel(object sender, MouseWheelEventArgs e) => e.Handled = true;

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)), _hole);
        if (_active && TourLayer.Visibility == Visibility.Visible)
            Dispatcher.BeginInvoke(() => Show(_index, animate: false), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void GoTo(int index)
    {
        _index = Math.Max(0, Math.Min(Steps.Length - 1, index));
        var step = Steps[_index];
        if (step.Tab is { } tab)
            TabRequested?.Invoke(this, tab);

        // Depois da troca de aba o layout precisa assentar antes de dar pra medir o alvo.
        Dispatcher.BeginInvoke(() => Show(_index, animate: true), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private void Show(int index, bool animate)
    {
        var step = Steps[index];
        var target = FindTarget(step.TargetId) ?? FindTarget(step.FallbackId);
        Rect? area = null;
        if (target is not null)
        {
            // Alvo fora da área rolável (ex.: card lá embaixo nas Configurações): rola até ele e só então mede.
            target.BringIntoView();
            target.UpdateLayout();
            var topLeft = target.TranslatePoint(new Point(0, 0), this);
            const double pad = 6;
            area = new Rect(topLeft.X - pad, topLeft.Y - pad, target.ActualWidth + pad * 2, target.ActualHeight + pad * 2);
        }

        var holeRect = area ?? new Rect(ActualWidth / 2, ActualHeight / 2, 0, 0);
        if (animate)
            _hole.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(holeRect, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else
        {
            _hole.BeginAnimation(RectangleGeometry.RectProperty, null);
            _hole.Rect = holeRect;
        }
        Outline.Visibility = area is null ? Visibility.Collapsed : Visibility.Visible;

        TipKicker.Text = $"{Loc.Instance["Tutorial_Step" + step.Key + "Kicker"]}  ·  {index + 1}/{Steps.Length}";
        TipTitle.Text = Loc.Instance["Tutorial_Step" + step.Key + "Title"];
        TipText.Text = Loc.Instance["Tutorial_Step" + step.Key + "Text"];
        NextButton.Content = Loc.Instance[index == Steps.Length - 1 ? "Tutorial_Finish" : "Tutorial_Next"];
        BackButton.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
        BuildDots(index);

        Tip.Measure(new Size(Tip.Width, double.PositiveInfinity));
        var tip = PlaceTip(area, Tip.DesiredSize);
        MoveTip(Canvas.LeftProperty, tip.X, animate);
        MoveTip(Canvas.TopProperty, tip.Y, animate);
    }

    private void BuildDots(int index)
    {
        Dots.Children.Clear();
        for (var i = 0; i < Steps.Length; i++)
        {
            Dots.Children.Add(new Border
            {
                Width = i == index ? 16 : 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 4, 0),
                Background = (Brush)FindResource(i == index ? "Brush.Accent" : "Brush.Surface3"),
            });
        }
    }

    /// <summary>Prefere o balão à direita do alvo; senão embaixo, em cima ou à esquerda; sempre dentro da janela.</summary>
    private Point PlaceTip(Rect? area, Size size)
    {
        const double gap = 16, margin = 12;
        var maxX = Math.Max(margin, ActualWidth - size.Width - margin);
        var maxY = Math.Max(margin, ActualHeight - size.Height - margin);
        if (area is not { } a)
            return new Point(Math.Max(margin, (ActualWidth - size.Width) / 2), Math.Max(margin, (ActualHeight - size.Height) / 2));

        double x, y;
        if (a.Right + gap + size.Width <= ActualWidth - margin) { x = a.Right + gap; y = a.Top; }
        else if (a.Bottom + gap + size.Height <= ActualHeight - margin) { x = a.Left; y = a.Bottom + gap; }
        else if (a.Top - gap - size.Height >= margin) { x = a.Left; y = a.Top - gap - size.Height; }
        else { x = a.Left - gap - size.Width; y = a.Top; }

        return new Point(Math.Max(margin, Math.Min(maxX, x)), Math.Max(margin, Math.Min(maxY, y)));
    }

    private void MoveTip(DependencyProperty property, double to, bool animate)
    {
        var from = (double)Tip.GetValue(property);
        Tip.BeginAnimation(property, null);
        if (!animate || double.IsNaN(from))
        {
            Tip.SetValue(property, to);
            return;
        }

        Tip.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Primeiro elemento visível da janela marcado com este id (ver Tutorial.Target).</summary>
    private FrameworkElement? FindTarget(string? id)
    {
        if (id is null || Window.GetWindow(this) is not { } window)
            return null;

        return Search(window, id);
    }

    private static FrameworkElement? Search(DependencyObject node, string id)
    {
        if (node is FrameworkElement element && Tutorial.GetTarget(element) == id && element.IsVisible && element.ActualWidth > 0 && element.ActualHeight > 0)
            return element;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            if (Search(VisualTreeHelper.GetChild(node, i), id) is { } found)
                return found;
        }

        return null;
    }
}
