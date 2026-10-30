using System.Collections.ObjectModel;
using Penguin.App.Infrastructure;
using Penguin.App.Localization;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;

namespace Penguin.App.ViewModels;

public enum CalendarViewMode
{
    Month,
    Year,
}

/// <summary>Item de exibição pro seletor Mês/Ano.</summary>
public record CalendarViewModeOption(string Label, CalendarViewMode Mode)
{
    public override string ToString() => Label;
}

/// <summary>Como ordenar/agrupar "Lembranças do dia(s)/mês(es)" -- ver CalendarViewModel.ApplyMemoriesSort.</summary>
public enum CalendarMemoriesSortOption
{
    /// <summary>Agrupada por dia (sem nome do jogo), dias em ordem crescente.</summary>
    OldestFirst,

    /// <summary>Agrupada por dia (sem nome do jogo), dias em ordem decrescente.</summary>
    NewestFirst,

    /// <summary>Agrupada por jogo, grupos em ordem alfabética pelo nome do jogo -- o padrão.</summary>
    GameNameAlphabetical,
}

/// <summary>Item de exibição pro seletor de ordenação de "Lembranças do dia(s)/mês(es)".</summary>
public record CalendarMemoriesSortOptionItem(string Label, CalendarMemoriesSortOption Value)
{
    public override string ToString() => Label;
}

/// <summary>Screenshots de um mesmo dia (calendário local), usadas nos modos "mais antigas/recentes" de Lembranças -- sem nome do jogo, só a data como cabeçalho ("Dia X de Mês").</summary>
public class CalendarMemoryDayGroupViewModel
{
    public CalendarMemoryDayGroupViewModel(DateTime day, string dayLabel, IReadOnlyList<MemoryScreenshotViewModel> screenshots)
    {
        Day = day;
        DayLabel = dayLabel;
        Screenshots = screenshots;
    }

    public DateTime Day { get; }
    public string DayLabel { get; }
    public IReadOnlyList<MemoryScreenshotViewModel> Screenshots { get; }
}

/// <summary>
/// Calendário de rotina gamer, com duas visões (Mês e Ano) que compartilham
/// o mesmo painel de estatísticas do período selecionado -- em Mês a
/// seleção é de dias, em Ano é de meses.
/// </summary>
public class CalendarViewModel : ObservableObject
{
    // WPF não renderiza emoji colorido em TextBlock/Run (usa glyph
    // monocromático da fonte de fallback) — por isso o ranking usa uma
    // bolinha colorida com essas cores em vez de emoji de medalha.
    private static readonly string[] MedalColors = { "#FFD700", "#C0C0C0", "#CD7F32" };

    /// <summary>Quantos jogos mostrar por dia antes de resumir em "+N jogos".</summary>
    private const int GamesShownPerDay = 3;

    /// <summary>Quantos jogos mostrar num ranking (período selecionado ou ano inteiro) antes de resumir.</summary>
    private const int TopGamesShownInPeriod = 3;

    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly ICampaignRepository _campaignRepository;
    private readonly IScreenshotRepository _screenshotRepository;
    private readonly TagCatalog _tagCatalog;

    public TagCatalog TagCatalog => _tagCatalog;

    /// <summary>Quais screenshots um clique direito atinge: todas as marcadas (Ctrl+clique) se a clicada faz parte da seleção; senão só a clicada.</summary>
    public IReadOnlyList<Guid> GetTagTargets(MemoryScreenshotViewModel clicked)
    {
        var selected = _allMemoriesInPeriod.Where(s => s.IsSelected).ToList();
        var targets = clicked.IsSelected && selected.Count > 0 ? selected : new List<MemoryScreenshotViewModel> { clicked };
        return targets.Select(s => s.ScreenshotId).ToList();
    }

    /// <summary>Estrela / menu de contexto de uma lembrança: vale pra todas as marcadas se a clicada faz parte da seleção; o novo valor é o oposto do da clicada.</summary>
    public void ToggleMemoryFavorite(MemoryScreenshotViewModel clicked)
    {
        var favorite = !clicked.IsFavorite;
        var selected = _allMemoriesInPeriod.Where(s => s.IsSelected).ToList();
        var targets = clicked.IsSelected && selected.Count > 0 ? selected : new List<MemoryScreenshotViewModel> { clicked };

        _screenshotRepository.SetFavorite(targets.Select(s => s.ScreenshotId), favorite);
        foreach (var target in targets)
            target.IsFavorite = favorite;

        // Com o chip "Favoritas" ligado, desfavoritar tira a miniatura da tela na hora.
        if (ShowOnlyFavorites)
            ApplyMemoriesSort(closeViewer: false);
    }

    // ---- Tags nas lembranças: filtro por chips, seleção de miniaturas e modo apagar tag (mesma ideia das Memórias) ----

    /// <summary>Chips de filtro por tag -- ligar um mostra só as lembranças do período que têm ALGUMA das tags ligadas.</summary>
    public ObservableCollection<TagFilterItem> TagFilters { get; } = new();

    private readonly Dictionary<Guid, TagFilterItem> _filterItems = new();
    private readonly HashSet<Guid> _activeTagFilterIds = new();
    private bool _clearingFilters;
    private bool HasActiveTagFilter => _activeTagFilterIds.Count > 0;

    /// <summary>True enquanto nenhum filtro de tag está ligado -- é o chip "Todas" aceso.</summary>
    public bool AllTagsActive => !HasActiveTagFilter;

    private bool _showOnlyFavorites;
    /// <summary>Chip "Favoritas": mostra só as lembranças com estrela (combina com o filtro de tags: precisa passar nos dois).</summary>
    public bool ShowOnlyFavorites
    {
        get => _showOnlyFavorites;
        set
        {
            if (_showOnlyFavorites == value)
                return;

            SetField(ref _showOnlyFavorites, value);
            ApplyMemoriesSort(closeViewer: false);
        }
    }

    private bool PassesTagFilter(MemoryScreenshotViewModel screenshot) =>
        (!ShowOnlyFavorites || screenshot.IsFavorite)
        && (!HasActiveTagFilter || screenshot.Tags.Any(t => _activeTagFilterIds.Contains(t.Id)));

    /// <summary>Chip "Todas": desliga todos os filtros de tag.</summary>
    public void ClearTagFilters()
    {
        _clearingFilters = true;
        try
        {
            foreach (var item in TagFilters.Where(f => f.IsActive).ToList())
                item.IsActive = false;
        }
        finally
        {
            _clearingFilters = false;
        }

        OnTagFilterChanged();
    }

    private void OnTagFilterChanged()
    {
        RaisePropertyChanged(nameof(AllTagsActive));
        ApplyMemoriesSort(closeViewer: false);
    }

    /// <summary>Alinha os chips com o catálogo (reaproveitando os existentes) e descarta filtros de tags apagadas. True se algum filtro ligado deixou de existir.</summary>
    private bool RebuildTagFilters()
    {
        var existingIds = _tagCatalog.Tags.Select(t => t.Id).ToHashSet();
        var droppedActive = _activeTagFilterIds.RemoveWhere(id => !existingIds.Contains(id)) > 0;

        foreach (var goneId in _filterItems.Keys.Where(id => !existingIds.Contains(id)).ToList())
            _filterItems.Remove(goneId);

        var desired = new List<TagFilterItem>();
        foreach (var tag in _tagCatalog.Tags)
        {
            if (!_filterItems.TryGetValue(tag.Id, out var item))
            {
                item = new TagFilterItem(tag, _activeTagFilterIds.Contains(tag.Id));
                var created = item;
                item.ActiveChanged += (_, _) =>
                {
                    if (created.IsActive) _activeTagFilterIds.Add(created.Tag.Id);
                    else _activeTagFilterIds.Remove(created.Tag.Id);

                    if (!_clearingFilters)
                        OnTagFilterChanged();
                };
                _filterItems[tag.Id] = item;
            }
            desired.Add(item);
        }

        ObservableCollectionBatcher.SyncOrdered(TagFilters, desired);
        RaisePropertyChanged(nameof(AllTagsActive));
        return droppedActive;
    }

    private void OnTagsChanged()
    {
        foreach (var memory in _allMemoriesInPeriod)
            _tagCatalog.ApplyTo(memory.ScreenshotId, memory.Tags);

        var dropped = RebuildTagFilters();
        if (dropped || HasActiveTagFilter)
            ApplyMemoriesSort(closeViewer: false);
    }

    private bool _isDeleteMode;
    /// <summary>Modo "apagar tag": enquanto ligado, clicar numa tag a apaga (em vez de filtrar/aplicar).</summary>
    public bool IsDeleteMode
    {
        get => _isDeleteMode;
        set
        {
            if (_isDeleteMode == value)
                return;

            SetField(ref _isDeleteMode, value);
            RaisePropertyChanged(nameof(DeleteModeLabel));
        }
    }

    public string DeleteModeLabel => Loc.Instance[IsDeleteMode ? "Memories_DeleteTagCancel" : "Memories_DeleteTag"];

    public void DeleteTag(TagFilterItem item) => _tagCatalog.Delete(item.Tag);

    /// <summary>Alguma lembrança marcada (Ctrl+clique) -- com isso, clicar numa tag aplica em vez de filtrar. Nome diferente de HasSelection, que é a seleção de dias/meses.</summary>
    public bool HasMemorySelection => _allMemoriesInPeriod.Any(s => s.IsSelected);

    public IReadOnlyList<Guid> GetSelectedMemoryIds() =>
        _allMemoriesInPeriod.Where(s => s.IsSelected).Select(s => s.ScreenshotId).ToList();

    private MemoryScreenshotViewModel? _memorySelectionAnchor;

    public void ToggleMemorySelection(MemoryScreenshotViewModel screenshot)
    {
        screenshot.IsSelected = !screenshot.IsSelected;
        _memorySelectionAnchor = screenshot;
    }

    /// <summary>Ctrl+Shift+clique: marca as lembranças visíveis entre o último ponto de clique e esta, na ordem da tela.</summary>
    public void SelectMemoryRange(MemoryScreenshotViewModel screenshot)
    {
        var flat = FlatMemories;
        var from = _memorySelectionAnchor is null ? -1 : flat.ToList().IndexOf(_memorySelectionAnchor);
        var to = flat.ToList().IndexOf(screenshot);
        if (from < 0 || to < 0)
        {
            ToggleMemorySelection(screenshot);
            return;
        }

        for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
            flat[i].IsSelected = true;
    }

    public void ClearMemorySelection()
    {
        foreach (var memory in _allMemoriesInPeriod.Where(s => s.IsSelected).ToList())
            memory.IsSelected = false;
    }

    private void RaiseMemorySelectionChanged() => RaisePropertyChanged(nameof(HasMemorySelection));

    /// <summary>
    /// Dias selecionados na visão Mês — sobrevive à troca de mês exibido de
    /// propósito, pra dar pra comparar dias de meses diferentes se o
    /// usuário quiser.
    /// </summary>
    private readonly HashSet<DateTime> _selectedDates = new();
    private DateTime? _dateSelectionAnchor;

    /// <summary>Meses selecionados na visão Ano — mesma lógica, mas por mês em vez de por dia.</summary>
    private readonly HashSet<DateTime> _selectedMonths = new();
    private DateTime? _monthSelectionAnchor;

    /// <summary>
    /// Data-âncora do período atualmente exibido — o significado depende
    /// do modo: primeiro dia do mês (Mês) ou 1º de janeiro do ano (Ano).
    /// </summary>
    private DateTime _periodAnchor;

    public ObservableCollection<CalendarDayViewModel> Days { get; } = new();
    public ObservableCollection<MonthTileViewModel> MonthTiles { get; } = new();
    public ObservableCollection<DayBarViewModel> DayBars { get; } = new();
    public ObservableCollection<GameDistributionViewModel> TopGamesInPeriod { get; } = new();

    /// <summary>Ranking dos jogos mais jogados no ano inteiro exibido — sempre visível na visão Ano, independente de seleção.</summary>
    public ObservableCollection<GameDistributionViewModel> YearTopGames { get; } = new();

    /// <summary>Jogos zerados (campanha concluída) no período selecionado — dia(s) na visão Mês, mês(es) na visão Ano.</summary>
    public ObservableCollection<FinishedGameViewModel> FinishedGamesInPeriod { get; } = new();

    /// <summary>Jogos zerados no ano inteiro exibido — sempre visível na visão Ano, independente de seleção.</summary>
    public ObservableCollection<FinishedGameViewModel> YearFinishedGames { get; } = new();

    /// <summary>
    /// Todas as screenshots do período selecionado (dia(s) na visão Mês,
    /// mês(es) na visão Ano), sem ordenar/agrupar ainda -- ApplyMemoriesSort
    /// é quem distribui isso entre MemoriesInPeriod (agrupada por jogo) e
    /// MemoriesByDayInPeriod (agrupada por dia) conforme SelectedMemoriesSortOption.
    /// </summary>
    private List<MemoryScreenshotViewModel> _allMemoriesInPeriod = new();

    /// <summary>Screenshots do período agrupadas por jogo (ordem alfabética pelo nome) -- populada só quando SelectedMemoriesSortOption é GameNameAlphabetical.</summary>
    public ObservableCollection<GameMemoryGroupViewModel> MemoriesInPeriod { get; } = new();

    /// <summary>Screenshots do período agrupadas por dia, sem nome do jogo -- populada só quando SelectedMemoriesSortOption é OldestFirst/NewestFirst.</summary>
    public ObservableCollection<CalendarMemoryDayGroupViewModel> MemoriesByDayInPeriod { get; } = new();

    public bool HasMemoriesInPeriod => _allMemoriesInPeriod.Count > 0;
    public bool IsMemoriesGroupedView => SelectedMemoriesSortOption.Value == CalendarMemoriesSortOption.GameNameAlphabetical;
    public bool IsMemoriesByDayView => !IsMemoriesGroupedView;

    private IReadOnlyList<CalendarMemoriesSortOptionItem> _memoriesSortOptions = null!;
    public IReadOnlyList<CalendarMemoriesSortOptionItem> MemoriesSortOptions
    {
        get => _memoriesSortOptions;
        private set => SetField(ref _memoriesSortOptions, value);
    }

    private CalendarMemoriesSortOptionItem _selectedMemoriesSortOption = null!;
    public CalendarMemoriesSortOptionItem SelectedMemoriesSortOption
    {
        get => _selectedMemoriesSortOption;
        set
        {
            SetField(ref _selectedMemoriesSortOption, value);
            RaisePropertyChanged(nameof(IsMemoriesGroupedView));
            RaisePropertyChanged(nameof(IsMemoriesByDayView));
            ApplyMemoriesSort();
        }
    }

    /// <summary>"Lembranças do dia/mês" (singular) ou "...dias/meses" (plural), conforme o modo e a quantidade selecionada.</summary>
    public string MemoriesTitle => ViewMode == CalendarViewMode.Year
        ? Loc.Instance[_selectedMonths.Count > 1 ? "Calendar_MemoriesTitleMonths" : "Calendar_MemoriesTitleMonth"]
        : Loc.Instance[_selectedDates.Count > 1 ? "Calendar_MemoriesTitleDays" : "Calendar_MemoriesTitleDay"];

    /// <summary>Comandos do visualizador em tela cheia das screenshots do período -- mesma ideia da galeria de Memórias (ver MemoriesViewModel).</summary>
    public RelayCommand<MemoryScreenshotViewModel> OpenMemoryViewerCommand { get; }
    public RelayCommand CloseMemoryViewerCommand { get; }
    public RelayCommand PreviousMemoryCommand { get; }
    public RelayCommand NextMemoryCommand { get; }

    private MemoryScreenshotViewModel? _selectedMemory;
    public MemoryScreenshotViewModel? SelectedMemory
    {
        get => _selectedMemory;
        private set
        {
            // Solta a full-res da foto que está deixando de ser exibida
            // ANTES de trocar -- ponto único por onde a foto aberta no
            // visualizador muda (seta, trocar de foto, fechar), então
            // cobre os três casos sem precisar duplicar em cada um (ver
            // MemoryScreenshotViewModel.UnloadFullImage).
            if (!ReferenceEquals(_selectedMemory, value))
                _selectedMemory?.UnloadFullImage();

            // Ao abrir, congela a lista que a faixa de miniaturas do visualizador mostra.
            if (_selectedMemory is null && value is not null)
            {
                _viewerItems = FlatMemories;
                RaisePropertyChanged(nameof(ViewerItems));
            }

            SetField(ref _selectedMemory, value);
            RaisePropertyChanged(nameof(IsMemoryViewerOpen));
            RaisePropertyChanged(nameof(CanGoToPreviousMemory));
            RaisePropertyChanged(nameof(CanGoToNextMemory));
            RaisePropertyChanged(nameof(ViewerCurrent));
            RaisePropertyChanged(nameof(ViewerGameName));
            RaisePropertyChanged(nameof(ViewerCounterText));
            RaisePropertyChanged(nameof(CanViewerGoPrevious));
            RaisePropertyChanged(nameof(CanViewerGoNext));
        }
    }

    // ---- Contrato do ScreenshotViewer (controle compartilhado por Memórias, Calendário e página do jogo) ----
    private IReadOnlyList<MemoryScreenshotViewModel> _viewerItems = Array.Empty<MemoryScreenshotViewModel>();
    public IReadOnlyList<MemoryScreenshotViewModel> ViewerItems => _viewerItems;

    /// <summary>A foto aberta; o setter existe pra faixa de miniaturas (clicar numa miniatura troca a foto).</summary>
    public object? ViewerCurrent
    {
        get => SelectedMemory;
        set
        {
            if (value is MemoryScreenshotViewModel memory)
                SelectedMemory = memory;
        }
    }

    public string ViewerGameName => SelectedMemory?.GameName ?? string.Empty;
    public string ViewerCounterText
    {
        get
        {
            var index = SelectedMemory is null ? -1 : _viewerItems.ToList().IndexOf(SelectedMemory);
            return index < 0 ? string.Empty : $"{index + 1} / {_viewerItems.Count}";
        }
    }

    public RelayCommand ViewerCloseCommand => CloseMemoryViewerCommand;
    public RelayCommand ViewerPreviousCommand => PreviousMemoryCommand;
    public RelayCommand ViewerNextCommand => NextMemoryCommand;
    public bool CanViewerGoPrevious => CanGoToPreviousMemory;
    public bool CanViewerGoNext => CanGoToNextMemory;

    public bool IsMemoryViewerOpen => SelectedMemory is not null;
    public bool CanGoToPreviousMemory => SelectedMemory is not null && FlatMemoryIndexOf(SelectedMemory) > 0;
    public bool CanGoToNextMemory => SelectedMemory is not null && FlatMemoryIndexOf(SelectedMemory) < FlatMemories.Count - 1;

    /// <summary>Lista "achatada" pra navegação Anterior/Próxima do visualizador -- de onde ela vem depende do modo de ordenação ativo (ver IsMemoriesGroupedView).</summary>
    private IReadOnlyList<MemoryScreenshotViewModel> FlatMemories => IsMemoriesGroupedView
        ? MemoriesInPeriod.SelectMany(g => g.Screenshots).ToList()
        : MemoriesByDayInPeriod.SelectMany(g => g.Screenshots).ToList();

    /// <summary>Cabeçalho dos dias da semana, segunda a domingo (mesma ordem da grade) — usado na visão Mês. Reconstruído a cada troca de idioma (ver ReloadLocalizedOptions).</summary>
    private IReadOnlyList<string> _weekdayHeaders = null!;
    public IReadOnlyList<string> WeekdayHeaders
    {
        get => _weekdayHeaders;
        private set => SetField(ref _weekdayHeaders, value);
    }

    private IReadOnlyList<CalendarViewModeOption> _viewModeOptions = null!;
    public IReadOnlyList<CalendarViewModeOption> ViewModeOptions
    {
        get => _viewModeOptions;
        private set => SetField(ref _viewModeOptions, value);
    }

    private CalendarViewModeOption _selectedViewModeOption;
    public CalendarViewModeOption SelectedViewModeOption
    {
        get => _selectedViewModeOption;
        set
        {
            SetField(ref _selectedViewModeOption, value);
            RaisePropertyChanged(nameof(IsDayGridView));
            RaisePropertyChanged(nameof(IsYearView));
            RaisePropertyChanged(nameof(AverageLabel));
            RaisePropertyChanged(nameof(CountLabel));
            RaisePropertyChanged(nameof(ChartTitle));
            RaisePropertyChanged(nameof(MemoriesTitle));
            ReloadPeriod();
        }
    }

    private CalendarViewMode ViewMode => SelectedViewModeOption.Mode;

    public bool IsDayGridView => ViewMode == CalendarViewMode.Month;
    public bool IsYearView => ViewMode == CalendarViewMode.Year;

    /// <summary>Rótulos do painel de estatísticas mudam de sentido conforme a unidade selecionada é dia (Mês) ou mês (Ano).</summary>
    public string AverageLabel => Loc.Instance[IsYearView ? "Calendar_AveragePerMonth" : "Calendar_AveragePerDay"];
    public string CountLabel => Loc.Instance[IsYearView ? "Calendar_MonthsPlayed" : "Calendar_DaysPlayed"];
    public string ChartTitle => Loc.Instance[IsYearView ? "Calendar_ChartByMonth" : "Calendar_ChartByDay"];

    public RelayCommand PreviousCommand { get; }
    public RelayCommand NextCommand { get; }
    public RelayCommand TodayCommand { get; }

    /// <summary>Botão "Atualizar" -- recarrega o período exibido do zero (mesmo caminho de Refresh(), chamado de fora quando algo relevante muda).</summary>
    public RelayCommand RefreshCommand { get; }

    public string PeriodLabel => ViewMode switch
    {
        CalendarViewMode.Year => _periodAnchor.Year.ToString(),
        _ => Loc.Instance.Format("Calendar_PeriodLabelMonthFormat", CapitalizedMonth(_periodAnchor), _periodAnchor.Year),
    };

    private bool _hasSelection;
    public bool HasSelection
    {
        get => _hasSelection;
        private set => SetField(ref _hasSelection, value);
    }

    private string _totalPlaytimeFormatted = string.Empty;
    public string TotalPlaytimeFormatted
    {
        get => _totalPlaytimeFormatted;
        private set => SetField(ref _totalPlaytimeFormatted, value);
    }

    private string _averagePerDayFormatted = string.Empty;
    public string AveragePerDayFormatted
    {
        get => _averagePerDayFormatted;
        private set => SetField(ref _averagePerDayFormatted, value);
    }

    private string _topGameSummary = string.Empty;
    public string TopGameSummary
    {
        get => _topGameSummary;
        private set => SetField(ref _topGameSummary, value);
    }

    private string _daysPlayedSummary = string.Empty;
    public string DaysPlayedSummary
    {
        get => _daysPlayedSummary;
        private set => SetField(ref _daysPlayedSummary, value);
    }

    private int _otherGamesCount;
    public int OtherGamesCount
    {
        get => _otherGamesCount;
        private set
        {
            SetField(ref _otherGamesCount, value);
            RaisePropertyChanged(nameof(HasOtherGames));
            RaisePropertyChanged(nameof(OtherGamesText));
        }
    }

    public bool HasOtherGames => OtherGamesCount > 0;
    public string OtherGamesText => OtherGamesCount == 1
        ? Loc.Instance["Calendar_OtherGamesOneFormat"]
        : Loc.Instance.Format("Calendar_OtherGamesManyFormat", OtherGamesCount);

    private string _yearTotalPlaytimeFormatted = string.Empty;
    public string YearTotalPlaytimeFormatted
    {
        get => _yearTotalPlaytimeFormatted;
        private set => SetField(ref _yearTotalPlaytimeFormatted, value);
    }

    private int _yearOtherGamesCount;
    public int YearOtherGamesCount
    {
        get => _yearOtherGamesCount;
        private set
        {
            SetField(ref _yearOtherGamesCount, value);
            RaisePropertyChanged(nameof(HasYearOtherGames));
            RaisePropertyChanged(nameof(YearOtherGamesText));
        }
    }

    public bool HasYearOtherGames => YearOtherGamesCount > 0;
    public string YearOtherGamesText => YearOtherGamesCount == 1
        ? Loc.Instance["Calendar_OtherGamesOneFormat"]
        : Loc.Instance.Format("Calendar_OtherGamesManyFormat", YearOtherGamesCount);

    public bool HasFinishedGames => FinishedGamesInPeriod.Count > 0;
    public bool HasYearFinishedGames => YearFinishedGames.Count > 0;

    /// <summary>Texto do botão que abre a lista de zerados do ano ("🏆 13 zerados").</summary>
    public string YearFinishedButtonText => Loc.Instance.Format("Calendar_YearFinishedButtonFormat", YearFinishedGames.Count);

    public CalendarViewModel(IGameRepository gameRepository, ISessionRepository sessionRepository, ICampaignRepository campaignRepository, IScreenshotRepository screenshotRepository, TagCatalog tagCatalog)
    {
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;
        _campaignRepository = campaignRepository;
        _screenshotRepository = screenshotRepository;
        _tagCatalog = tagCatalog;
        _tagCatalog.Changed += (_, _) => OnTagsChanged();
        RebuildTagFilters();

        ReloadLocalizedOptions();
        _selectedViewModeOption = ViewModeOptions[0];
        // Sempre "mais antigas primeiro", agrupadas por dia: a escolha de ordenação saiu da tela.
        _selectedMemoriesSortOption = MemoriesSortOptions.First(o => o.Value == CalendarMemoriesSortOption.OldestFirst);

        PreviousCommand = new RelayCommand(() => Navigate(-1));
        NextCommand = new RelayCommand(() => Navigate(1));
        TodayCommand = new RelayCommand(() =>
        {
            _periodAnchor = AnchorFor(DateTime.Today, ViewMode);
            ReloadPeriod();
        });
        RefreshCommand = new RelayCommand(Refresh);
        OpenMemoryViewerCommand = new RelayCommand<MemoryScreenshotViewModel>(s => SelectedMemory = s);
        CloseMemoryViewerCommand = new RelayCommand(() => SelectedMemory = null);
        PreviousMemoryCommand = new RelayCommand(() => NavigateMemory(-1));
        NextMemoryCommand = new RelayCommand(() => NavigateMemory(1));

        _periodAnchor = AnchorFor(DateTime.Today, ViewMode);
        ReloadPeriod();

        // Troca de idioma não só re-traduz textos fixos (via binding no
        // Loc) como também precisa recalcular tudo que já foi formatado em
        // string (nomes de mês, "de"/sem "de", resumos do período) e
        // reconstruir as listas com Label localizada (dias da semana,
        // opções Mês/Ano) sem perder a seleção/modo atual.
        Loc.Instance.LanguageChanged += (_, _) =>
        {
            var currentMode = ViewMode;
            var currentSortOption = CalendarMemoriesSortOption.OldestFirst;
            ReloadLocalizedOptions();
            _selectedViewModeOption = ViewModeOptions.First(o => o.Mode == currentMode);
            _selectedMemoriesSortOption = MemoriesSortOptions.First(o => o.Value == currentSortOption);
            RaisePropertyChanged(nameof(SelectedViewModeOption));
            RaisePropertyChanged(nameof(SelectedMemoriesSortOption));
            // IsDayGridView/IsYearView não mudam de VALOR aqui (o modo
            // continua o mesmo, só a Label do option trocou de idioma),
            // mas os bindings de Visibility no XAML (grade do Mês vs.
            // resumo do Ano) só reavaliam quando alguém dispara o
            // PropertyChanged -- sem isso, o painel do modo antigo (se
            // algum dia tiver ficado Visible por qualquer motivo) nunca
            // reavalia e pode continuar aparecendo do lado do modo atual.
            RaisePropertyChanged(nameof(IsDayGridView));
            RaisePropertyChanged(nameof(IsYearView));
            RaisePropertyChanged(nameof(AverageLabel));
            RaisePropertyChanged(nameof(CountLabel));
            RaisePropertyChanged(nameof(ChartTitle));
            RaisePropertyChanged(nameof(MemoriesTitle));
            ReloadPeriod();
        };
    }

    private void ReloadLocalizedOptions()
    {
        WeekdayHeaders = new[]
        {
            Loc.Instance["Weekday_Monday"], Loc.Instance["Weekday_Tuesday"], Loc.Instance["Weekday_Wednesday"],
            Loc.Instance["Weekday_Thursday"], Loc.Instance["Weekday_Friday"], Loc.Instance["Weekday_Saturday"],
            Loc.Instance["Weekday_Sunday"],
        }.Select(name => name.Length > 3 ? name[..3] : name).ToArray();
        ViewModeOptions = new[]
        {
            new CalendarViewModeOption(Loc.Instance["Calendar_ViewMonth"], CalendarViewMode.Month),
            new CalendarViewModeOption(Loc.Instance["Calendar_ViewYear"], CalendarViewMode.Year),
        };
        MemoriesSortOptions = new[]
        {
            new CalendarMemoriesSortOptionItem(Loc.Instance["Calendar_MemoriesSortOldest"], CalendarMemoriesSortOption.OldestFirst),
        };
    }

    private static DateTime FirstDayOfMonth(DateTime date) => new(date.Year, date.Month, 1);

    private static DateTime AnchorFor(DateTime date, CalendarViewMode mode) => mode switch
    {
        CalendarViewMode.Year => new DateTime(date.Year, 1, 1),
        _ => FirstDayOfMonth(date),
    };

    /// <summary>
    /// Recarrega o período exibido do zero — chamado de fora (ver
    /// ShellViewModel) sempre que algo que o Calendário não observa
    /// diretamente muda os dados por trás dele, como uma campanha
    /// concluída/resetada na página do jogo.
    /// </summary>
    public void Refresh() => ReloadPeriod();

    private void Navigate(int direction)
    {
        _periodAnchor = ViewMode switch
        {
            CalendarViewMode.Year => _periodAnchor.AddYears(direction),
            _ => _periodAnchor.AddMonths(direction),
        };
        ReloadPeriod();
    }

    private void ReloadPeriod()
    {
        RaisePropertyChanged(nameof(PeriodLabel));

        if (ViewMode == CalendarViewMode.Year)
            LoadYear();
        else
            LoadDayGrid(StartOfWeek(_periodAnchor), EndOfWeek(_periodAnchor.AddMonths(1).AddDays(-1)));

        // A troca de período/modo não muda quais dias ou meses estão
        // selecionados, mas o painel de estatísticas precisa refletir o
        // conjunto de seleção correspondente ao modo agora ativo.
        RecomputeSelectionStats();
    }

    /// <summary>Popula Days pra visão Mês (grade completa, semanas de fora do mês esmaecidas).</summary>
    private void LoadDayGrid(DateTime gridStart, DateTime gridEnd)
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var currentMonth = FirstDayOfMonth(_periodAnchor).Month;

        Days.Clear();
        for (var date = gridStart; date <= gridEnd; date = date.AddDays(1))
        {
            var playtimes = _sessionRepository.GetPlaytimeByDay(date);

            var allGames = playtimes
                .Select(p => new DailyEntryViewModel(
                    games.TryGetValue(p.GameId, out var game) ? game.Name : "(jogo removido)", p.Duration))
                .ToList();

            var (dayStartUtc, dayEndUtc) = DayBoundsUtc(date);
            var startedCampaigns = _campaignRepository.GetStartedBetween(dayStartUtc, dayEndUtc)
                .Select(r => GameName(games, r.GameId)).ToList();
            var completedCampaigns = _campaignRepository.GetCompletedBetween(dayStartUtc, dayEndUtc)
                .Select(r => GameName(games, r.GameId)).ToList();

            Days.Add(new CalendarDayViewModel(
                date,
                isInCurrentMonth: date.Month == currentMonth,
                isToday: date.Date == DateTime.Today,
                isFuture: date.Date > DateTime.Today,
                isSelected: _selectedDates.Contains(date.Date),
                allGames,
                GamesShownPerDay,
                startedCampaigns,
                completedCampaigns));
        }
    }

    private static (DateTime Start, DateTime End) DayBoundsUtc(DateTime localDay)
    {
        var start = localDay.Date;
        return (start.ToUniversalTime(), start.AddDays(1).ToUniversalTime());
    }

    /// <summary>Popula MonthTiles pra visão Ano e acumula o resumo do ano inteiro (sempre visível, independente de seleção).</summary>
    private void LoadYear()
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var year = _periodAnchor.Year;
        var currentMonthAnchor = FirstDayOfMonth(DateTime.Today);

        var yearPerGameTotals = new Dictionary<Guid, TimeSpan>();
        var yearTotal = TimeSpan.Zero;

        MonthTiles.Clear();
        for (var month = 1; month <= 12; month++)
        {
            var monthStart = new DateTime(year, month, 1);
            var (monthTotal, perGameTotals) = ComputeMonthTotals(monthStart);

            yearTotal += monthTotal;
            foreach (var (gameId, duration) in perGameTotals)
                yearPerGameTotals[gameId] = yearPerGameTotals.GetValueOrDefault(gameId) + duration;

            var topGame = perGameTotals.OrderByDescending(kv => kv.Value).FirstOrDefault();
            var topGameName = topGame.Key != Guid.Empty ? GameName(games, topGame.Key) : null;

            MonthTiles.Add(new MonthTileViewModel(
                monthStart,
                monthTotal,
                topGameName,
                isCurrentMonth: monthStart == currentMonthAnchor,
                isFuture: monthStart > currentMonthAnchor,
                isSelected: _selectedMonths.Contains(monthStart)));
        }
        var maxMonthTicks = MonthTiles.Max(t => t.TotalPlaytime.Ticks);
        foreach (var tile in MonthTiles)
            tile.BarRatio = maxMonthTicks > 0 ? (double)tile.TotalPlaytime.Ticks / maxMonthTicks : 0;

        YearTotalPlaytimeFormatted = FormatDuration(yearTotal);

        var orderedYearGames = yearPerGameTotals.OrderByDescending(kv => kv.Value).ToList();
        YearTopGames.Clear();
        for (var i = 0; i < Math.Min(TopGamesShownInPeriod, orderedYearGames.Count); i++)
        {
            var (gameId, duration) = orderedYearGames[i];
            YearTopGames.Add(new GameDistributionViewModel(i + 1, MedalColors[i], GameName(games, gameId), duration));
        }
        YearOtherGamesCount = Math.Max(0, orderedYearGames.Count - TopGamesShownInPeriod);

        var yearStartUtc = new DateTime(year, 1, 1).ToUniversalTime();
        var yearEndUtc = new DateTime(year + 1, 1, 1).ToUniversalTime();
        YearFinishedGames.Clear();
        foreach (var run in _campaignRepository.GetCompletedBetween(yearStartUtc, yearEndUtc).OrderBy(r => r.EndedAt))
            YearFinishedGames.Add(new FinishedGameViewModel(GameName(games, run.GameId), run.EndedAt!.Value));
        RaisePropertyChanged(nameof(HasYearFinishedGames));
        foreach (var tile in MonthTiles)
            tile.FinishedCount = YearFinishedGames.Count(f => f.EndedAtLocal.Month == tile.MonthStart.Month);
        RaisePropertyChanged(nameof(YearFinishedButtonText));
    }

    /// <summary>Soma o tempo jogado (e por jogo) de um mês inteiro, ignorando dias futuros.</summary>
    private (TimeSpan Total, Dictionary<Guid, TimeSpan> PerGame) ComputeMonthTotals(DateTime monthStart)
    {
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var perGameTotals = new Dictionary<Guid, TimeSpan>();
        var monthTotal = TimeSpan.Zero;

        for (var date = monthStart; date <= monthEnd; date = date.AddDays(1))
        {
            if (date > DateTime.Today)
                break;

            foreach (var playtime in _sessionRepository.GetPlaytimeByDay(date))
            {
                monthTotal += playtime.Duration;
                perGameTotals[playtime.GameId] = perGameTotals.GetValueOrDefault(playtime.GameId) + playtime.Duration;
            }
        }

        return (monthTotal, perGameTotals);
    }

    /// <summary>
    /// Clique simples troca a seleção pro dia clicado; Ctrl+clique
    /// adiciona/remove esse dia da seleção; Shift+clique seleciona o
    /// intervalo entre o último dia âncora e o clicado.
    /// </summary>
    public void SelectDay(DateTime date, bool isCtrlHeld, bool isShiftHeld)
    {
        date = date.Date;

        if (isShiftHeld && _dateSelectionAnchor is { } anchor)
        {
            // Shift: troca a seleção pelo intervalo; Ctrl+Shift: SOMA o intervalo ao que já estava selecionado.
            if (!isCtrlHeld)
                _selectedDates.Clear();
            foreach (var d in DateRange(anchor, date))
                _selectedDates.Add(d);
        }
        else if (isCtrlHeld)
        {
            if (!_selectedDates.Add(date))
                _selectedDates.Remove(date);
            _dateSelectionAnchor = date;
        }
        else
        {
            _selectedDates.Clear();
            _selectedDates.Add(date);
            _dateSelectionAnchor = date;
        }

        foreach (var day in Days)
            day.IsSelected = _selectedDates.Contains(day.Date);

        RecomputeSelectionStats();
    }

    public RelayCommand ClearSelectionCommand => new(ClearSelection);

    /// <summary>Tira a seleção de dias/meses (botão "Limpar seleção" do resumo).</summary>
    public void ClearSelection()
    {
        _selectedDates.Clear();
        _selectedMonths.Clear();
        _dateSelectionAnchor = null;
        _monthSelectionAnchor = null;
        foreach (var day in Days) day.IsSelected = false;
        foreach (var tile in MonthTiles) tile.IsSelected = false;
        RecomputeSelectionStats();
    }

    /// <summary>"1 a 3 de outubro · 3 dias" (ou meses, na visão Ano): o período do resumo em uma linha.</summary>
    public string SelectionRangeLabel
    {
        get
        {
            var culture = Loc.Instance.Culture;
            if (IsYearView)
            {
                if (_selectedMonths.Count == 0) return string.Empty;
                var months = _selectedMonths.OrderBy(m => m).ToList();
                var first = months[0].ToString("MMMM", culture);
                var last = months[^1].ToString("MMMM", culture);
                var range = months.Count == 1 ? first : $"{first} – {last}";
                return Loc.Instance.Format("Calendar_SelectionRangeMonthsFormat", range, months.Count);
            }

            if (_selectedDates.Count == 0) return string.Empty;
            var days = _selectedDates.OrderBy(d => d).ToList();
            var contiguous = days.Count == (days[^1] - days[0]).Days + 1;
            string text;
            if (days.Count == 1)
                text = days[0].ToString("d MMMM", culture);
            else if (contiguous && days[0].Month == days[^1].Month)
                text = $"{days[0].Day} – {days[^1].ToString("d MMMM", culture)}";
            else
                text = $"{days[0].ToString("d MMM", culture)} – {days[^1].ToString("d MMM", culture)}";
            return Loc.Instance.Format("Calendar_SelectionRangeDaysFormat", text, days.Count);
        }
    }

    /// <summary>Mesma lógica de seleção de <see cref="SelectDay"/>, mas por mês — usada na visão Ano.</summary>
    public void SelectMonth(DateTime monthStart, bool isCtrlHeld, bool isShiftHeld)
    {
        monthStart = FirstDayOfMonth(monthStart);

        if (isShiftHeld && _monthSelectionAnchor is { } anchor)
        {
            if (!isCtrlHeld)
                _selectedMonths.Clear();
            foreach (var m in MonthRange(anchor, monthStart))
                _selectedMonths.Add(m);
        }
        else if (isCtrlHeld)
        {
            if (!_selectedMonths.Add(monthStart))
                _selectedMonths.Remove(monthStart);
            _monthSelectionAnchor = monthStart;
        }
        else
        {
            _selectedMonths.Clear();
            _selectedMonths.Add(monthStart);
            _monthSelectionAnchor = monthStart;
        }

        foreach (var tile in MonthTiles)
            tile.IsSelected = _selectedMonths.Contains(tile.MonthStart);

        RecomputeSelectionStats();
    }

    private static IEnumerable<DateTime> DateRange(DateTime start, DateTime end)
    {
        if (start > end) (start, end) = (end, start);
        for (var d = start; d <= end; d = d.AddDays(1))
            yield return d;
    }

    private static IEnumerable<DateTime> MonthRange(DateTime start, DateTime end)
    {
        if (start > end) (start, end) = (end, start);
        for (var m = start; m <= end; m = m.AddMonths(1))
            yield return m;
    }

    private void RecomputeSelectionStats()
    {
        RaisePropertyChanged(nameof(SelectionRangeLabel));
        if (ViewMode == CalendarViewMode.Year)
            RecomputeMonthSelectionStats();
        else
            RecomputeDaySelectionStats();
    }

    private void RecomputeDaySelectionStats()
    {
        HasSelection = _selectedDates.Count > 0;
        if (!HasSelection)
        {
            DayBars.Clear();
            TopGamesInPeriod.Clear();
            OtherGamesCount = 0;
            FinishedGamesInPeriod.Clear();
            RaisePropertyChanged(nameof(HasFinishedGames));
            RecomputeMemories(Array.Empty<DateTime>());
            return;
        }

        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var perGameTotals = new Dictionary<Guid, TimeSpan>();
        var dayTotals = new List<(DateTime Date, TimeSpan Total)>();
        var daysWithPlay = 0;
        var finishedGames = new List<FinishedGameViewModel>();

        foreach (var date in _selectedDates.OrderBy(d => d))
        {
            var playtimes = _sessionRepository.GetPlaytimeByDay(date);
            var dayTotalTicks = playtimes.Sum(p => p.Duration.Ticks);
            var dayTotal = TimeSpan.FromTicks(dayTotalTicks);
            dayTotals.Add((date, dayTotal));
            if (dayTotal > TimeSpan.Zero)
                daysWithPlay++;

            foreach (var playtime in playtimes)
                perGameTotals[playtime.GameId] = perGameTotals.GetValueOrDefault(playtime.GameId) + playtime.Duration;

            var (dayStartUtc, dayEndUtc) = DayBoundsUtc(date);
            finishedGames.AddRange(_campaignRepository.GetCompletedBetween(dayStartUtc, dayEndUtc)
                .Select(r => new FinishedGameViewModel(GameName(games, r.GameId), r.EndedAt!.Value)));
        }

        var totalPlaytime = TimeSpan.FromTicks(dayTotals.Sum(d => d.Total.Ticks));
        var averagePerDay = TimeSpan.FromTicks(totalPlaytime.Ticks / _selectedDates.Count);

        TotalPlaytimeFormatted = FormatDuration(totalPlaytime);
        AveragePerDayFormatted = FormatDuration(averagePerDay);
        DaysPlayedSummary = Loc.Instance.Format("Calendar_CountOfTotalFormat", daysWithPlay, _selectedDates.Count);

        var orderedGames = perGameTotals.OrderByDescending(kv => kv.Value).ToList();
        TopGameSummary = orderedGames.Count > 0
            ? Loc.Instance.Format("Calendar_TopGameSummaryFormat", GameName(games, orderedGames[0].Key), FormatDuration(orderedGames[0].Value))
            : Loc.Instance["Calendar_TopGameSummaryEmpty"];

        var maxDayTicks = dayTotals.Count > 0 ? dayTotals.Max(d => d.Total.Ticks) : 0;
        DayBars.Clear();
        foreach (var (date, total) in dayTotals)
            DayBars.Add(new DayBarViewModel(date, date.ToString("d MMM", Loc.Instance.Culture), total, maxDayTicks));

        TopGamesInPeriod.Clear();
        for (var i = 0; i < Math.Min(TopGamesShownInPeriod, orderedGames.Count); i++)
        {
            var (gameId, duration) = orderedGames[i];
            TopGamesInPeriod.Add(new GameDistributionViewModel(i + 1, MedalColors[i], GameName(games, gameId), duration));
        }
        OtherGamesCount = Math.Max(0, orderedGames.Count - TopGamesShownInPeriod);

        FinishedGamesInPeriod.Clear();
        foreach (var finishedGame in finishedGames.OrderBy(z => z.EndedAtLocal))
            FinishedGamesInPeriod.Add(finishedGame);
        RaisePropertyChanged(nameof(HasFinishedGames));

        RecomputeMemories(_selectedDates);
    }

    private void RecomputeMonthSelectionStats()
    {
        HasSelection = _selectedMonths.Count > 0;
        if (!HasSelection)
        {
            DayBars.Clear();
            TopGamesInPeriod.Clear();
            OtherGamesCount = 0;
            FinishedGamesInPeriod.Clear();
            RaisePropertyChanged(nameof(HasFinishedGames));
            RecomputeMemories(Array.Empty<DateTime>());
            return;
        }

        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        var perGameTotals = new Dictionary<Guid, TimeSpan>();
        var monthTotals = new List<(DateTime MonthStart, TimeSpan Total)>();
        var monthsWithPlay = 0;
        var finishedGames = new List<FinishedGameViewModel>();

        foreach (var monthStart in _selectedMonths.OrderBy(m => m))
        {
            var (total, perGame) = ComputeMonthTotals(monthStart);
            monthTotals.Add((monthStart, total));
            if (total > TimeSpan.Zero)
                monthsWithPlay++;

            foreach (var (gameId, duration) in perGame)
                perGameTotals[gameId] = perGameTotals.GetValueOrDefault(gameId) + duration;

            var (monthStartUtc, monthEndUtc) = MonthBoundsUtc(monthStart);
            finishedGames.AddRange(_campaignRepository.GetCompletedBetween(monthStartUtc, monthEndUtc)
                .Select(r => new FinishedGameViewModel(GameName(games, r.GameId), r.EndedAt!.Value)));
        }

        var totalPlaytime = TimeSpan.FromTicks(monthTotals.Sum(m => m.Total.Ticks));
        var averagePerMonth = TimeSpan.FromTicks(totalPlaytime.Ticks / _selectedMonths.Count);

        TotalPlaytimeFormatted = FormatDuration(totalPlaytime);
        AveragePerDayFormatted = FormatDuration(averagePerMonth);
        DaysPlayedSummary = Loc.Instance.Format("Calendar_CountOfTotalFormat", monthsWithPlay, _selectedMonths.Count);

        var orderedGames = perGameTotals.OrderByDescending(kv => kv.Value).ToList();
        TopGameSummary = orderedGames.Count > 0
            ? Loc.Instance.Format("Calendar_TopGameSummaryFormat", GameName(games, orderedGames[0].Key), FormatDuration(orderedGames[0].Value))
            : Loc.Instance["Calendar_TopGameSummaryEmpty"];

        var maxMonthTicks = monthTotals.Count > 0 ? monthTotals.Max(m => m.Total.Ticks) : 0;
        DayBars.Clear();
        foreach (var (monthStart, total) in monthTotals)
            DayBars.Add(new DayBarViewModel(monthStart, CapitalizedMonth(monthStart, "MMM"), total, maxMonthTicks));

        TopGamesInPeriod.Clear();
        for (var i = 0; i < Math.Min(TopGamesShownInPeriod, orderedGames.Count); i++)
        {
            var (gameId, duration) = orderedGames[i];
            TopGamesInPeriod.Add(new GameDistributionViewModel(i + 1, MedalColors[i], GameName(games, gameId), duration));
        }
        OtherGamesCount = Math.Max(0, orderedGames.Count - TopGamesShownInPeriod);

        FinishedGamesInPeriod.Clear();
        foreach (var finishedGame in finishedGames.OrderBy(z => z.EndedAtLocal))
            FinishedGamesInPeriod.Add(finishedGame);
        RaisePropertyChanged(nameof(HasFinishedGames));

        RecomputeMemories(_selectedMonths.SelectMany(DaysInMonth));
    }

    /// <summary>
    /// Recarrega as screenshots tiradas nos dias dados -- chamado tanto
    /// pela seleção de dias (visão Mês, um dia por seleção) quanto pela
    /// seleção de meses (visão Ano, todos os dias de cada mês
    /// selecionado). Screenshot.TakenAt é gravado em hora local (ver
    /// GameScreenshotService), diferente de sessão/campanha (UTC) -- por
    /// isso a comparação aqui é direta por data local, sem os bounds UTC
    /// usados no resto da classe (DayBoundsUtc/MonthBoundsUtc). A
    /// ordenação/agrupamento de exibição fica por conta de
    /// ApplyMemoriesSort, chamada no final daqui.
    /// </summary>
    private void RecomputeMemories(IEnumerable<DateTime> days)
    {
        var daySet = new HashSet<DateTime>(days.Select(d => d.Date));

        _allMemoriesInPeriod = daySet.Count == 0
            ? new List<MemoryScreenshotViewModel>()
            : BuildMemoriesForDays(daySet);

        ApplyMemoriesSort();
    }

    private List<MemoryScreenshotViewModel> BuildMemoriesForDays(HashSet<DateTime> daySet)
    {
        var games = _gameRepository.GetAll().ToDictionary(g => g.Id);
        return _screenshotRepository.GetAll()
            .Where(s => daySet.Contains(s.TakenAt.Date))
            .Select(s =>
            {
                var memory = new MemoryScreenshotViewModel(s, GameName(games, s.GameId));
                _tagCatalog.ApplyTo(memory.ScreenshotId, memory.Tags);
                memory.SelectionChanged += (_, _) => RaiseMemorySelectionChanged();
                memory.FavoriteToggleRequested += (_, _) => ToggleMemoryFavorite(memory);
                return memory;
            })
            .ToList();
    }

    /// <summary>
    /// Distribui _allMemoriesInPeriod entre MemoriesInPeriod (agrupada por
    /// jogo, ordem alfabética) ou MemoriesByDayInPeriod (agrupada por dia,
    /// sem nome do jogo, mais antiga/recente primeiro) conforme
    /// SelectedMemoriesSortOption -- chamada tanto quando a seleção de
    /// dias/meses muda (RecomputeMemories) quanto quando só a ordenação
    /// muda (sem reconsultar o banco).
    /// </summary>
    private void ApplyMemoriesSort(bool closeViewer = true)
    {
        // Fecha o visualizador quando o período muda: os
        // MemoryScreenshotViewModel podem ter sido reconstruídos do zero
        // (RecomputeMemories), então uma instância aberta ficaria "órfã".
        // Mudança só de filtro/tags (closeViewer=false) mantém as mesmas
        // instâncias: o visualizador só fecha se a foto aberta saiu do filtro.
        if (closeViewer)
            SelectedMemory = null;

        MemoriesInPeriod.Clear();
        MemoriesByDayInPeriod.Clear();

        var visible = _allMemoriesInPeriod.Where(PassesTagFilter).ToList();

        if (IsMemoriesGroupedView)
        {
            var groups = visible
                .GroupBy(s => s.GameName)
                .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new GameMemoryGroupViewModel(g.Key, g.OrderByDescending(s => s.TakenAtUtc).ToList()));

            foreach (var group in groups)
                MemoriesInPeriod.Add(group);
        }
        else
        {
            var ascending = SelectedMemoriesSortOption.Value == CalendarMemoriesSortOption.OldestFirst;

            var dayGroups = visible
                .GroupBy(s => s.TakenAtUtc.Date)
                .Select(g => new CalendarMemoryDayGroupViewModel(
                    g.Key,
                    FormatMemoriesDayLabel(g.Key),
                    (ascending ? g.OrderBy(s => s.TakenAtUtc) : g.OrderByDescending(s => s.TakenAtUtc)).ToList()));
            dayGroups = ascending ? dayGroups.OrderBy(g => g.Day) : dayGroups.OrderByDescending(g => g.Day);

            foreach (var group in dayGroups)
                MemoriesByDayInPeriod.Add(group);
        }

        if (!closeViewer && SelectedMemory is not null && FlatMemoryIndexOf(SelectedMemory) < 0)
            SelectedMemory = null;

        RaisePropertyChanged(nameof(HasMemoriesInPeriod));
        RaisePropertyChanged(nameof(MemoriesTitle));
        RaisePropertyChanged(nameof(HasMemorySelection));
    }

    /// <summary>Todos os dias (calendário local) dentro do mês que começa em monthStart -- usado pra juntar as screenshots de todos os meses selecionados na visão Ano.</summary>
    private static IEnumerable<DateTime> DaysInMonth(DateTime monthStart)
    {
        var start = FirstDayOfMonth(monthStart);
        var daysInMonth = DateTime.DaysInMonth(start.Year, start.Month);
        for (var i = 0; i < daysInMonth; i++)
            yield return start.AddDays(i);
    }

    private int FlatMemoryIndexOf(MemoryScreenshotViewModel screenshot)
    {
        var flat = FlatMemories;
        for (var i = 0; i < flat.Count; i++)
        {
            if (ReferenceEquals(flat[i], screenshot))
                return i;
        }
        return -1;
    }

    private void NavigateMemory(int direction)
    {
        if (SelectedMemory is null)
            return;

        var flat = FlatMemories;
        var index = FlatMemoryIndexOf(SelectedMemory);
        var newIndex = index + direction;
        if (index >= 0 && newIndex >= 0 && newIndex < flat.Count)
            SelectedMemory = flat[newIndex];
    }

    /// <summary>Persiste a legenda (ou remove, se null/vazio) e atualiza a miniatura no lugar -- mesma ideia de MemoriesViewModel.SetCaption.</summary>
    public void SetMemoryCaption(MemoryScreenshotViewModel screenshot, string? caption)
    {
        _screenshotRepository.SetCaption(screenshot.ScreenshotId, caption);
        screenshot.Caption = caption;
    }

    private static (DateTime Start, DateTime End) MonthBoundsUtc(DateTime monthStart)
    {
        var start = FirstDayOfMonth(monthStart);
        return (start.ToUniversalTime(), start.AddMonths(1).ToUniversalTime());
    }

    private static string GameName(IReadOnlyDictionary<Guid, Game> games, Guid gameId) =>
        games.TryGetValue(gameId, out var game) ? game.Name : Loc.Instance["Calendar_RemovedGame"];

    internal static string FormatDuration(TimeSpan duration) => duration.TotalHours >= 1
        ? $"{(int)duration.TotalHours}h {duration.Minutes:00}m"
        : $"{duration.Minutes}m";

    /// <summary>Cabeçalho de um grupo por dia em "Lembranças" ("Dia 15 de Agosto" / "August 15") -- sem ano de propósito, é só um separador dentro do período já selecionado.</summary>
    private static string FormatMemoriesDayLabel(DateTime day) =>
        Loc.Instance.Format("Calendar_MemoriesDayLabelFormat", day.Day, CapitalizedMonth(day));

    /// <summary>Nome do mês, no idioma da UI, com a primeira letra maiúscula (ToString("MMMM"/"MMM") vem todo em minúsculas).</summary>
    internal static string CapitalizedMonth(DateTime date, string format = "MMMM")
    {
        var culture = Loc.Instance.Culture;
        var text = date.ToString(format, culture);
        return text.Length == 0 ? text : char.ToUpper(text[0], culture) + text[1..];
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var offset = ((int)date.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        return date.AddDays(-offset).Date;
    }

    private static DateTime EndOfWeek(DateTime date)
    {
        var offset = ((int)DayOfWeek.Sunday - (int)date.DayOfWeek + 7) % 7;
        return date.AddDays(offset).Date;
    }
}

/// <summary>
/// Um dia na grade do calendário — pode ser de fora do mês exibido
/// (preenchimento de semana). Precisa ser observável porque IsSelected
/// muda em resposta a clique sem precisar reconstruir a grade inteira.
/// </summary>
public class CalendarDayViewModel : ObservableObject
{
    public CalendarDayViewModel(
        DateTime date, bool isInCurrentMonth, bool isToday, bool isFuture, bool isSelected,
        IReadOnlyList<DailyEntryViewModel> allGames, int gamesShownPerDay,
        IReadOnlyList<string> startedCampaignGames, IReadOnlyList<string> completedCampaignGames)
    {
        Date = date;
        IsInCurrentMonth = isInCurrentMonth;
        IsToday = isToday;
        IsFuture = isFuture;
        _isSelected = isSelected;
        var dayTotal = TimeSpan.FromTicks(allGames.Sum(g => g.Duration.Ticks));
        HeatLevel = dayTotal >= TimeSpan.FromHours(3) ? 3 : dayTotal >= TimeSpan.FromHours(1.5) ? 2 : dayTotal > TimeSpan.Zero ? 1 : 0;
        TopGames = allGames.Take(gamesShownPerDay).ToList();
        OverflowCount = Math.Max(0, allGames.Count - gamesShownPerDay);
        StartedCampaignGames = startedCampaignGames;
        CompletedCampaignGames = completedCampaignGames;

        // Tooltip com a lista completa (não só o top N mostrado no card) e
        // as campanhas iniciadas/concluídas naquele dia — null quando não
        // há nada a mostrar, pra não aparecer um balão vazio.
        var tooltipLines = allGames.Select(g => $"{g.GameName} — {g.DurationFormatted}")
            .Concat(startedCampaignGames.Select(name => Loc.Instance.Format("Calendar_CampaignStartedTooltipFormat", name)))
            .Concat(completedCampaignGames.Select(name => Loc.Instance.Format("Calendar_CampaignCompletedTooltipFormat", name)))
            .ToList();
        TooltipText = tooltipLines.Count > 0 ? string.Join(Environment.NewLine, tooltipLines) : null;
    }

    public DateTime Date { get; }
    public int DayNumber => Date.Day;
    public bool IsInCurrentMonth { get; }
    public bool IsToday { get; }
    public bool IsFuture { get; }

    /// <summary>Intensidade do mapa de calor do dia: 0 sem jogo, 1 até 1h30, 2 até 3h, 3 a partir de 3h (fundo azul mais intenso).</summary>
    public int HeatLevel { get; }

    /// <summary>Dias fora do mês atual ou ainda no futuro ficam visualmente esmaecidos.</summary>
    public bool IsDimmed => IsFuture || !IsInCurrentMonth;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public IReadOnlyList<DailyEntryViewModel> TopGames { get; }
    public int OverflowCount { get; }
    public bool HasOverflow => OverflowCount > 0;
    public string OverflowText => OverflowCount == 1
        ? Loc.Instance["Calendar_OverflowOneFormat"]
        : Loc.Instance.Format("Calendar_OverflowManyFormat", OverflowCount);

    /// <summary>Jogos cuja campanha começou nesse dia — marcado no card com 🚩.</summary>
    public IReadOnlyList<string> StartedCampaignGames { get; }
    public bool HasStartedCampaigns => StartedCampaignGames.Count > 0;

    /// <summary>Jogos cuja campanha foi concluída (zerada) nesse dia — marcado no card com 🏆.</summary>
    public IReadOnlyList<string> CompletedCampaignGames { get; }
    public bool HasCompletedCampaigns => CompletedCampaignGames.Count > 0;

    public string? TooltipText { get; }
}

public class DailyEntryViewModel
{
    public DailyEntryViewModel(string gameName, TimeSpan duration)
    {
        GameName = gameName;
        Duration = duration;
    }

    public string GameName { get; }
    public TimeSpan Duration { get; }
    public string DurationFormatted => CalendarViewModel.FormatDuration(Duration);
}

/// <summary>Uma barra na lista "tempo jogado por dia/mês" do período selecionado.</summary>
public class DayBarViewModel
{
    public DayBarViewModel(DateTime date, string label, TimeSpan duration, long maxDurationTicks)
    {
        Date = date;
        Label = label;
        Duration = duration;
        BarRatio = maxDurationTicks > 0 ? (double)duration.Ticks / maxDurationTicks : 0;
    }

    public DateTime Date { get; }

    /// <summary>Número do dia (visão Mês) ou abreviação do mês (visão Ano).</summary>
    public string Label { get; }
    public TimeSpan Duration { get; }

    /// <summary>0 a 1 — proporção em relação à maior barra (dia ou mês) do período.</summary>
    public double BarRatio { get; }

    public string DurationFormatted => CalendarViewModel.FormatDuration(Duration);
}

/// <summary>Um item no ranking "jogos mais jogados" (do período selecionado ou do ano inteiro).</summary>
public class GameDistributionViewModel
{
    public GameDistributionViewModel(int rank, string medalColor, string gameName, TimeSpan duration)
    {
        Rank = rank;
        MedalColor = medalColor;
        GameName = gameName;
        Duration = duration;
    }

    public int Rank { get; }
    public string MedalColor { get; }
    public string GameName { get; }
    public TimeSpan Duration { get; }
    public string DurationFormatted => CalendarViewModel.FormatDuration(Duration);
}

/// <summary>Um jogo zerado (campanha concluída) dentro do período — usado no ranking "Jogos zerados".</summary>
public class FinishedGameViewModel
{
    public FinishedGameViewModel(string gameName, DateTime endedAtUtc)
    {
        GameName = gameName;
        EndedAtLocal = endedAtUtc.ToLocalTime();
    }

    public string GameName { get; }
    public DateTime EndedAtLocal { get; }
    public string EndedAtFormatted => EndedAtLocal.ToString("dd/MM/yyyy");
}

/// <summary>
/// Um bloco de mês na visão Ano — clicável pra selecionar (mesma técnica
/// de clique/Ctrl/Shift dos dias na visão Mês), com o total jogado e o
/// jogo mais jogado daquele mês.
/// </summary>
public class MonthTileViewModel : ObservableObject
{
    public MonthTileViewModel(
        DateTime monthStart, TimeSpan totalPlaytime, string? topGameName,
        bool isCurrentMonth, bool isFuture, bool isSelected, double barRatio = 0)
    {
        MonthStart = monthStart;
        MonthLabel = CalendarViewModel.CapitalizedMonth(monthStart);
        TotalPlaytime = totalPlaytime;
        TopGameName = topGameName;
        _barRatio = barRatio;
        IsCurrentMonth = isCurrentMonth;
        IsFuture = isFuture;
        _isSelected = isSelected;
    }

    public DateTime MonthStart { get; }
    public string MonthLabel { get; }
    public TimeSpan TotalPlaytime { get; }
    public bool HasPlaytime => TotalPlaytime > TimeSpan.Zero;
    public string TotalPlaytimeFormatted => CalendarViewModel.FormatDuration(TotalPlaytime);
    public string? TopGameName { get; }

    /// <summary>Total do mês em relação ao mês mais jogado do ano (0 a 1) -- largura da barrinha na base do bloco.</summary>
    private double _barRatio;
    public double BarRatio
    {
        get => _barRatio;
        set => SetField(ref _barRatio, value);
    }
    public bool IsCurrentMonth { get; }
    public bool IsFuture { get; }

    private int _finishedCount;
    /// <summary>Quantos jogos foram zerados neste mês -- vira o selo "🏆 N" do bloco.</summary>
    public int FinishedCount
    {
        get => _finishedCount;
        set
        {
            SetField(ref _finishedCount, value);
            RaisePropertyChanged(nameof(HasFinished));
        }
    }
    public bool HasFinished => _finishedCount > 0;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }
}
