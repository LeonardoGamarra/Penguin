using System.Windows.Threading;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;

namespace Penguin.App.ViewModels;

/// <summary>O que a pílula de status do rodapé está mostrando.</summary>
public enum StatusPillMode
{
    /// <summary>Resumo da biblioteca ("55 jogos · 1.562 screenshots").</summary>
    Summary,

    /// <summary>Uma mensagem de evento (screenshot salva, aviso, erro...), por alguns segundos.</summary>
    Message,

    /// <summary>Um jogo está abrindo (entre o clique em "jogar" e o processo aparecer).</summary>
    Launching,

    /// <summary>Um jogo está rodando: nome e tempo de jogo ao vivo.</summary>
    Running,
}

/// <summary>Tipo da mensagem: define a cor da borda da pílula (Info não tem destaque).</summary>
public enum StatusKind
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>
/// A pílula de status do rodapé (ver MainWindow.xaml). Decide o que mostrar nesta ordem: mensagem recente &gt; jogo abrindo
/// &gt; jogo rodando &gt; resumo da biblioteca. Mensagens somem sozinhas (avisos e erros ficam mais tempo). O cronômetro
/// do jogo e as animações (indicador girando, ponto pulsando) só andam enquanto a janela está à vista: com o app
/// escondido na bandeja não há relógio nem animação rodando à toa.
/// </summary>
public sealed class StatusPillViewModel : ObservableObject
{
    private static readonly TimeSpan InfoDuration = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AttentionDuration = TimeSpan.FromSeconds(15);

    private readonly Func<(int Games, int Screenshots)> _summary;
    private readonly DispatcherTimer _messageTimer = new();
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer _launchTimer = new() { Interval = TimeSpan.FromSeconds(90) };

    /// <summary>A pílula passou a mostrar algo novo (outro estado, outro texto ou uma mensagem nova): a janela toca a animação de entrada, uma vez.</summary>
    public event EventHandler? EntryAnimationRequested;

    private bool _forceEntry;
    private string? _messageText;
    private StatusKind _messageKind;
    private string? _launchingText;
    private string? _runningName;
    private DateTime _runningSince;
    private bool _windowVisible = true;

    public StatusPillViewModel(Func<(int Games, int Screenshots)> summary)
    {
        _summary = summary;
        _messageTimer.Tick += (_, _) =>
        {
            _messageTimer.Stop();
            _messageText = null;
            Refresh();
        };
        _clockTimer.Tick += (_, _) => Refresh();
        // Se o jogo nunca for detectado (ex.: um launcher que não abriu nada), "abrindo" não fica girando pra sempre.
        _launchTimer.Tick += (_, _) =>
        {
            _launchTimer.Stop();
            _launchingText = null;
            Refresh();
        };
        Refresh();
    }

    private StatusPillMode _mode;
    public StatusPillMode Mode
    {
        get => _mode;
        private set => SetField(ref _mode, value);
    }

    private StatusKind _kind;
    /// <summary>Só vale com <see cref="Mode"/> = Message.</summary>
    public StatusKind Kind
    {
        get => _kind;
        private set => SetField(ref _kind, value);
    }

    private string _primary = string.Empty;
    public string Primary
    {
        get => _primary;
        private set => SetField(ref _primary, value);
    }

    private string _secondary = string.Empty;
    public string Secondary
    {
        get => _secondary;
        private set
        {
            if (_secondary == value)
                return;

            var hadSecondary = HasSecondary;
            SetField(ref _secondary, value);
            if (hadSecondary != HasSecondary)
                RaisePropertyChanged(nameof(HasSecondary));
        }
    }

    public bool HasSecondary => !string.IsNullOrEmpty(_secondary);

    /// <summary>A janela está à vista (não escondida na bandeja nem minimizada): só então animações e cronômetro andam.</summary>
    public bool WindowVisible
    {
        get => _windowVisible;
        private set => SetField(ref _windowVisible, value);
    }

    public void SetWindowVisible(bool visible)
    {
        if (_windowVisible == visible)
            return;

        WindowVisible = visible;
        Refresh();
    }

    public void ShowMessage(string text, StatusKind kind)
    {
        _messageText = text;
        _messageKind = kind;
        _forceEntry = true; // mensagem repetida (duas screenshots seguidas) também entra de novo
        _messageTimer.Stop();
        _messageTimer.Interval = kind is StatusKind.Warning or StatusKind.Error ? AttentionDuration : InfoDuration;
        _messageTimer.Start();
        Refresh();
    }

    public void SetLaunching(string text)
    {
        _launchingText = text;
        _launchTimer.Stop();
        _launchTimer.Start();
        Refresh();
    }

    public void UpdateLaunchingText(string text)
    {
        if (_launchingText is null)
            return;

        _launchingText = text;
        Refresh();
    }

    public void SetRunning(string gameName, DateTime startedAtUtc)
    {
        _launchTimer.Stop();
        _launchingText = null;
        _runningName = gameName;
        _runningSince = startedAtUtc;
        Refresh();
    }

    /// <summary>Nenhum jogo abrindo nem rodando.</summary>
    public void SetIdle()
    {
        _launchTimer.Stop();
        _launchingText = null;
        _runningName = null;
        Refresh();
    }

    /// <summary>Recalcula o que mostrar (também depois de trocar o idioma ou de a biblioteca mudar).</summary>
    public void Refresh()
    {
        var previousMode = Mode;
        var previousPrimary = Primary;

        if (_messageText is not null)
        {
            Mode = StatusPillMode.Message;
            Kind = _messageKind;
            Primary = _messageText;
            Secondary = string.Empty;
        }
        else if (_launchingText is not null)
        {
            Mode = StatusPillMode.Launching;
            Kind = StatusKind.Info;
            Primary = _launchingText;
            Secondary = string.Empty;
        }
        else if (_runningName is not null)
        {
            Mode = StatusPillMode.Running;
            Kind = StatusKind.Info;
            Primary = _runningName;
            Secondary = Loc.Instance.Format("Status_PillPlayingForFormat", FormatElapsed(DateTime.UtcNow - _runningSince));
        }
        else
        {
            var (games, screenshots) = _summary();
            Mode = StatusPillMode.Summary;
            Kind = StatusKind.Info;
            Primary = games == 1 ? Loc.Instance["Status_PillOneGame"] : Loc.Instance.Format("Status_PillGamesFormat", games.ToString("N0", Loc.Instance.Culture));
            Secondary = screenshots == 1 ? Loc.Instance["Status_PillOneScreenshot"] : Loc.Instance.Format("Status_PillScreenshotsFormat", screenshots.ToString("N0", Loc.Instance.Culture));
        }

        if (_forceEntry || Mode != previousMode || Primary != previousPrimary)
        {
            _forceEntry = false;
            EntryAnimationRequested?.Invoke(this, EventArgs.Empty);
        }

        // O cronômetro só corre enquanto o jogo é o que está na pílula E a janela está à vista.
        var needsClock = Mode == StatusPillMode.Running && _windowVisible;
        if (needsClock && !_clockTimer.IsEnabled)
            _clockTimer.Start();
        else if (!needsClock && _clockTimer.IsEnabled)
            _clockTimer.Stop();
    }

    private static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
            elapsed = TimeSpan.Zero;

        // Em minutos (não em segundos): a janela é transparente e redesenhada por software, então atualizar o texto a cada
        // segundo custava ~1% de CPU com o jogo rodando. O relógio confere a cada 15 s, mas o texto só muda a cada minuto.
        return elapsed.TotalHours >= 1
            ? $"{(int)elapsed.TotalHours} h {elapsed.Minutes:00} min"
            : $"{(int)elapsed.TotalMinutes} min";
    }
}
