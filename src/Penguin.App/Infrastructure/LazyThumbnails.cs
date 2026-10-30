using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Penguin.App.Infrastructure;

/// <summary>Quem precisa de uma miniatura "pega" (Acquire) e "solta" (Release) quando não precisa mais; ela só fica na memória com pelo menos um dono.</summary>
public interface IThumbnailLease
{
    void AcquireThumbnail();
    void ReleaseThumbnail();
}

/// <summary>
/// Carrega as miniaturas só do que está perto da área visível (as galerias usam WrapPanel, que não virtualiza: todos os
/// itens existem, mas só os próximos da tela precisam do bitmap).
/// <list type="bullet">
/// <item><c>Track</c>: o item (DataContext = IThumbnailLease) pega a miniatura enquanto estiver dentro da área visível de
/// TODOS os ScrollViewer em volta, com uma folga de uma tela pra cima e pra baixo, e a solta quando se afastar duas telas
/// (ou quando o item some: aba trocada, janela na bandeja).</item>
/// <item><c>Lease</c>: pega enquanto o elemento existe na tela (itens de lista virtualizada, como a faixa do visualizador).</item>
/// </list>
/// </summary>
public static class LazyThumbnails
{
    public static readonly DependencyProperty TrackProperty =
        DependencyProperty.RegisterAttached("Track", typeof(bool), typeof(LazyThumbnails), new PropertyMetadata(false, OnTrackChanged));

    public static bool GetTrack(DependencyObject d) => (bool)d.GetValue(TrackProperty);
    public static void SetTrack(DependencyObject d, bool value) => d.SetValue(TrackProperty, value);

    public static readonly DependencyProperty LeaseProperty =
        DependencyProperty.RegisterAttached("Lease", typeof(bool), typeof(LazyThumbnails), new PropertyMetadata(false, OnLeaseChanged));

    public static bool GetLease(DependencyObject d) => (bool)d.GetValue(LeaseProperty);
    public static void SetLease(DependencyObject d, bool value) => d.SetValue(LeaseProperty, value);

    // ---- Lease: dono enquanto o elemento está carregado ----

    private static void OnLeaseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
            return;

        element.Loaded += (_, _) => (element.DataContext as IThumbnailLease)?.AcquireThumbnail();
        element.Unloaded += (_, _) => (element.DataContext as IThumbnailLease)?.ReleaseThumbnail();
        if (element.IsLoaded)
            (element.DataContext as IThumbnailLease)?.AcquireThumbnail();
    }

    // ---- Track: dono enquanto perto da área visível ----

    private sealed class Entry
    {
        public required FrameworkElement Element { get; init; }
        public bool Holding { get; set; }
    }

    private static readonly List<Entry> Entries = new();
    private static readonly DispatcherTimer Debounce = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(60) };
    private static bool _wired;

    private static void OnTrackChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element || e.NewValue is not true)
            return;

        WireOnce();
        element.Loaded += OnElementLoaded;
        element.Unloaded += OnElementUnloaded;
        element.IsVisibleChanged += (_, _) => Schedule();
        if (element.IsLoaded)
            OnElementLoaded(element, new RoutedEventArgs());
    }

    private static void WireOnce()
    {
        if (_wired)
            return;

        _wired = true;
        Debounce.Tick += (_, _) =>
        {
            Debounce.Stop();
            Evaluate();
        };
        CollectLater.Tick += (_, _) => CollectReleased();
        EventManager.RegisterClassHandler(typeof(ScrollViewer), ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => Schedule()));
        EventManager.RegisterClassHandler(typeof(ScrollViewer), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((_, _) => Schedule()));
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        if (Entries.All(entry => !ReferenceEquals(entry.Element, element)))
            Entries.Add(new Entry { Element = element });

        Schedule();
    }

    private static void OnElementUnloaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        var index = Entries.FindIndex(entry => ReferenceEquals(entry.Element, element));
        if (index < 0)
            return;

        if (Entries[index].Holding)
            (element.DataContext as IThumbnailLease)?.ReleaseThumbnail();

        Entries.RemoveAt(index);
    }

    private static void Schedule()
    {
        if (!Debounce.IsEnabled)
            Debounce.Start();
    }

    private static readonly DispatcherTimer CollectLater = new(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(3) };

    private static void Evaluate()
    {
        var released = 0;
        foreach (var entry in Entries)
        {
            if (entry.Element.DataContext is not IThumbnailLease lease)
                continue;

            var distance = DistanceInViewports(entry.Element); // 0 = dentro da tela; 1 = a uma tela de distância...
            if (!entry.Holding && distance <= 1)
            {
                entry.Holding = true;
                lease.AcquireThumbnail();
            }
            else if (entry.Holding && distance > 2)
            {
                entry.Holding = false;
                lease.ReleaseThumbnail();
                released++;
            }
        }

        // Os bitmaps soltos só somem da memória quando o coletor passa por eles: sem isso, rolar a galeria inteira deixava
        // centenas de miniaturas já descartadas ocupando RAM. Um coleta única, 3 s depois da última rolagem, resolve.
        if (released > 0)
        {
            CollectLater.Stop();
            CollectLater.Start();
        }
    }

    private static void CollectReleased()
    {
        CollectLater.Stop();
        GC.Collect(2, GCCollectionMode.Forced, blocking: false);
    }

    /// <summary>
    /// Distância do item até a área visível, em "alturas de tela" (a pior entre todos os ScrollViewer em volta).
    /// Elemento invisível (aba escondida, janela na bandeja) conta como infinitamente longe.
    /// </summary>
    private static double DistanceInViewports(FrameworkElement element)
    {
        if (!element.IsVisible || element.ActualHeight <= 0)
            return double.PositiveInfinity;

        var worst = 0.0;
        for (DependencyObject? node = VisualTreeHelper.GetParent(element); node is not null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is not ScrollViewer scroll || scroll.ViewportHeight <= 0 && scroll.ActualHeight <= 0)
                continue;

            Rect bounds;
            try
            {
                bounds = element.TransformToAncestor(scroll).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
            }
            catch (InvalidOperationException)
            {
                return double.PositiveInfinity;
            }

            var viewport = scroll.ActualHeight;
            var above = -bounds.Bottom;          // quanto falta pro item entrar por cima
            var below = bounds.Top - viewport;   // quanto falta pro item entrar por baixo
            var gap = Math.Max(0, Math.Max(above, below));
            worst = Math.Max(worst, gap / viewport);
        }

        return worst;
    }
}
