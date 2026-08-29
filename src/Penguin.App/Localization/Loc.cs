using System.ComponentModel;
using System.Globalization;

namespace Penguin.App.Localization;

/// <summary>
/// Dicionário de textos da UI, com troca de idioma em tempo real (sem
/// precisar reiniciar o app): todo texto localizado no XAML usa
/// {Binding Path=[Chave], Source={x:Static loc:Loc.Instance}} — um
/// indexer com INotifyPropertyChanged, que ao trocar de idioma dispara
/// PropertyChanged("Item[]") e o WPF reavalia sozinho todo binding que
/// depende do indexer. Preferido a .resx porque .resx amarra o idioma à
/// culture da thread/satellite assembly, o que exige reiniciar a UI (ou
/// truques a mais) pra refletir a troca imediatamente.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Disparado depois de uma troca de idioma — usado por viewmodels que precisam recalcular listas/labels que não são simples bindings de texto (ex.: opções de ComboBox, formatação de data).</summary>
    public event EventHandler? LanguageChanged;

    private AppLanguage _language = AppLanguage.PtBr;
    public AppLanguage Language
    {
        get => _language;
        set
        {
            if (_language == value)
                return;
            _language = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Texto localizado pela chave — usado tanto no binding do XAML quanto direto no código-behind/viewmodels.</summary>
    public string this[string key] => (_language == AppLanguage.PtBr ? PtBr : En).TryGetValue(key, out var value)
        ? value
        : key; // Chave sem tradução vira o próprio nome da chave -- fica óbvio no app em vez de quebrar silenciosamente.

    /// <summary>Atalho pra texto localizado com placeholders (string.Format).</summary>
    public string Format(string key, params object?[] args) => string.Format(this[key], args);

    /// <summary>Código de idioma da Steam Store API (parâmetro "l=") correspondente ao idioma atual da UI.</summary>
    public string SteamLanguageCode => _language == AppLanguage.PtBr ? "brazilian" : "english";

    /// <summary>Culture usada pra formatar datas (nomes de mês/dia) — acompanha o idioma escolhido, não o Windows.</summary>
    public CultureInfo Culture => _language == AppLanguage.PtBr ? new CultureInfo("pt-BR") : new CultureInfo("en-US");

    public static AppLanguage FromSettingsCode(string? code) => code == "en-US" ? AppLanguage.En : AppLanguage.PtBr;

    public static string ToSettingsCode(AppLanguage language) => language == AppLanguage.En ? "en-US" : "pt-BR";

    private static readonly Dictionary<string, string> PtBr = new()
    {
        // Navegação (MainWindow)
        ["Nav_Library"] = "BIBLIOTECA",
        ["Nav_Memories"] = "MEMÓRIAS",
        ["Nav_Calendar"] = "CALENDÁRIO",
        ["Nav_Settings"] = "CONFIGURAÇÕES",
        ["Shortcut_RegisterFailed"] = "Atalho de screenshot (F9) não pôde ser registrado: {0}",
        ["Error_Title"] = "Erro",
        ["Error_UnhandledMessage"] = "Ocorreu um erro inesperado:\n\n{0}\n\nDetalhes em %LOCALAPPDATA%\\Penguin\\penguin.log",

        // Configurações
        ["Settings_Title"] = "Configurações",
        ["Settings_Library"] = "Biblioteca",
        ["Settings_RefreshLibrary"] = "Atualizar biblioteca",
        ["Settings_RefreshLibraryDesc"] = "Procura de novo por jogos instalados na Steam, Epic, GOG e EA.",
        ["Settings_Screenshots"] = "Screenshots",
        ["Settings_AutoScreenshot"] = "Screenshot automático enquanto jogando",
        ["Settings_Every"] = "a cada",
        ["Settings_MinWhilePlaying"] = ", enquanto algum jogo estiver rodando",
        ["Settings_ManualShortcut"] = "Atalho manual: F9 (funciona mesmo com o jogo em foco).",
        ["Settings_CaptureMode"] = "Modo de captura",
        ["Settings_CaptureModeDesc"] = "Padrão funciona bem na maioria dos jogos. NVIDIA Overlay evita o problema de fullscreen exclusivo (frame travado), mas exige GPU NVIDIA com o Overlay habilitado e o atalho de screenshot no padrão (Alt+F1).",
        ["CaptureMode_Standard"] = "Padrão",
        ["CaptureMode_Nvidia"] = "NVIDIA Overlay",
        ["Settings_ScreenshotsFolder"] = "Pasta das screenshots",
        ["Settings_ScreenshotsFolderDesc"] = "Onde as screenshots são salvas (uma subpasta por jogo dentro dela). Útil pra tirar isso do SSD se a biblioteca de screenshots crescer muito.",
        ["Settings_ChangeScreenshotsFolder"] = "Alterar pasta...",
        ["Dialog_SelectScreenshotsFolder"] = "Selecione a nova pasta para as screenshots",
        ["Dialog_MigrateScreenshotsTitle"] = "Mover screenshots já salvas?",
        ["Dialog_MigrateScreenshotsMessageFormat"] = "Mover as screenshots já salvas de\n{0}\npara\n{1}\nagora?\n\nEscolha \"Não\" pra manter as antigas onde estão (continuam abrindo normalmente) e usar a nova pasta só pras próximas capturas.",
        ["Status_ScreenshotsDirectoryChanged"] = "Pasta de screenshots atualizada. As próximas capturas vão para lá.",
        ["Status_MovingScreenshots"] = "Movendo screenshots para a nova pasta...",
        ["Status_ScreenshotsMovedFormat"] = "{0} screenshot(s) movida(s) para a nova pasta.",
        ["Status_ScreenshotsMovedWithFailuresFormat"] = "{0} screenshot(s) movida(s), {1} falharam (ver penguin.log).",
        ["Settings_CoversTitle"] = "Capas de jogos (SteamGridDB)",
        ["Settings_CoversIntro1"] = "Jogos da Steam já têm capa automática. Pra Epic/GOG/EA/manuais, cole aqui uma API key gratuita da ",
        ["Settings_CoversIntro2"] = " (crie uma conta, faça login com Steam, e gere a key em Preferences > API).",
        ["Settings_SaveKey"] = "Salvar key",
        ["Settings_FetchMissingCovers"] = "Buscar capas faltando",
        ["Settings_FetchMissingCoversDesc"] = "Procura capa só dos jogos que não são da Steam e ainda não têm uma. Pode demorar um pouco dependendo de quantos jogos faltam.",
        ["Settings_Language"] = "Idioma",
        ["Settings_LanguageDesc"] = "Muda o idioma da interface. Descrições da Steam já buscadas nesse idioma são rebuscadas automaticamente na próxima vez que a página do jogo abrir.",
        ["Settings_Startup"] = "Inicialização",
        ["Settings_StartWithWindows"] = "Iniciar com o Windows",
        ["Settings_StartWithWindowsDesc"] = "Abre direto minimizado na bandeja do sistema (perto do relógio), sem mostrar a janela sozinho no login. Clique direito no ícone pra abrir a janela ou sair de verdade.",
        ["Settings_ResetPlaytimes"] = "Resetar todos os tempos jogados",
        ["Settings_ResetPlaytimesDesc"] = "Apaga todo o histórico de tempo jogado de todos os jogos (o Calendário volta a ficar vazio). Não afeta capas, descrições, campanhas ou screenshots. Não dá pra desfazer.",
        ["Dialog_ResetPlaytimesTitle"] = "Resetar tempos jogados",
        ["Dialog_ResetPlaytimesMessage"] = "Tem certeza que quer apagar TODO o histórico de tempo jogado de TODOS os jogos? O Calendário volta a ficar vazio. Essa ação não pode ser desfeita.",
        ["Status_PlaytimesReset"] = "Todos os tempos jogados foram resetados.",
        ["Settings_Tips"] = "Dicas",
        ["Settings_Tip1"] = "• Clique esquerdo num jogo abre a página de detalhes dele.",
        ["Settings_Tip2"] = "• Clique do meio (botão do scroll) num jogo já inicia ele direto, sem abrir a página de detalhes.",
        ["Settings_Tip3"] = "• Clique direito num jogo abre um menu rápido (jogar, screenshots, remover).",
        ["Settings_Tip4"] = "• O card \"Adicionar Jogo\" no final da biblioteca cadastra um jogo que não está em nenhuma das plataformas suportadas.",

        // Biblioteca
        ["Library_SearchLabel"] = "Buscar:",
        ["Library_GamesPerRow"] = "Jogos por linha",
        ["Library_ShowHidden"] = "Mostrar ocultos",
        ["Library_Running"] = "Rodando",
        ["Library_Hidden"] = "Oculto",
        ["Library_AddGameCard"] = "Adicionar Jogo",
        ["Menu_Play"] = "Jogar",
        ["Menu_ShowDetails"] = "Ver detalhes",
        ["Menu_OpenScreenshotsFolder"] = "Abrir pasta de screenshots",
        ["Menu_Rename"] = "Renomear...",
        ["Menu_EditExecutablePath"] = "Alterar executável...",
        ["Menu_EditNvidiaScreenshotFolder"] = "Selecionar pasta de screenshots da NVIDIA...",
        ["Dialog_SelectNvidiaFolder"] = "Selecione a subpasta desse jogo dentro de Vídeos\\NVIDIA",
        ["Menu_RemoveFromLibrary"] = "Remover da biblioteca...",
        ["Game_ShowInLibrary"] = "Mostrar na biblioteca",
        ["Game_HideFromLibrary"] = "Ocultar da biblioteca",

        // Página de detalhes
        ["Detail_Back"] = "← Voltar",
        ["Detail_PlatformFormat"] = "Plataforma: {0}",
        ["Detail_PlaytimeFormat"] = "Tempo de jogo: {0}",
        ["Detail_Play"] = "Jogar",
        ["Detail_Remove"] = "Remover",
        ["Detail_Description"] = "Descrição",
        ["Detail_RefreshDescription"] = "Atualizar",
        ["Detail_RefreshingDescription"] = "Buscando...",
        ["Detail_NoDescription"] = "Nenhuma descrição encontrada.",
        ["Detail_Screenshots"] = "Screenshots",

        // Memórias (galeria de screenshots)
        ["Memories_Refresh"] = "Atualizar",
        ["Memories_SearchLabel"] = "Buscar jogo:",
        ["Memories_SearchPlaceholder"] = "Nome do jogo...",
        ["Memories_NoScreenshotsYet"] = "Nenhuma screenshot capturada ainda. Jogue algo com o Penguin aberto (manual: F9, ou automático nas Configurações) que elas aparecem aqui.",
        ["Memories_NoSearchResults"] = "Nenhum jogo encontrado com esse nome.",
        ["Screenshot_OpenExternally"] = "Abrir por fora",
        ["Screenshot_OpenContainingFolder"] = "Abrir local de armazenamento",

        ["Detail_CampaignStart"] = "Começo de Campanha",
        ["Detail_CampaignComplete"] = "Concluir Campanha",
        ["Detail_CampaignCompletedReset"] = "Campanha Concluída! - Resetar?",
        ["Detail_CampaignStartedAtFormat"] = "Início da campanha: {0}",
        ["Detail_CampaignEndedAtFormat"] = "Fim da campanha: {0}",
        ["Detail_CampaignPlaytimeFormat"] = "Tempo até zerar: {0}",

        ["Detail_AutoScreenshotEnabledStatus"] = "Screenshots automáticas: ativadas",
        ["Detail_AutoScreenshotDisabledManual"] = "Screenshots automáticas: desativadas por você",
        ["Detail_AutoScreenshotDisabledNoWindow"] = "Screenshots automáticas: desativadas automaticamente (não foi possível encontrar a janela do jogo em tentativas seguidas)",
        ["Detail_AutoScreenshotEnable"] = "Reativar screenshots automáticas",
        ["Detail_AutoScreenshotDisable"] = "Desativar screenshots automáticas",
        ["Detail_AutoScreenshotStaleWarning"] = "As últimas capturas automáticas saíram idênticas — pode ser o modo tela cheia exclusiva travando a captura no mesmo frame (veja o README). A captura manual (F9) continua funcionando normalmente.",
        ["Detail_AutoScreenshotStaleWarningDismiss"] = "Entendi, dispensar aviso",

        // Diálogos (arquivo/confirmação)
        ["Dialog_SelectExecutable"] = "Selecione o executável do jogo",
        ["Dialog_ExecutableFilter"] = "Executáveis (*.exe)|*.exe",
        ["Dialog_RemoveGameTitle"] = "Remover jogo",
        ["Dialog_RemoveGameMessageFormat"] = "Remover '{0}' da biblioteca? Isso não desinstala o jogo, só tira ele do nosso controle (incluindo o histórico de tempo jogado e screenshots).",
        ["Dialog_CompleteCampaignTitle"] = "Concluir campanha",
        ["Dialog_CompleteCampaignMessageFormat"] = "Confirma que zerou a campanha de '{0}'? Isso registra a data de conclusão e o tempo jogado até aqui — não dá pra desfazer.",
        ["Dialog_ResetCampaignTitle"] = "Resetar campanha",
        ["Dialog_ResetCampaignMessageFormat"] = "Resetar a campanha de '{0}'? Isso apaga a data de início/fim registrada — ela deixa de contar como zerada no calendário e não dá pra desfazer.",

        // Adicionar/renomear jogo manual
        ["AddGame_Title"] = "Adicionar jogo",
        ["AddGame_NameLabel"] = "Nome do jogo:",
        ["AddGame_ExecutableLabel"] = "Executável:",
        ["AddGame_Cancel"] = "Cancelar",
        ["AddGame_Add"] = "Adicionar",
        ["RenameGame_Title"] = "Renomear jogo",
        ["RenameGame_NewNameLabel"] = "Novo nome:",
        ["RenameGame_Cancel"] = "Cancelar",
        ["RenameGame_Rename"] = "Renomear",

        ["ScreenshotCaption_Title"] = "Legenda da screenshot",
        ["ScreenshotCaption_Label"] = "Legenda:",
        ["ScreenshotCaption_Cancel"] = "Cancelar",
        ["ScreenshotCaption_Save"] = "Salvar",
        ["Screenshot_AddCaption"] = "Adicionar legenda",
        ["Screenshot_Delete"] = "Apagar screenshot",
        ["Dialog_DeleteScreenshotTitle"] = "Apagar screenshot",
        ["Dialog_DeleteScreenshotMessage"] = "Apagar essa screenshot? O arquivo é removido do disco e não dá pra desfazer.",
        ["Status_ScreenshotDeleted"] = "Screenshot apagada.",
        ["Screenshot_MultiSelectHint"] = "Dica: Ctrl+clique seleciona várias screenshots; Delete apaga as selecionadas.",
        ["Dialog_DeleteMultipleScreenshotsMessageFormat"] = "Apagar {0} screenshot(s) selecionada(s)? Os arquivos são removidos do disco e não dá pra desfazer.",
        ["Dialog_NameRequiredTitle"] = "Nome obrigatório",
        ["Dialog_NameRequiredMessage"] = "Digite um nome para o jogo.",

        // Opções (sort/filtro/jogos por linha)
        ["Sort_NameAscending"] = "Nome (A-Z)",
        ["Sort_PlaytimeDescending"] = "Mais jogado",
        ["Sort_RecentlyAdded"] = "Adicionado recentemente",
        ["Platform_All"] = "Todas as plataformas",
        ["Platform_Manual"] = "Manual",
        ["PerRowFormat"] = "{0} por linha",

        // Calendário
        ["Weekday_Monday"] = "Segunda-feira",
        ["Weekday_Tuesday"] = "Terça-feira",
        ["Weekday_Wednesday"] = "Quarta-feira",
        ["Weekday_Thursday"] = "Quinta-feira",
        ["Weekday_Friday"] = "Sexta-feira",
        ["Weekday_Saturday"] = "Sábado",
        ["Weekday_Sunday"] = "Domingo",
        ["Calendar_ViewMonth"] = "Mês",
        ["Calendar_ViewYear"] = "Ano",
        ["Calendar_Previous"] = "◀",
        ["Calendar_Next"] = "▶",
        ["Calendar_Today"] = "Hoje",
        ["Calendar_Refresh"] = "Atualizar",
        ["Calendar_PeriodLabelMonthFormat"] = "{0} de {1}",
        ["Calendar_DayHintText"] = "Clique num dia pra selecionar. Ctrl+clique adiciona vários; Shift+clique seleciona um intervalo.",
        ["Calendar_MonthHintText"] = "Clique num mês pra selecionar. Ctrl+clique adiciona vários; Shift+clique seleciona um intervalo.",
        ["Calendar_YearTotalPlaytime"] = "🎮 Tempo total no ano",
        ["Calendar_YearTopGames"] = "🏆 Jogos mais jogados no ano",
        ["Calendar_YearFinishedGames"] = "🎉 Jogos zerados no ano",
        ["Calendar_NoPlaytimeRecorded"] = "Sem jogo registrado",
        ["Calendar_SelectionSummary"] = "Resumo do período selecionado",
        ["Calendar_TotalPlaytime"] = "🎮 Tempo total",
        ["Calendar_AveragePerMonth"] = "📊 Média mensal",
        ["Calendar_AveragePerDay"] = "📊 Média por dia",
        ["Calendar_MonthsPlayed"] = "📅 Meses jogados",
        ["Calendar_DaysPlayed"] = "📅 Dias jogados",
        ["Calendar_TopGame"] = "🏆 Jogo mais jogado",
        ["Calendar_ChartByMonth"] = "Tempo jogado por mês",
        ["Calendar_ChartByDay"] = "Tempo jogado por dia",
        ["Calendar_TopGamesInPeriod"] = "Jogos mais jogados no período",
        ["Calendar_FinishedGamesInPeriod"] = "Jogos zerados no período",
        ["Calendar_MemoriesTitleDay"] = "Lembranças do dia",
        ["Calendar_MemoriesTitleDays"] = "Lembranças dos dias",
        ["Calendar_MemoriesTitleMonth"] = "Lembranças do mês",
        ["Calendar_MemoriesTitleMonths"] = "Lembranças dos meses",
        ["Calendar_MemoriesSortLabel"] = "Ordenar por:",
        ["Calendar_MemoriesSortOldest"] = "Mais antigas",
        ["Calendar_MemoriesSortNewest"] = "Mais recentes",
        ["Calendar_MemoriesSortAlphabetical"] = "Ordem alfabética",
        ["Calendar_MemoriesDayLabelFormat"] = "Dia {0} de {1}",
        ["Calendar_OtherGamesOneFormat"] = "1 outro jogo",
        ["Calendar_OtherGamesManyFormat"] = "{0} outros jogos",
        ["Calendar_OverflowOneFormat"] = "+1 jogo",
        ["Calendar_OverflowManyFormat"] = "+{0} jogos",
        ["Calendar_CountOfTotalFormat"] = "{0} de {1}",
        ["Calendar_TopGameSummaryFormat"] = "{0} — {1}",
        ["Calendar_TopGameSummaryEmpty"] = "—",
        ["Calendar_RemovedGame"] = "(jogo removido)",
        ["Calendar_CampaignStartedTooltipFormat"] = "🚩 Começo de campanha: {0}",
        ["Calendar_CampaignCompletedTooltipFormat"] = "🏆 Campanha concluída: {0}",

        // Mensagens de status (Biblioteca)
        ["Status_Ready"] = "Pronto.",
        ["Status_AutoScreenshotEnabledFormat"] = "Screenshot automático ativado (a cada {0}, enquanto algum jogo estiver rodando).",
        ["Status_AutoScreenshotDisabled"] = "Screenshot automático desativado.",
        ["Status_ApiKeySaved"] = "API key da SteamGridDB salva.",
        ["Status_AllCoveredGamesHaveCover"] = "Todos os jogos elegíveis já têm capa.",
        ["Status_FetchingCoversFormat"] = "Buscando capas para {0} jogo(s)...",
        ["Status_CoversFoundFormat"] = "Capas encontradas para {0} de {1} jogo(s).",
        ["Status_NoRunningGameForScreenshot"] = "Nenhum jogo em execução pra tirar screenshot.",
        ["Status_ScreenshotSavedFormat"] = "Screenshot de '{0}' salvo.",
        ["Status_ScreenshotFailedFormat"] = "Não consegui capturar a janela de '{0}'.",
        ["Status_AutoScreenshotSavedFormat"] = "Screenshot automático de '{0}' salvo.",
        ["Status_AutoScreenshotFallbackGameName"] = "jogo",
        ["Status_AutoScreenshotAutoDisabledFormat"] = "Screenshots automáticas de '{0}' desativadas: não foi possível encontrar a janela do jogo.",
        ["Status_AutoScreenshotStaleWarningFormat"] = "As últimas capturas automáticas de '{0}' saíram idênticas — a captura pode estar travada no mesmo frame.",
        ["Status_ScanningGames"] = "Procurando jogos instalados...",
        ["Status_GamesFoundFormat"] = "{0} jogo(s) encontrado(s).",
        ["Status_GameAddedFormat"] = "'{0}' adicionado à biblioteca.",
        ["Status_GameRemovedFormat"] = "'{0}' removido da biblioteca.",
        ["Status_GameRenamedFormat"] = "Jogo renomeado para '{0}'.",
        ["Status_ExecutablePathUpdatedFormat"] = "Executável de '{0}' atualizado. A captura automática de tempo/screenshots agora usa esse processo.",
        ["Status_NvidiaScreenshotFolderUpdatedFormat"] = "Pasta de screenshots da NVIDIA de '{0}' atualizada.",
        ["Status_GameHiddenFormat"] = "'{0}' ocultado da biblioteca.",
        ["Status_GameUnhiddenFormat"] = "'{0}' voltou a aparecer na biblioteca.",
        ["Status_PlatformNotSupportedFormat"] = "Plataforma {0} ainda não suportada para lançamento.",
        ["Status_LaunchingGameFormat"] = "Iniciando {0}...",
        ["Status_LaunchFailedFormat"] = "Falha ao iniciar {0}: {1}",
        ["Status_GameRunningFormat"] = "{0} está em execução.",
        ["Status_SessionRecordedFormat"] = "{0}: sessão de {1} registrada.",
        ["Status_StartWithWindowsEnabled"] = "Vai iniciar com o Windows (minimizado na bandeja).",
        ["Status_StartWithWindowsDisabled"] = "Não vai mais iniciar com o Windows.",
        ["Tray_Open"] = "Abrir Penguin",
        ["Tray_Exit"] = "Sair",
    };

    private static readonly Dictionary<string, string> En = new()
    {
        // Navigation (MainWindow)
        ["Nav_Library"] = "LIBRARY",
        ["Nav_Memories"] = "MEMORIES",
        ["Nav_Calendar"] = "CALENDAR",
        ["Nav_Settings"] = "SETTINGS",
        ["Shortcut_RegisterFailed"] = "Screenshot shortcut (F9) could not be registered: {0}",
        ["Error_Title"] = "Error",
        ["Error_UnhandledMessage"] = "An unexpected error occurred:\n\n{0}\n\nDetails in %LOCALAPPDATA%\\Penguin\\penguin.log",

        // Settings
        ["Settings_Title"] = "Settings",
        ["Settings_Library"] = "Library",
        ["Settings_RefreshLibrary"] = "Refresh library",
        ["Settings_RefreshLibraryDesc"] = "Scans again for games installed on Steam, Epic, GOG and EA.",
        ["Settings_Screenshots"] = "Screenshots",
        ["Settings_AutoScreenshot"] = "Automatic screenshot while playing",
        ["Settings_Every"] = "every",
        ["Settings_MinWhilePlaying"] = ", while any game is running",
        ["Settings_ManualShortcut"] = "Manual shortcut: F9 (works even with the game in focus).",
        ["Settings_CaptureMode"] = "Capture mode",
        ["Settings_CaptureModeDesc"] = "Standard works well for most games. NVIDIA Overlay avoids the exclusive-fullscreen issue (stuck frame), but requires an NVIDIA GPU with the Overlay enabled and the screenshot shortcut at its default (Alt+F1).",
        ["CaptureMode_Standard"] = "Standard",
        ["CaptureMode_Nvidia"] = "NVIDIA Overlay",
        ["Settings_ScreenshotsFolder"] = "Screenshots folder",
        ["Settings_ScreenshotsFolderDesc"] = "Where screenshots are saved (one subfolder per game inside it). Handy for keeping this off your SSD if the screenshot library grows a lot.",
        ["Settings_ChangeScreenshotsFolder"] = "Change folder...",
        ["Dialog_SelectScreenshotsFolder"] = "Select the new folder for screenshots",
        ["Dialog_MigrateScreenshotsTitle"] = "Move existing screenshots?",
        ["Dialog_MigrateScreenshotsMessageFormat"] = "Move the screenshots already saved from\n{0}\nto\n{1}\nnow?\n\nChoose \"No\" to leave the old ones where they are (they'll keep opening normally) and only use the new folder for future captures.",
        ["Status_ScreenshotsDirectoryChanged"] = "Screenshots folder updated. Future captures will go there.",
        ["Status_MovingScreenshots"] = "Moving screenshots to the new folder...",
        ["Status_ScreenshotsMovedFormat"] = "{0} screenshot(s) moved to the new folder.",
        ["Status_ScreenshotsMovedWithFailuresFormat"] = "{0} screenshot(s) moved, {1} failed (see penguin.log).",
        ["Settings_CoversTitle"] = "Game covers (SteamGridDB)",
        ["Settings_CoversIntro1"] = "Steam games already get an automatic cover. For Epic/GOG/EA/manual games, paste a free API key from ",
        ["Settings_CoversIntro2"] = " here (create an account, log in with Steam, and generate the key under Preferences > API).",
        ["Settings_SaveKey"] = "Save key",
        ["Settings_FetchMissingCovers"] = "Find missing covers",
        ["Settings_FetchMissingCoversDesc"] = "Only looks for a cover for non-Steam games that don't have one yet. May take a while depending on how many are missing.",
        ["Settings_Language"] = "Language",
        ["Settings_LanguageDesc"] = "Changes the interface language. Steam descriptions already fetched in that language are re-fetched automatically the next time the game page opens.",
        ["Settings_Startup"] = "Startup",
        ["Settings_StartWithWindows"] = "Start with Windows",
        ["Settings_StartWithWindowsDesc"] = "Opens straight to the system tray (near the clock), minimized, without showing the window on its own at login. Right-click the tray icon to open the window or exit for good.",
        ["Settings_ResetPlaytimes"] = "Reset all playtimes",
        ["Settings_ResetPlaytimesDesc"] = "Erases the entire playtime history for every game (the Calendar goes back to being empty). Doesn't affect covers, descriptions, campaigns, or screenshots. Cannot be undone.",
        ["Dialog_ResetPlaytimesTitle"] = "Reset playtimes",
        ["Dialog_ResetPlaytimesMessage"] = "Are you sure you want to erase the ENTIRE playtime history for ALL games? The Calendar goes back to being empty. This action cannot be undone.",
        ["Status_PlaytimesReset"] = "All playtimes have been reset.",
        ["Settings_Tips"] = "Tips",
        ["Settings_Tip1"] = "• Left-clicking a game opens its details page.",
        ["Settings_Tip2"] = "• Middle-clicking (scroll button) a game launches it right away, without opening the details page.",
        ["Settings_Tip3"] = "• Right-clicking a game opens a quick menu (play, screenshots, remove).",
        ["Settings_Tip4"] = "• The \"Add Game\" card at the end of the library registers a game that isn't on any of the supported platforms.",

        // Library
        ["Library_SearchLabel"] = "Search:",
        ["Library_GamesPerRow"] = "Games per row",
        ["Library_ShowHidden"] = "Show hidden",
        ["Library_Running"] = "Running",
        ["Library_Hidden"] = "Hidden",
        ["Library_AddGameCard"] = "Add Game",
        ["Menu_Play"] = "Play",
        ["Menu_ShowDetails"] = "View details",
        ["Menu_OpenScreenshotsFolder"] = "Open screenshots folder",
        ["Menu_Rename"] = "Rename...",
        ["Menu_EditExecutablePath"] = "Change executable...",
        ["Menu_EditNvidiaScreenshotFolder"] = "Select NVIDIA screenshots folder...",
        ["Dialog_SelectNvidiaFolder"] = "Select this game's subfolder inside Videos\\NVIDIA",
        ["Menu_RemoveFromLibrary"] = "Remove from library...",
        ["Game_ShowInLibrary"] = "Show in library",
        ["Game_HideFromLibrary"] = "Hide from library",

        // Game details page
        ["Detail_Back"] = "← Back",
        ["Detail_PlatformFormat"] = "Platform: {0}",
        ["Detail_PlaytimeFormat"] = "Playtime: {0}",
        ["Detail_Play"] = "Play",
        ["Detail_Remove"] = "Remove",
        ["Detail_Description"] = "Description",
        ["Detail_RefreshDescription"] = "Refresh",
        ["Detail_RefreshingDescription"] = "Fetching...",
        ["Detail_NoDescription"] = "No description found.",
        ["Detail_Screenshots"] = "Screenshots",

        // Memories (screenshot gallery)
        ["Memories_Refresh"] = "Refresh",
        ["Memories_SearchLabel"] = "Search game:",
        ["Memories_SearchPlaceholder"] = "Game name...",
        ["Memories_NoScreenshotsYet"] = "No screenshots captured yet. Play something with Penguin open (manual: F9, or automatic in Settings) and they'll show up here.",
        ["Memories_NoSearchResults"] = "No game found with that name.",
        ["Screenshot_OpenExternally"] = "Open externally",
        ["Screenshot_OpenContainingFolder"] = "Open containing folder",

        ["Detail_CampaignStart"] = "Start Campaign",
        ["Detail_CampaignComplete"] = "Complete Campaign",
        ["Detail_CampaignCompletedReset"] = "Campaign Completed! - Reset?",
        ["Detail_CampaignStartedAtFormat"] = "Campaign started: {0}",
        ["Detail_CampaignEndedAtFormat"] = "Campaign ended: {0}",
        ["Detail_CampaignPlaytimeFormat"] = "Time to finish: {0}",

        ["Detail_AutoScreenshotEnabledStatus"] = "Automatic screenshots: enabled",
        ["Detail_AutoScreenshotDisabledManual"] = "Automatic screenshots: disabled by you",
        ["Detail_AutoScreenshotDisabledNoWindow"] = "Automatic screenshots: disabled automatically (couldn't find the game's window in several attempts in a row)",
        ["Detail_AutoScreenshotEnable"] = "Re-enable automatic screenshots",
        ["Detail_AutoScreenshotDisable"] = "Disable automatic screenshots",
        ["Detail_AutoScreenshotStaleWarning"] = "The last automatic captures came out identical — this may be exclusive fullscreen mode locking the capture to the same frame (see the README). Manual capture (F9) still works normally.",
        ["Detail_AutoScreenshotStaleWarningDismiss"] = "Got it, dismiss warning",

        // Dialogs (file/confirmation)
        ["Dialog_SelectExecutable"] = "Select the game's executable",
        ["Dialog_ExecutableFilter"] = "Executables (*.exe)|*.exe",
        ["Dialog_RemoveGameTitle"] = "Remove game",
        ["Dialog_RemoveGameMessageFormat"] = "Remove '{0}' from the library? This doesn't uninstall the game, it just takes it out of our tracking (including playtime history and screenshots).",
        ["Dialog_CompleteCampaignTitle"] = "Complete campaign",
        ["Dialog_CompleteCampaignMessageFormat"] = "Confirm you finished the campaign for '{0}'? This records the completion date and time played so far — it can't be undone.",
        ["Dialog_ResetCampaignTitle"] = "Reset campaign",
        ["Dialog_ResetCampaignMessageFormat"] = "Reset the campaign for '{0}'? This erases the recorded start/end date — it stops counting as finished on the calendar and can't be undone.",

        // Add/rename manual game
        ["AddGame_Title"] = "Add game",
        ["AddGame_NameLabel"] = "Game name:",
        ["AddGame_ExecutableLabel"] = "Executable:",
        ["AddGame_Cancel"] = "Cancel",
        ["AddGame_Add"] = "Add",
        ["RenameGame_Title"] = "Rename game",
        ["RenameGame_NewNameLabel"] = "New name:",
        ["RenameGame_Cancel"] = "Cancel",
        ["RenameGame_Rename"] = "Rename",

        ["ScreenshotCaption_Title"] = "Screenshot caption",
        ["ScreenshotCaption_Label"] = "Caption:",
        ["ScreenshotCaption_Cancel"] = "Cancel",
        ["ScreenshotCaption_Save"] = "Save",
        ["Screenshot_AddCaption"] = "Add caption",
        ["Screenshot_Delete"] = "Delete screenshot",
        ["Dialog_DeleteScreenshotTitle"] = "Delete screenshot",
        ["Dialog_DeleteScreenshotMessage"] = "Delete this screenshot? The file is removed from disk and this can't be undone.",
        ["Status_ScreenshotDeleted"] = "Screenshot deleted.",
        ["Screenshot_MultiSelectHint"] = "Tip: Ctrl+click selects multiple screenshots; Delete removes the selected ones.",
        ["Dialog_DeleteMultipleScreenshotsMessageFormat"] = "Delete {0} selected screenshot(s)? The files are removed from disk and this can't be undone.",
        ["Dialog_NameRequiredTitle"] = "Name required",
        ["Dialog_NameRequiredMessage"] = "Enter a name for the game.",

        // Options (sort/filter/games per row)
        ["Sort_NameAscending"] = "Name (A-Z)",
        ["Sort_PlaytimeDescending"] = "Most played",
        ["Sort_RecentlyAdded"] = "Recently added",
        ["Platform_All"] = "All platforms",
        ["Platform_Manual"] = "Manual",
        ["PerRowFormat"] = "{0} per row",

        // Calendar
        ["Weekday_Monday"] = "Monday",
        ["Weekday_Tuesday"] = "Tuesday",
        ["Weekday_Wednesday"] = "Wednesday",
        ["Weekday_Thursday"] = "Thursday",
        ["Weekday_Friday"] = "Friday",
        ["Weekday_Saturday"] = "Saturday",
        ["Weekday_Sunday"] = "Sunday",
        ["Calendar_ViewMonth"] = "Month",
        ["Calendar_ViewYear"] = "Year",
        ["Calendar_Previous"] = "◀",
        ["Calendar_Next"] = "▶",
        ["Calendar_Today"] = "Today",
        ["Calendar_Refresh"] = "Refresh",
        ["Calendar_PeriodLabelMonthFormat"] = "{0} {1}",
        ["Calendar_DayHintText"] = "Click a day to select it. Ctrl+click adds more; Shift+click selects a range.",
        ["Calendar_MonthHintText"] = "Click a month to select it. Ctrl+click adds more; Shift+click selects a range.",
        ["Calendar_YearTotalPlaytime"] = "🎮 Total time this year",
        ["Calendar_YearTopGames"] = "🏆 Most played games this year",
        ["Calendar_YearFinishedGames"] = "🎉 Games finished this year",
        ["Calendar_NoPlaytimeRecorded"] = "No playtime recorded",
        ["Calendar_SelectionSummary"] = "Selected period summary",
        ["Calendar_TotalPlaytime"] = "🎮 Total time",
        ["Calendar_AveragePerMonth"] = "📊 Monthly average",
        ["Calendar_AveragePerDay"] = "📊 Daily average",
        ["Calendar_MonthsPlayed"] = "📅 Months played",
        ["Calendar_DaysPlayed"] = "📅 Days played",
        ["Calendar_TopGame"] = "🏆 Most played game",
        ["Calendar_ChartByMonth"] = "Time played per month",
        ["Calendar_ChartByDay"] = "Time played per day",
        ["Calendar_TopGamesInPeriod"] = "Most played games in period",
        ["Calendar_FinishedGamesInPeriod"] = "Games finished in period",
        ["Calendar_MemoriesTitleDay"] = "Memories from that day",
        ["Calendar_MemoriesTitleDays"] = "Memories from those days",
        ["Calendar_MemoriesTitleMonth"] = "Memories from that month",
        ["Calendar_MemoriesTitleMonths"] = "Memories from those months",
        ["Calendar_MemoriesSortLabel"] = "Sort by:",
        ["Calendar_MemoriesSortOldest"] = "Oldest",
        ["Calendar_MemoriesSortNewest"] = "Newest",
        ["Calendar_MemoriesSortAlphabetical"] = "Alphabetical",
        ["Calendar_MemoriesDayLabelFormat"] = "{1} {0}",
        ["Calendar_OtherGamesOneFormat"] = "1 other game",
        ["Calendar_OtherGamesManyFormat"] = "{0} other games",
        ["Calendar_OverflowOneFormat"] = "+1 game",
        ["Calendar_OverflowManyFormat"] = "+{0} games",
        ["Calendar_CountOfTotalFormat"] = "{0} of {1}",
        ["Calendar_TopGameSummaryFormat"] = "{0} — {1}",
        ["Calendar_TopGameSummaryEmpty"] = "—",
        ["Calendar_RemovedGame"] = "(removed game)",
        ["Calendar_CampaignStartedTooltipFormat"] = "🚩 Campaign started: {0}",
        ["Calendar_CampaignCompletedTooltipFormat"] = "🏆 Campaign completed: {0}",

        // Status messages (Library)
        ["Status_Ready"] = "Ready.",
        ["Status_AutoScreenshotEnabledFormat"] = "Automatic screenshot enabled (every {0}, while any game is running).",
        ["Status_AutoScreenshotDisabled"] = "Automatic screenshot disabled.",
        ["Status_ApiKeySaved"] = "SteamGridDB API key saved.",
        ["Status_AllCoveredGamesHaveCover"] = "All eligible games already have a cover.",
        ["Status_FetchingCoversFormat"] = "Fetching covers for {0} game(s)...",
        ["Status_CoversFoundFormat"] = "Covers found for {0} of {1} game(s).",
        ["Status_NoRunningGameForScreenshot"] = "No game running to take a screenshot of.",
        ["Status_ScreenshotSavedFormat"] = "Screenshot of '{0}' saved.",
        ["Status_ScreenshotFailedFormat"] = "Couldn't capture the window for '{0}'.",
        ["Status_AutoScreenshotSavedFormat"] = "Automatic screenshot of '{0}' saved.",
        ["Status_AutoScreenshotFallbackGameName"] = "game",
        ["Status_AutoScreenshotAutoDisabledFormat"] = "Automatic screenshots of '{0}' disabled: couldn't find the game's window.",
        ["Status_AutoScreenshotStaleWarningFormat"] = "The last automatic captures of '{0}' came out identical — the capture may be stuck on the same frame.",
        ["Status_ScanningGames"] = "Looking for installed games...",
        ["Status_GamesFoundFormat"] = "{0} game(s) found.",
        ["Status_GameAddedFormat"] = "'{0}' added to the library.",
        ["Status_GameRemovedFormat"] = "'{0}' removed from the library.",
        ["Status_GameRenamedFormat"] = "Game renamed to '{0}'.",
        ["Status_ExecutablePathUpdatedFormat"] = "Executable of '{0}' updated. Automatic playtime/screenshot tracking now uses that process.",
        ["Status_NvidiaScreenshotFolderUpdatedFormat"] = "'{0}''s NVIDIA screenshots folder updated.",
        ["Status_GameHiddenFormat"] = "'{0}' hidden from the library.",
        ["Status_GameUnhiddenFormat"] = "'{0}' is showing in the library again.",
        ["Status_PlatformNotSupportedFormat"] = "Platform {0} not supported for launching yet.",
        ["Status_LaunchingGameFormat"] = "Starting {0}...",
        ["Status_LaunchFailedFormat"] = "Failed to start {0}: {1}",
        ["Status_GameRunningFormat"] = "{0} is running.",
        ["Status_SessionRecordedFormat"] = "{0}: session of {1} recorded.",
        ["Status_StartWithWindowsEnabled"] = "Will start with Windows (minimized to tray).",
        ["Status_StartWithWindowsDisabled"] = "Will no longer start with Windows.",
        ["Tray_Open"] = "Open Penguin",
        ["Tray_Exit"] = "Exit",
    };
}
