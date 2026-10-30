using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.App.ViewModels;
using Penguin.Core.Interfaces;
using Penguin.Infrastructure.CoverArt;
using Penguin.Infrastructure.Diagnostics;
using Penguin.Infrastructure.Persistence;
using Penguin.Infrastructure.ProcessTracking;
using Penguin.Infrastructure.Screenshots;
using Penguin.Infrastructure.Settings;
using Penguin.Infrastructure.Steam;
using EaPlatform = Penguin.Infrastructure.Platforms.Ea;
using EpicPlatform = Penguin.Infrastructure.Platforms.Epic;
using GogPlatform = Penguin.Infrastructure.Platforms.Gog;
using ManualPlatform = Penguin.Infrastructure.Platforms.Manual;
using SteamPlatform = Penguin.Infrastructure.Platforms.Steam;

namespace Penguin.App;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _viewModel;
    private GlobalHotkey? _screenshotHotkey;
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private TrayMenuWindow? _trayMenu;

    /// <summary>
    /// True só depois de "Sair" ser escolhido de verdade (menu da bandeja)
    /// -- diferencia isso de um clique no X da janela, que agora só
    /// esconde (ver OnClosing). Sem essa distinção, Application.Shutdown()
    /// (que tenta fechar as janelas ainda abertas) reentraria em
    /// OnClosing e cancelaria o próprio fechamento que ele mesmo pediu.
    /// </summary>
    private bool _isExiting;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = BuildShellViewModel();
        DataContext = _viewModel;

        // Modo imersivo do visualizador de prints: some a barra lateral e o rodapé (a print vira a janela inteira).
        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModels.ShellViewModel.IsViewerFullscreen))
            {
                SetFullscreen(_viewModel.IsViewerFullscreen);
                return;
            }

            if (e.PropertyName != nameof(ViewModels.ShellViewModel.IsViewerImmersive))
                return;

            SidebarColumn.Width = _viewModel.IsViewerImmersive ? new GridLength(0) : new GridLength(200);
            FooterRow.Height = _viewModel.IsViewerImmersive ? new GridLength(0) : new GridLength(40);
        };

        SourceInitialized += OnSourceInitialized;
        StateChanged += (_, _) => UpdateFrameForState();
        WindowContent.SizeChanged += (_, _) => ApplyFrameClip();
        Closing += OnClosing;
        EnsureTaskbarsVisible();
        // Qualquer saída do app (inclusive pela bandeja) devolve a barra de tarefas se estava em tela cheia.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => RestoreTaskbars();

        // Força a criação do handle nativo da janela mesmo sem mostrá-la
        // (ver App.OnStartup) -- SourceInitialized (que registra o atalho
        // global e o tema escuro da barra de título) só dispara depois
        // disso, e o atalho de screenshot precisa continuar funcionando
        // mesmo iniciando direto na bandeja.
        _ = new WindowInteropHelper(this).EnsureHandle();

        InitializeTrayIcon();

        TutorialLayer.TabRequested += (_, tab) =>
        {
            if (tab == ViewModels.AppTab.Library)
                _viewModel.Library.SelectedGameDetail?.BackCommand.Execute(null);
            _viewModel.ActiveTab = tab;
        };
        TutorialLayer.Finished += OnTutorialFinished;
        ScreenshotViewer.AnyViewerVisibleChanged += (_, open) => UseDarkCaptionButtons(open);
        IsVisibleChanged += OnFirstVisibleStartTutorial;
        // Memória na bandeja (ver MemoryTrimmer): limpa quando a janela some, quando uma sessão de jogo termina e de tempos em tempos.
        _viewModel.Library.GameplayChanged += OnGameplayChanged;
        _viewModel.Library.Pill.EntryAnimationRequested += (_, _) => PlayPillEntry();
        // A pílula de status só anima/conta o tempo com a janela à vista (escondida na bandeja ou minimizada, nada roda).
        IsVisibleChanged += (_, _) => UpdatePillVisibility();
        StateChanged += (_, _) => UpdatePillVisibility();
        IsVisibleChanged += (_, _) => { if (IsVisible) _hiddenByGameplay = false; };
        MemoryTrimmer.Start(() => !IsVisible && _trayMenu?.IsVisible != true);
        IsVisibleChanged += (_, _) => MemoryTrimmer.Request(TimeSpan.FromSeconds(5));
        _viewModel.Library.PlaytimeChanged += (_, _) => MemoryTrimmer.Request(TimeSpan.FromSeconds(8));

        _viewModel.Library.NotificationRequested += (_, e) => ShowTrayNotification(e.Title, e.Message);
        _viewModel.Library.ScreenshotShortcutChanged += (_, _) => RegisterScreenshotHotkey();
    }


    private static readonly ResourceDictionary DarkColors = new() { Source = new Uri("pack://application:,,,/Themes/Dark.xaml") };

    /// <summary>O visualizador de prints é sempre escuro: nos temas claros os botões da janela (fundo e ícones claros/escuros do tema) sumiriam em cima dele, então enquanto ele está aberto eles usam as cores do tema escuro.</summary>
    private void UseDarkCaptionButtons(bool dark)
    {
        CaptionButtons.Resources.MergedDictionaries.Clear();
        if (dark)
            CaptionButtons.Resources.MergedDictionaries.Add(DarkColors);
    }

    // ---- Esconder a janela durante o jogo ----

    private const int HideDelaySeconds = 60;
    private readonly System.Windows.Threading.DispatcherTimer _hideWhilePlayingTimer = new() { Interval = TimeSpan.FromSeconds(HideDelaySeconds) };
    private bool _hiddenByGameplay;

    /// <summary>
    /// Com a opção ligada: 1 minuto depois de um jogo começar, se a janela está aberta e o usuário não está nela (ela ficou
    /// pra trás do jogo), esconde na bandeja -- o app continua contando tempo e tirando prints. Quando o último jogo fecha,
    /// a janela volta, mas só se foi o app que a escondeu (se o usuário a abriu ou fechou por conta própria, é respeitado).
    /// </summary>
    private void OnGameplayChanged(object? sender, bool playing)
    {
        _hideWhilePlayingTimer.Stop();
        if (playing)
        {
            if (!_viewModel.Library.HideWindowWhilePlaying || !IsVisible)
                return;

            _hideWhilePlayingTimer.Tick -= HideWhilePlaying;
            _hideWhilePlayingTimer.Tick += HideWhilePlaying;
            _hideWhilePlayingTimer.Start();
            return;
        }

        if (_hiddenByGameplay)
        {
            _hiddenByGameplay = false;
            ShowMainWindow();
        }
    }

    private void HideWhilePlaying(object? sender, EventArgs e)
    {
        _hideWhilePlayingTimer.Stop();
        if (!IsVisible || IsActive || TutorialLayer.IsActive || _isExiting)
            return;

        Hide();
        _hiddenByGameplay = true;
    }

    // ---- Tutorial de primeiro uso ----

    private ViewModels.AppTab _tabBeforeTutorial;

    /// <summary>Abre o tutorial (boas-vindas + tour), voltando pra aba atual quando terminar. Também chamado pelo botão das Configurações.</summary>
    public void StartTutorial()
    {
        if (TutorialLayer.IsActive)
            return;

        _tabBeforeTutorial = _viewModel.ActiveTab;
        TutorialLayer.Start();
    }

    private void OnTutorialFinished(object? sender, EventArgs e)
    {
        _viewModel.ActiveTab = _tabBeforeTutorial;
        _viewModel.Library.MarkTutorialSeen();
    }

    /// <summary>Na primeira vez que a janela aparece de verdade (o app pode abrir direto na bandeja), mostra o tutorial se ainda não foi visto.</summary>
    private void OnFirstVisibleStartTutorial(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible)
            return;

        IsVisibleChanged -= OnFirstVisibleStartTutorial;
        if (_viewModel.Library.TutorialSeen)
            return;

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            StartTutorial();
        };
        timer.Start();
    }

    // ---- Maximizar respeitando a barra de tarefas (janela sem moldura nativa) ----

    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MinMaxInfo { public NativePoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    private static bool _fullscreenFrame;
    private WindowState _stateBeforeFullscreen;
    private readonly List<IntPtr> _hiddenTaskbars = new();

    private NativeRect _boundsBeforeFullscreen;

    /// <summary>
    /// F11 no visualizador: a janela cobre o monitor inteiro, fica Topmost e esconde a barra de tarefas (o Windows não
    /// a esconde sozinho: a janela é transparente, sem moldura nativa). A janela NÃO fica maximizada: maximizada ela é
    /// desenhada só até a área de trabalho (uma faixa do tamanho da barra ficava transparente); então ela volta ao
    /// estado normal e é posicionada direto sobre o retângulo do monitor. Sair devolve posição, tamanho e estado de antes.
    /// </summary>
    private void SetFullscreen(bool on)
    {
        if (on == _fullscreenFrame)
            return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (on)
        {
            _stateBeforeFullscreen = WindowState;
            // Maximizada: o retângulo "de antes" é o de restauro (o da janela agora é a tela toda).
            if (WindowState == WindowState.Maximized)
            {
                var restore = RestoreBounds;
                var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                _boundsBeforeFullscreen = new NativeRect
                {
                    Left = (int)Math.Round(restore.Left * dpi.DpiScaleX),
                    Top = (int)Math.Round(restore.Top * dpi.DpiScaleY),
                    Right = (int)Math.Round(restore.Right * dpi.DpiScaleX),
                    Bottom = (int)Math.Round(restore.Bottom * dpi.DpiScaleY),
                };
            }
            else
            {
                GetWindowRect(hwnd, out _boundsBeforeFullscreen);
            }

            var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            var info = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
                return;

            _fullscreenFrame = true;
            Topmost = true;
            HideTaskbars();
            WindowState = WindowState.Normal;
            UpdateFrameForState();
            SetWindowPos(hwnd, new IntPtr(-1), info.Monitor.Left, info.Monitor.Top,
                info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
        else
        {
            _fullscreenFrame = false;
            Topmost = false;
            RestoreTaskbars();
            var back = _boundsBeforeFullscreen;
            SetWindowPos(hwnd, IntPtr.Zero, back.Left, back.Top, back.Right - back.Left, back.Bottom - back.Top, SWP_NOZORDER | SWP_NOACTIVATE);
            if (_stateBeforeFullscreen == WindowState.Maximized)
                WindowState = WindowState.Maximized;
            UpdateFrameForState();
        }
    }

    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20, SWP_SHOWWINDOW = 0x40;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    private static IEnumerable<IntPtr> FindTaskbars()
    {
        foreach (var className in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            var found = IntPtr.Zero;
            while ((found = FindWindowEx(IntPtr.Zero, found, className, null)) != IntPtr.Zero)
                yield return found;
        }
    }

    /// <summary>Esconde as barras de tarefas que ficam no monitor desta janela (guarda quais, pra devolver depois).</summary>
    private void HideTaskbars()
    {
        var monitor = MonitorFromWindow(new WindowInteropHelper(this).Handle, MONITOR_DEFAULTTONEAREST);
        var monitorInfo = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref monitorInfo))
            return;

        foreach (var taskbar in FindTaskbars())
        {
            if (!IsWindowVisible(taskbar) || !GetWindowRect(taskbar, out var rect))
                continue;

            var onThisMonitor = rect.Left < monitorInfo.Monitor.Right && rect.Right > monitorInfo.Monitor.Left
                && rect.Top < monitorInfo.Monitor.Bottom && rect.Bottom > monitorInfo.Monitor.Top;
            if (!onThisMonitor)
                continue;

            ShowWindow(taskbar, 0); // SW_HIDE
            _hiddenTaskbars.Add(taskbar);
        }
    }

    /// <summary>Devolve as barras de tarefas escondidas pela tela cheia. Chamado ao sair dela, ao fechar a janela e na saída do processo.</summary>
    private void RestoreTaskbars()
    {
        foreach (var taskbar in _hiddenTaskbars)
            ShowWindow(taskbar, 8); // SW_SHOWNA

        _hiddenTaskbars.Clear();
    }

    /// <summary>Se uma execução anterior morreu em tela cheia (a barra ficou escondida), a abertura seguinte a traz de volta.</summary>
    private static void EnsureTaskbarsVisible()
    {
        foreach (var taskbar in FindTaskbars())
        {
            if (!IsWindowVisible(taskbar))
                ShowWindow(taskbar, 8); // SW_SHOWNA
        }
    }

    /// <summary>Sem a moldura nativa, o Windows maximiza por cima da barra de tarefas; aqui o tamanho/posição máximos viram a área de trabalho do monitor.</summary>
    private static IntPtr FrameWindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO)
            return IntPtr.Zero;

        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            return IntPtr.Zero;

        var minMax = System.Runtime.InteropServices.Marshal.PtrToStructure<MinMaxInfo>(lParam);
        var area = info.Work;
        minMax.MaxPosition = new NativePoint { X = area.Left - info.Monitor.Left, Y = area.Top - info.Monitor.Top };
        minMax.MaxSize = new NativePoint { X = area.Right - area.Left, Y = area.Bottom - area.Top };
        System.Runtime.InteropServices.Marshal.StructureToPtr(minMax, lParam, true);
        handled = true;
        return IntPtr.Zero;
    }

    /// <summary>
    /// Entrada da pílula: sobe uns pixels e aparece (uma vez, ~0,3 s). FillBehavior.Stop solta os relógios quando termina,
    /// então depois da entrada não resta nenhuma animação rodando. Não toca com a janela escondida ou minimizada.
    /// </summary>
    private void PlayPillEntry()
    {
        if (!IsVisible || WindowState == WindowState.Minimized)
            return;

        var rise = new System.Windows.Media.Animation.DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
        };
        var fade = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
        {
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
        };
        ((System.Windows.Media.TranslateTransform)StatusPill.RenderTransform).BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, rise);
        StatusPill.BeginAnimation(OpacityProperty, fade);
    }

    private void UpdatePillVisibility() =>
        _viewModel.Library.Pill.SetWindowVisible(IsVisible && WindowState != WindowState.Minimized);

    // ---- Janela sem moldura nativa: arrastar, maximizar, cantos arredondados ----

    private const double TopDragStripHeight = 70;
    private const double FrameCornerRadius = 12;

    /// <summary>Clique numa área livre do topo arrasta a janela (duplo clique alterna maximizar); controles e campos tratam o próprio clique.</summary>
    private void OnFrameMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled || e.ChangedButton != MouseButton.Left || e.GetPosition(WindowFrame).Y > TopDragStripHeight)
            return;

        for (var node = e.OriginalSource as DependencyObject; node is not null; node = node is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.TextBoxBase
                or System.Windows.Controls.Primitives.Selector or System.Windows.Controls.Primitives.ScrollBar
                or System.Windows.Controls.ComboBox or ScreenshotViewer)
            {
                return;
            }
        }

        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        try { DragMove(); } catch (InvalidOperationException) { /* botão já solto */ }
    }

    /// <summary>Maximizada, a janela perde o arredondamento e a borda.</summary>
    private void UpdateFrameForState()
    {
        var maximized = WindowState == WindowState.Maximized || _fullscreenFrame;
        WindowFrame.CornerRadius = new CornerRadius(maximized ? 0 : FrameCornerRadius);
        WindowFrame.BorderThickness = new Thickness(maximized ? 0 : 1);
        WindowFrame.Margin = new Thickness(0);
        ApplyFrameClip();
    }

    /// <summary>Recorta o conteúdo nos cantos arredondados (Border.CornerRadius sozinho não recorta os filhos).</summary>
    private void ApplyFrameClip()
    {
        var radius = Math.Max(0, WindowFrame.CornerRadius.TopLeft - (WindowFrame.BorderThickness.Left));
        WindowContent.Clip = new System.Windows.Media.RectangleGeometry(
            new Rect(0, 0, WindowContent.ActualWidth, WindowContent.ActualHeight), radius, radius);
    }

    private void OnLibraryTabClick(object sender, RoutedEventArgs e) => _viewModel.ActiveTab = AppTab.Library;

    private void OnMemoriesTabClick(object sender, RoutedEventArgs e) => _viewModel.ActiveTab = AppTab.Memories;

    private void OnCalendarTabClick(object sender, RoutedEventArgs e) => _viewModel.ActiveTab = AppTab.Calendar;

    private void OnSettingsTabClick(object sender, RoutedEventArgs e) => _viewModel.ActiveTab = AppTab.Settings;

    /// <summary>
    /// O atalho global só pode ser registrado depois que a janela já tem
    /// um handle nativo do Windows — por isso aqui, não no construtor.
    /// </summary>
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowDarkModeHelper.EnableDarkTitleBar(this);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(FrameWindowProc);
        RegisterScreenshotHotkey();
    }

    /// <summary>
    /// (Re)registra o atalho global de screenshot manual com a combinação
    /// atual (ver MainViewModel.ScreenshotShortcutKey/Modifiers) --
    /// chamado na inicialização e de novo sempre que o usuário troca o
    /// atalho nas Configurações (ver ScreenshotShortcutChanged, ligado no
    /// construtor). Descartar e recriar o GlobalHotkey é o único jeito:
    /// RegisterHotKey não tem uma forma de só trocar a combinação de um
    /// registro já existente.
    /// </summary>
    private void RegisterScreenshotHotkey()
    {
        _screenshotHotkey?.Dispose();
        _screenshotHotkey = null;

        try
        {
            _screenshotHotkey = new GlobalHotkey(this, id: 1, _viewModel.Library.ScreenshotShortcutModifiers, _viewModel.Library.ScreenshotShortcutKey);
            _screenshotHotkey.Pressed += () =>
            {
                // Log logo na entrada -- diagnóstico de um caso relatado
                // onde o atalho parecia não fazer nada com o jogo em foco
                // ativo (só "funcionava" depois de Alt+Tab); isso confirma
                // se o WM_HOTKEY chega até aqui ou se o problema é antes
                // disso (o SO/jogo engolindo o atalho antes de nos avisar).
                FileLogger.Log($"[MainWindow] Atalho {_viewModel.Library.ScreenshotShortcutDisplay} pressionado.");
                _viewModel.Library.CaptureManualScreenshot();
            };
        }
        catch (InvalidOperationException ex)
        {
            // Ex.: combinação já usada por outro programa -- não é fatal,
            // só o atalho manual de screenshot fica indisponível.
            _viewModel.Library.SetStatus(Loc.Instance.Format("Shortcut_RegisterFailed", _viewModel.Library.ScreenshotShortcutDisplay, ex.Message), ViewModels.StatusKind.Warning);
        }
    }

    /// <summary>
    /// Clicar no X da janela não fecha o app mais -- só esconde pra
    /// bandeja, igual Steam/Epic/GOG/EA. Sair de verdade é só pelo menu
    /// da bandeja (ver ExitApplication), que seta _isExiting antes de
    /// pedir o fechamento de verdade -- é o que deixa esse handler passar
    /// direto (sem cancelar) quando é essa a intenção.
    /// </summary>
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        RestoreTaskbars();
        if (_isExiting)
            return;

        e.Cancel = true;
        Hide();
    }

    /// <summary>
    /// Monta o ícone da bandeja (sempre presente, independente de ter
    /// iniciado minimizado ou não). O clique direito abre o menu
    /// próprio do app (TrayMenuWindow) em vez do ContextMenuStrip do Windows;
    /// o clique esquerdo abre a janela.
    /// </summary>
    private void InitializeTrayIcon()
    {
        _trayMenu = new TrayMenuWindow(_viewModel.Library, ShowMainWindow, ExitApplication);
        _trayMenu.IsVisibleChanged += (_, _) => MemoryTrimmer.Request(TimeSpan.FromSeconds(4));

        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Text = "Penguin",
            Visible = true,
        };
        // Clique esquerdo abre o app; o direito abre o menu.
        _trayIcon.MouseUp += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left)
                ShowMainWindow();
            else if (e.Button == System.Windows.Forms.MouseButtons.Right)
                _trayMenu.ShowAt(System.Windows.Forms.Cursor.Position);
        };
    }

    /// <summary>
    /// Gera o ícone da bandeja a partir do PNG de verdade (Assets\penguin_icon.png,
    /// já embutido pro título da janela) em vez do .ico (Assets\app.ico) --
    /// esse .ico só tem UM frame, de 256x256, sem nenhuma versão pequena
    /// embutida. Tanto Icon.ExtractAssociatedIcon(exePath) quanto
    /// new Icon(stream, 16, 16) pedem pro GDI+ escalar esse frame gigante
    /// pra 16x16 na unha, e o resultado sai um quadrado preto em vez do
    /// ícone de verdade. Redesenhando o PNG num Bitmap pequeno com
    /// interpolação de alta qualidade (bicúbica) a gente contorna isso e
    /// ainda fica com um ícone mais nítido que downscale automático de
    /// .ico faria.
    /// </summary>
    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var resourceInfo = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/penguin_icon.png"));
            if (resourceInfo is not null)
            {
                using var stream = resourceInfo.Stream;
                using var source = new System.Drawing.Bitmap(stream);
                using var resized = new System.Drawing.Bitmap(32, 32);

                using (var graphics = System.Drawing.Graphics.FromImage(resized))
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                    graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    graphics.DrawImage(source, 0, 0, 32, 32);
                }

                // Icon.FromHandle não é dono do HICON nativo (teoricamente
                // precisaria de DestroyIcon explícito) -- mas como isso só
                // roda uma vez, pro ícone que vive o app inteiro, o SO
                // recupera esse handle sozinho ao processo terminar; não
                // vale a complicação de um P/Invoke só pra isso.
                return System.Drawing.Icon.FromHandle(resized.GetHicon());
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
            // PNG corrompido/formato inesperado -- cai no ícone genérico
            // abaixo em vez de derrubar o app por causa do ícone da bandeja.
        }

        return System.Drawing.SystemIcons.Application;
    }

    private void ShowMainWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>
    /// Notificação de verdade do Windows via o balão do ícone da bandeja
    /// -- no Windows 10/11 moderno isso é promovido automaticamente pra
    /// uma notificação real na Central de Ações, que aparece por cima até
    /// de apps em tela cheia (pensado pro caso de uma sessão longa de
    /// jogo, onde a janela do app nunca fica visível pra ver a barra de
    /// status). Só uma ressalva: se o Assistente de Foco do Windows
    /// estiver com a regra automática "quando eu estiver jogando" ativa,
    /// ele pode silenciar isso também -- não tem como o app contornar
    /// essa configuração do próprio Windows.
    /// </summary>
    private void ShowTrayNotification(string title, string message) =>
        _trayIcon?.ShowBalloonTip(4000, title, message, System.Windows.Forms.ToolTipIcon.Warning);

    /// <summary>Fecha de verdade e abre o app de novo (usado ao restaurar um backup, que só vale na próxima abertura).</summary>
    public void RestartApplication()
    {
        var executable = Environment.ProcessPath;
        if (executable is not null)
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = executable, UseShellExecute = true });

        ExitApplication();
    }

    /// <summary>
    /// Único caminho de saída de verdade do app -- fecha tudo que roda em
    /// background (tracking de tempo, screenshot automático), tira o
    /// ícone da bandeja e só então derruba o processo. ShutdownMode
    /// "OnExplicitShutdown" (ver App.xaml) garante que nada além disso
    /// aciona o fechamento sozinho.
    /// </summary>
    private void ExitApplication()
    {
        if (_isExiting)
            return;
        _isExiting = true;

        _trayIcon?.Dispose();
        _trayIcon = null;
        _screenshotHotkey?.Dispose();
        _viewModel.Library.Shutdown();

        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>
    /// Backup automático do banco ao abrir o app (uma cópia por dia de uso, só as últimas 5 ficam), em segundo
    /// plano pra não atrasar a abertura. Antes de qualquer outra coisa mexer no banco, pra a cópia sair do
    /// estado em que o usuário o deixou. Falha de backup nunca derruba o app: só vai pro log.
    /// </summary>
    private static void StartAutomaticBackup(string databasePath)
    {
        var settingsFilePath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(databasePath)!, "settings.json");
        if (new JsonAppSettingsStore(settingsFilePath).Load().AutoBackupEnabled == false)
            return;

        _ = Task.Run(() =>
        {
            try
            {
                var created = DatabaseBackupService.CreateIfDue(databasePath, DatabaseBackupService.GetDefaultBackupDirectory());
                if (created is not null)
                    FileLogger.Log($"[MainWindow] Backup do banco criado: {created}");
            }
            catch (Exception ex)
            {
                FileLogger.LogException("[MainWindow] Backup automático do banco", ex);
            }
        });
    }

    /// <summary>
    /// Composition root manual (sem container de DI ainda — desnecessário
    /// para o tamanho atual do projeto). Se a lista de dependências crescer
    /// muito, é aqui que entraria Microsoft.Extensions.DependencyInjection.
    /// </summary>
    private static ShellViewModel BuildShellViewModel()
    {
        var dbPath = DatabaseInitializer.GetDefaultDatabasePath();
        var connectionString = $"Data Source={dbPath}";
        // Restauração de backup pedida na sessão anterior (Configurações > Dados): a troca do banco só pode ser feita agora, antes de abri-lo.
        if (DatabaseBackupService.ApplyPendingRestore(dbPath, DatabaseBackupService.GetDefaultBackupDirectory()))
            FileLogger.Log("[MainWindow] Backup restaurado no lugar do banco.");

        DatabaseInitializer.Initialize(connectionString);
        StartAutomaticBackup(dbPath);

        IGameRepository gameRepository = new GameRepository(connectionString);
        ISessionRepository sessionRepository = new SessionRepository(connectionString);
        ICampaignRepository campaignRepository = new CampaignRepository(connectionString);

        var scanners = new List<IPlatformScanner>
        {
            new SteamPlatform.SteamScanner(),
            new EpicPlatform.EpicScanner(),
            new GogPlatform.GogScanner(),
            new EaPlatform.EaScanner(),
        };
        var launchers = new List<IGameLauncher>
        {
            new SteamPlatform.SteamLauncher(),
            new EpicPlatform.EpicLauncher(),
            new GogPlatform.GogLauncher(),
            new EaPlatform.EaLauncher(),
            new ManualPlatform.ManualLauncher(),
        };
        IHistoryTransferService historyTransferService = new HistoryTransferService(gameRepository, sessionRepository, campaignRepository);
        ISteamPlaytimeImporter steamPlaytimeImporter = new Penguin.Infrastructure.Platforms.Steam.SteamPlaytimeImporter(gameRepository, sessionRepository);
        IProcessWatcher processWatcher = new ProcessWatcher();

        var settingsFilePath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Penguin", "settings.json");
        IAppSettingsStore settingsStore = new JsonAppSettingsStore(settingsFilePath);

        IScreenshotRepository screenshotRepository = new ScreenshotRepository(connectionString);
        // Precisa ser lido aqui (antes do MainViewModel existir) pra criar
        // o GameScreenshotService já apontando pra pasta certa desde a
        // primeira captura -- o MainViewModel também lê as settings de
        // novo mais abaixo, é uma segunda leitura barata do mesmo arquivo.
        var screenshotsRootDirectory = settingsStore.Load().ScreenshotsDirectory
            ?? GameScreenshotService.GetDefaultScreenshotsRootDirectory();
        var screenshotService = new GameScreenshotService(new GdiScreenshotCapturer(), new NvidiaOverlayScreenshotCapturer(), screenshotRepository, gameRepository, screenshotsRootDirectory);
        var autoScreenshotScheduler = new AutoScreenshotScheduler(processWatcher, screenshotService, gameRepository);
        ISteamDescriptionService descriptionService = new SteamStoreDescriptionService();

        var coversCacheDirectory = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Penguin", "Covers");
        ICoverArtService coverArtService = new SteamGridDbCoverArtService(settingsStore, coversCacheDirectory);
        ICoverArtService steamCdnCoverArtService = new SteamCdnCoverArtService(coversCacheDirectory);

        IHeroArtService heroArtService = new HeroArtService(settingsStore, System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Penguin", "Heroes"));

        var tagCatalog = new TagCatalog(new TagRepository(connectionString), settingsStore);

        var libraryViewModel = new MainViewModel(
            scanners, launchers, gameRepository, sessionRepository, processWatcher,
            screenshotRepository, campaignRepository, screenshotService, autoScreenshotScheduler, descriptionService,
            coverArtService, steamCdnCoverArtService, settingsStore, tagCatalog, heroArtService, historyTransferService, steamPlaytimeImporter);

        var memoriesViewModel = new MemoriesViewModel(gameRepository, screenshotRepository, tagCatalog);
        var calendarViewModel = new CalendarViewModel(gameRepository, sessionRepository, campaignRepository, screenshotRepository, tagCatalog);

        return new ShellViewModel(libraryViewModel, memoriesViewModel, calendarViewModel);
    }
}
