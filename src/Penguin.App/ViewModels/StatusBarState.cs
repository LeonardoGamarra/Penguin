namespace Penguin.App.ViewModels;

/// <summary>Estado exibido pela barrinha de status no rodapé (ver MainViewModel.StatusBarState / MainWindow.xaml).</summary>
public enum StatusBarState
{
    /// <summary>Nenhum jogo sendo lançado ou rodando -- barra escondida.</summary>
    Idle,

    /// <summary>Entre o clique em "jogar" e o processo de fato aparecer pro ProcessWatcher.</summary>
    Launching,

    /// <summary>Pelo menos um jogo rodando.</summary>
    Running,
}
