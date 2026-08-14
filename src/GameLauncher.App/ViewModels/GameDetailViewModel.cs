using System.Globalization;
using System.IO;
using GameLauncher.App.Infrastructure;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;
using CorePlatform = GameLauncher.Core.Entities.Platform;

namespace GameLauncher.App.ViewModels;

/// <summary>Em que ponto o jogador está na campanha do jogo — controla o texto/ação do botão na página de detalhes.</summary>
public enum CampaignState
{
    /// <summary>Nunca começou (ou nunca chegou a ser marcada) — botão oferece "Começo de Campanha".</summary>
    NotStarted,

    /// <summary>Começou e ainda não foi marcada como concluída — botão oferece "Concluir Campanha".</summary>
    InProgress,

    /// <summary>Já foi concluída — botão oferece resetar pra jogar (e zerar) de novo.</summary>
    Completed,
}

/// <summary>
/// Estado da "página do jogo" (aberta ao clicar num card da biblioteca):
/// descrição (Steam, carregada de forma assíncrona), miniaturas das
/// screenshots já capturadas, o progresso de campanha, e os atalhos pra
/// jogar/remover/voltar.
/// </summary>
public class GameDetailViewModel : ObservableObject
{
    // Recuo de parágrafo aplicado no início da descrição: três espaços
    // "em" ( ), mais largos que um espaço normal, pra ficar visível.
    private const string ParagraphIndent = "   ";

    /// <summary>
    /// A descrição cacheada só é reaproveitada por até 1 dia -- depois
    /// disso a página busca de novo sozinha (silenciosamente) na próxima
    /// vez que for aberta. Equilíbrio entre "não bater na Steam toda vez
    /// que o app abre" e "eventualmente se auto-corrigir" (ex.: um jogo
    /// ganhou tradução nova, ou a resposta anterior veio incompleta).
    /// </summary>
    private static readonly TimeSpan DescriptionCacheLifetime = TimeSpan.FromDays(1);

    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly ICampaignRepository _campaignRepository;
    private readonly IGameRepository _gameRepository;
    private readonly ISteamDescriptionService _descriptionService;

    /// <summary>Campanha em andamento (EndedAt nulo) do jogo, ou a última concluída — nulo se nunca começou nenhuma.</summary>
    private CampaignRun? _currentCampaign;

    /// <summary>
    /// Disparado depois de qualquer mudança no estado da campanha (começo,
    /// conclusão ou reset) — o Calendário escuta isso (via MainViewModel)
    /// pra recarregar os marcadores de dia/mês, já que ele não sabe nada
    /// sobre esta página por design (ver ShellViewModel).
    /// </summary>
    public event EventHandler? CampaignChanged;

    public GameViewModel Game { get; }

    public RelayCommand LaunchCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand BackCommand { get; }
    public RelayCommand RefreshDescriptionCommand { get; }

    public IReadOnlyList<ScreenshotThumbnailViewModel> Screenshots { get; }
    public bool HasScreenshots => Screenshots.Count > 0;

    private string? _description;
    public string? Description
    {
        get => _description;
        private set
        {
            SetField(ref _description, value);
            RaisePropertyChanged(nameof(HasDescription));
        }
    }

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    private bool _isRefreshingDescription;
    public bool IsRefreshingDescription
    {
        get => _isRefreshingDescription;
        private set => SetField(ref _isRefreshingDescription, value);
    }

    private CampaignState _campaignState;
    public CampaignState CampaignState
    {
        get => _campaignState;
        private set
        {
            SetField(ref _campaignState, value);
            RaisePropertyChanged(nameof(CampaignButtonText));
            RaisePropertyChanged(nameof(HasCampaignDates));
            RaisePropertyChanged(nameof(IsCampaignCompleted));
        }
    }

    public string CampaignButtonText => CampaignState switch
    {
        CampaignState.InProgress => "Concluir Campanha",
        CampaignState.Completed => "Campanha Concluída! - Resetar?",
        _ => "Começo de Campanha",
    };

    /// <summary>Mostra o bloco de datas (início/fim) sempre que já existe alguma campanha registrada, em andamento ou não.</summary>
    public bool HasCampaignDates => CampaignState != CampaignState.NotStarted;
    public bool IsCampaignCompleted => CampaignState == CampaignState.Completed;

    private string _campaignStartedAtFormatted = string.Empty;
    public string CampaignStartedAtFormatted
    {
        get => _campaignStartedAtFormatted;
        private set => SetField(ref _campaignStartedAtFormatted, value);
    }

    private string _campaignEndedAtFormatted = string.Empty;
    public string CampaignEndedAtFormatted
    {
        get => _campaignEndedAtFormatted;
        private set => SetField(ref _campaignEndedAtFormatted, value);
    }

    private string _campaignPlaytimeFormatted = string.Empty;
    public string CampaignPlaytimeFormatted
    {
        get => _campaignPlaytimeFormatted;
        private set => SetField(ref _campaignPlaytimeFormatted, value);
    }

    public GameDetailViewModel(
        GameViewModel game,
        IScreenshotRepository screenshotRepository,
        ISteamDescriptionService descriptionService,
        ICampaignRepository campaignRepository,
        IGameRepository gameRepository,
        Action launch,
        Action remove,
        Action back)
    {
        Game = game;
        _campaignRepository = campaignRepository;
        _gameRepository = gameRepository;
        _descriptionService = descriptionService;

        // Se o arquivo foi apagado manualmente do disco depois de
        // capturado, o registro no banco fica órfão — filtra da lista (a
        // miniatura simplesmente não aparece mais) e já aproveita pra
        // limpar o registro, pra não ficar checando ele pra sempre.
        var allScreenshots = screenshotRepository.GetByGame(game.Game.Id);
        var existingScreenshots = new List<Screenshot>();
        foreach (var screenshot in allScreenshots)
        {
            if (File.Exists(screenshot.FilePath))
                existingScreenshots.Add(screenshot);
            else
                screenshotRepository.Delete(screenshot.Id);
        }

        Screenshots = existingScreenshots
            .Select(s => new ScreenshotThumbnailViewModel(s.FilePath))
            .ToList();

        LaunchCommand = new RelayCommand(launch);
        RemoveCommand = new RelayCommand(remove);
        BackCommand = new RelayCommand(back);
        RefreshDescriptionCommand = new RelayCommand(() => _ = FetchAndSaveDescriptionAsync());

        // Cacheada localmente desde a primeira busca (ver
        // Game.DescriptionFetchedAt): se já foi buscada há menos de 1 dia
        // (mesmo que o resultado tenha sido "nada encontrado"), usa o
        // valor salvo sem bater na Steam de novo. Passado esse prazo,
        // busca de novo sozinha (silenciosa) -- o usuário não precisa
        // lembrar de clicar em "Atualizar" pra eventualmente pegar uma
        // tradução nova ou corrigir uma resposta ruim de antes.
        var isCacheFresh = game.Game.DescriptionFetchedAt is { } fetchedAt
            && DateTime.UtcNow - fetchedAt < DescriptionCacheLifetime;

        if (isCacheFresh)
            Description = FormatForDisplay(game.Game.Description);
        else
            _ = FetchAndSaveDescriptionAsync();

        LoadCampaignState();
    }

    /// <summary>Busca a descrição na Steam, salva no banco (mesmo se não achar nada — isso também é cacheado) e atualiza a exibição.</summary>
    private async Task FetchAndSaveDescriptionAsync()
    {
        IsRefreshingDescription = true;
        try
        {
            var descriptionTask = Game.Game.Platform == CorePlatform.Steam
                ? _descriptionService.GetDescriptionAsync(Game.Game.PlatformGameId)
                : _descriptionService.SearchDescriptionByNameAsync(Game.Game.Name);
            var description = await descriptionTask;

            var fetchedAt = DateTime.UtcNow;
            Game.Game.Description = description;
            Game.Game.DescriptionFetchedAt = fetchedAt;
            _gameRepository.SaveDescription(Game.Game.Id, description, fetchedAt);

            Description = FormatForDisplay(description);
        }
        finally
        {
            IsRefreshingDescription = false;
        }
    }

    // TextBlock preserva espaços quando o texto vem de binding (só o XAML
    // literal é que é aparado), então dá pra simular um recuo de parágrafo
    // assim, sem precisar de FlowDocument.
    private static string? FormatForDisplay(string? description) =>
        string.IsNullOrWhiteSpace(description) ? description : ParagraphIndent + description;

    private void LoadCampaignState()
    {
        var active = _campaignRepository.GetActiveByGame(Game.Game.Id);
        _currentCampaign = active ?? _campaignRepository.GetByGame(Game.Game.Id).FirstOrDefault(r => r.IsCompleted);

        CampaignState = active is not null
            ? CampaignState.InProgress
            : _currentCampaign is not null
                ? CampaignState.Completed
                : CampaignState.NotStarted;

        CampaignStartedAtFormatted = _currentCampaign is not null ? FormatDate(_currentCampaign.StartedAt) : string.Empty;
        CampaignEndedAtFormatted = _currentCampaign?.EndedAt is { } endedAt ? FormatDate(endedAt) : string.Empty;
        CampaignPlaytimeFormatted = _currentCampaign?.CampaignPlaytime is { } duration ? CalendarViewModel.FormatDuration(duration) : string.Empty;
    }

    private static string FormatDate(DateTime utcDate) => utcDate.ToLocalTime().ToString("dd 'de' MMMM 'de' yyyy", PtBr);

    /// <summary>Registra o início de uma nova campanha, guardando o tempo total já jogado até agora como ponto de partida.</summary>
    public void StartCampaign()
    {
        var run = new CampaignRun { GameId = Game.Game.Id, PlaytimeAtStart = Game.TotalPlaytime };
        _campaignRepository.Add(run);
        LoadCampaignState();
        CampaignChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Marca a campanha em andamento como concluída — a confirmação com o
    /// usuário é responsabilidade da UI (code-behind), antes de chamar
    /// este método.
    /// </summary>
    public void CompleteCampaign()
    {
        if (_currentCampaign is not { IsCompleted: false } run)
            return;

        run.EndedAt = DateTime.UtcNow;
        run.PlaytimeAtEnd = Game.TotalPlaytime;
        _campaignRepository.Update(run);
        LoadCampaignState();
        CampaignChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// "Reseta" a contagem pra permitir uma nova campanha — diferente do
    /// que se poderia imaginar, a campanha concluída anterior NÃO fica
    /// guardada: TODO o histórico de campanhas desse jogo é apagado (não só
    /// a mais recente — senão uma campanha antiga, de antes de um reset já
    /// ter acontecido, ficaria órfã no banco pra sempre), então deixa de
    /// contar nas estatísticas de "jogos zerados" e some dos marcadores
    /// 🚩/🏆 do calendário. A confirmação com o usuário é responsabilidade
    /// da UI (code-behind), antes de chamar este método.
    /// </summary>
    public void ResetCampaign()
    {
        _campaignRepository.DeleteByGame(Game.Game.Id);
        _currentCampaign = null;
        CampaignState = CampaignState.NotStarted;
        CampaignStartedAtFormatted = string.Empty;
        CampaignEndedAtFormatted = string.Empty;
        CampaignPlaytimeFormatted = string.Empty;
        CampaignChanged?.Invoke(this, EventArgs.Empty);
    }
}
