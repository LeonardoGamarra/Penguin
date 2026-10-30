using Penguin.App.Infrastructure;

namespace Penguin.App.ViewModels;

public enum AppTab
{
    Library,
    Memories,
    Calendar,
    Settings,
}

/// <summary>
/// Viewmodel da janela principal (a "casca" do app) — só cuida de qual
/// aba está ativa. Biblioteca, Memórias, Calendário e Configurações
/// continuam com seus próprios viewmodels, sem saber nada um do outro.
/// </summary>
public class ShellViewModel : ObservableObject
{
    public MainViewModel Library { get; }
    public MemoriesViewModel Memories { get; }
    public CalendarViewModel Calendar { get; }

    private bool _isViewerImmersive;

    /// <summary>Modo imersivo do visualizador de prints (tecla F): a barra lateral e o rodapé somem e a print ocupa a janela inteira (ver ScreenshotViewer e MainWindow).</summary>
    public bool IsViewerImmersive
    {
        get => _isViewerImmersive;
        set => SetField(ref _isViewerImmersive, value);
    }

    private bool _isViewerFullscreen;

    /// <summary>Tela cheia de verdade (F11 no visualizador): a janela cobre o monitor inteiro, barra de tarefas incluída (ver MainWindow). Sempre junto com o modo imersivo.</summary>
    public bool IsViewerFullscreen
    {
        get => _isViewerFullscreen;
        set => SetField(ref _isViewerFullscreen, value);
    }

    private AppTab _activeTab = AppTab.Library;
    public AppTab ActiveTab
    {
        get => _activeTab;
        set
        {
            SetField(ref _activeTab, value);
            RaisePropertyChanged(nameof(IsLibraryTabActive));
            RaisePropertyChanged(nameof(IsMemoriesTabActive));
            RaisePropertyChanged(nameof(IsCalendarTabActive));
            RaisePropertyChanged(nameof(IsSettingsTabActive));

            // Recarrega a galeria toda vez que a aba é aberta -- assim
            // screenshots tiradas enquanto o usuário estava em outra aba
            // (jogando, por exemplo) aparecem sem precisar reiniciar o app.
            if (value == AppTab.Memories)
                Memories.Refresh();
        }
    }

    public bool IsLibraryTabActive => ActiveTab == AppTab.Library;
    public bool IsMemoriesTabActive => ActiveTab == AppTab.Memories;
    public bool IsCalendarTabActive => ActiveTab == AppTab.Calendar;
    public bool IsSettingsTabActive => ActiveTab == AppTab.Settings;

    public ShellViewModel(MainViewModel library, MemoriesViewModel memories, CalendarViewModel calendar)
    {
        Library = library;
        Memories = memories;
        Calendar = calendar;

        // Único ponto de acoplamento entre as duas abas: uma campanha
        // concluída/resetada na Biblioteca precisa refletir nos marcadores
        // do Calendário mesmo que ele já tenha sido carregado antes disso
        // acontecer (ele não reconsulta o banco sozinho fora de navegação).
        library.CampaignChanged += (_, _) => calendar.Refresh();

        // Mesma lógica pra tempo de jogo: uma sessão terminando precisa
        // refletir no Calendário na hora (grade do dia, estatísticas do
        // período, resumo do ano), não só depois de reabrir o app.
        library.PlaytimeChanged += (_, _) => calendar.Refresh();
    }
}
