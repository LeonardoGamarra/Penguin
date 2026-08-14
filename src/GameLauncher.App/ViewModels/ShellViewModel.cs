using GameLauncher.App.Infrastructure;

namespace GameLauncher.App.ViewModels;

public enum AppTab
{
    Library,
    Calendar,
    Settings,
}

/// <summary>
/// Viewmodel da janela principal (a "casca" do app) — só cuida de qual
/// aba está ativa. Biblioteca, Calendário e Configurações continuam com
/// seus próprios viewmodels, sem saber nada um do outro.
/// </summary>
public class ShellViewModel : ObservableObject
{
    public MainViewModel Library { get; }
    public CalendarViewModel Calendar { get; }

    private AppTab _activeTab = AppTab.Library;
    public AppTab ActiveTab
    {
        get => _activeTab;
        set
        {
            SetField(ref _activeTab, value);
            RaisePropertyChanged(nameof(IsLibraryTabActive));
            RaisePropertyChanged(nameof(IsCalendarTabActive));
            RaisePropertyChanged(nameof(IsSettingsTabActive));
        }
    }

    public bool IsLibraryTabActive => ActiveTab == AppTab.Library;
    public bool IsCalendarTabActive => ActiveTab == AppTab.Calendar;
    public bool IsSettingsTabActive => ActiveTab == AppTab.Settings;

    public ShellViewModel(MainViewModel library, CalendarViewModel calendar)
    {
        Library = library;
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
