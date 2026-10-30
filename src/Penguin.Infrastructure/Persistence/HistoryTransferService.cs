using System.Text.Json;
using System.Text.Json.Serialization;
using Penguin.Core.Entities;
using Penguin.Core.Interfaces;

namespace Penguin.Infrastructure.Persistence;

/// <summary>
/// Exporta/importa o histórico (sessões, campanhas e marcações) como JSON. O <see cref="Game.Id"/> é gerado
/// por máquina, então o arquivo identifica cada jogo por plataforma + id da plataforma (jogos manuais, cujo
/// "id" é o caminho do .exe e muda de máquina pra máquina, pelo nome). Importar é uma junção: nunca apaga
/// nada, e sessões/campanhas iguais (mesmo jogo, início e fim) não são duplicadas.
/// </summary>
public class HistoryTransferService : IHistoryTransferService
{
    private const string AppName = "Penguin";
    private const int CurrentFormatVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly IGameRepository _gameRepository;
    private readonly ISessionRepository _sessionRepository;
    private readonly ICampaignRepository _campaignRepository;

    public HistoryTransferService(IGameRepository gameRepository, ISessionRepository sessionRepository, ICampaignRepository campaignRepository)
    {
        _gameRepository = gameRepository;
        _sessionRepository = sessionRepository;
        _campaignRepository = campaignRepository;
    }

    public HistoryExportResult Export(string filePath)
    {
        var entries = new List<GameEntry>();
        var sessionCount = 0;
        var campaignCount = 0;

        foreach (var game in _gameRepository.GetAll())
        {
            // Só sessões encerradas: uma em andamento ainda não tem fim e é gravada quando o jogo fechar.
            var sessions = _sessionRepository.GetByGame(game.Id)
                .Where(s => s.EndedAt is not null)
                .OrderBy(s => s.StartedAt)
                .Select(s => new SessionEntry(s.StartedAt.ToUniversalTime(), s.EndedAt!.Value.ToUniversalTime()))
                .ToList();

            var campaigns = _campaignRepository.GetByGame(game.Id)
                .OrderBy(c => c.StartedAt)
                .Select(c => new CampaignEntry(
                    c.StartedAt.ToUniversalTime(), c.EndedAt?.ToUniversalTime(), c.PlaytimeAtStart.Ticks, c.PlaytimeAtEnd?.Ticks))
                .ToList();

            var hasMarks = game.IsHidden || game.IsFavorite || game.Status != GameStatus.None;
            if (sessions.Count == 0 && campaigns.Count == 0 && !hasMarks)
                continue;

            entries.Add(new GameEntry
            {
                Platform = game.Platform.ToString(),
                PlatformGameId = game.Platform == Platform.Manual ? null : game.PlatformGameId,
                Name = game.Name,
                Hidden = game.IsHidden,
                Favorite = game.IsFavorite,
                Status = game.Status == GameStatus.None ? null : game.Status.ToString(),
                Sessions = sessions,
                Campaigns = campaigns,
            });
            sessionCount += sessions.Count;
            campaignCount += campaigns.Count;
        }

        var file = new HistoryFile
        {
            App = AppName,
            FormatVersion = CurrentFormatVersion,
            ExportedAt = DateTime.UtcNow,
            Games = entries,
        };

        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        File.WriteAllText(filePath, JsonSerializer.Serialize(file, JsonOptions));
        return new HistoryExportResult(entries.Count, sessionCount, campaignCount);
    }

    public HistoryImportResult Import(string filePath)
    {
        var file = ReadFile(filePath);

        var library = _gameRepository.GetAll();
        var byPlatformId = new Dictionary<(Platform, string), Game>();
        var manualByName = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in library)
        {
            if (game.Platform == Platform.Manual)
                manualByName.TryAdd(game.Name, game);
            else
                byPlatformId.TryAdd((game.Platform, game.PlatformGameId), game);
        }

        var matched = 0;
        var notFound = new List<string>();
        var sessionsAdded = 0;
        var sessionsSkipped = 0;
        var campaignsAdded = 0;
        var campaignsSkipped = 0;

        foreach (var entry in file.Games!)
        {
            var game = FindGame(entry, byPlatformId, manualByName);
            if (game is null)
            {
                notFound.Add(entry.Name ?? "?");
                continue;
            }

            matched++;
            ApplyMarks(game, entry);

            var existingSessions = _sessionRepository.GetByGame(game.Id)
                .Where(s => s.EndedAt is not null)
                .Select(s => (s.StartedAt.ToUniversalTime().Ticks, s.EndedAt!.Value.ToUniversalTime().Ticks))
                .ToHashSet();
            foreach (var session in entry.Sessions ?? new List<SessionEntry>())
            {
                var start = session.Start.ToUniversalTime();
                var end = session.End.ToUniversalTime();
                if (end < start || !existingSessions.Add((start.Ticks, end.Ticks)))
                {
                    sessionsSkipped++;
                    continue;
                }

                _sessionRepository.Add(new GameSession { GameId = game.Id, StartedAt = start, EndedAt = end });
                sessionsAdded++;
            }

            var existingCampaigns = _campaignRepository.GetByGame(game.Id);
            var campaignKeys = existingCampaigns
                .Select(c => (c.StartedAt.ToUniversalTime().Ticks, c.EndedAt?.ToUniversalTime().Ticks))
                .ToHashSet();
            var hasActiveCampaign = existingCampaigns.Any(c => !c.IsCompleted);
            foreach (var campaign in entry.Campaigns ?? new List<CampaignEntry>())
            {
                var start = campaign.Start.ToUniversalTime();
                var end = campaign.End?.ToUniversalTime();
                var isDuplicate = !campaignKeys.Add((start.Ticks, end?.Ticks));
                // Só uma campanha em andamento por jogo: se já há uma aqui, a do arquivo não entra.
                var conflictsWithActive = end is null && hasActiveCampaign;
                if (isDuplicate || conflictsWithActive)
                {
                    campaignsSkipped++;
                    continue;
                }

                _campaignRepository.Add(new CampaignRun
                {
                    GameId = game.Id,
                    StartedAt = start,
                    EndedAt = end,
                    PlaytimeAtStart = TimeSpan.FromTicks(campaign.PlaytimeAtStartTicks),
                    PlaytimeAtEnd = campaign.PlaytimeAtEndTicks is { } endTicks ? TimeSpan.FromTicks(endTicks) : null,
                });
                if (end is null)
                    hasActiveCampaign = true;
                campaignsAdded++;
            }
        }

        return new HistoryImportResult(matched, notFound, sessionsAdded, sessionsSkipped, campaignsAdded, campaignsSkipped);
    }

    private static HistoryFile ReadFile(string filePath)
    {
        HistoryFile? file;
        try
        {
            file = JsonSerializer.Deserialize<HistoryFile>(File.ReadAllText(filePath), JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("O arquivo não é um histórico do Penguin válido.", ex);
        }

        if (file is null || file.App != AppName || file.Games is null)
            throw new InvalidDataException("O arquivo não é um histórico do Penguin válido.");

        if (file.FormatVersion > CurrentFormatVersion)
            throw new InvalidDataException("O arquivo foi gerado por uma versão mais nova do Penguin.");

        return file;
    }

    private static Game? FindGame(GameEntry entry, Dictionary<(Platform, string), Game> byPlatformId, Dictionary<string, Game> manualByName)
    {
        if (!Enum.TryParse<Platform>(entry.Platform, out var platform))
            return null;

        if (platform == Platform.Manual)
            return entry.Name is not null && manualByName.TryGetValue(entry.Name, out var manual) ? manual : null;

        return entry.PlatformGameId is not null && byPlatformId.TryGetValue((platform, entry.PlatformGameId), out var game) ? game : null;
    }

    /// <summary>Junta as marcações sem desfazer nada que o usuário já fez aqui: só liga oculto/favorito e só põe status se o jogo ainda não tem um.</summary>
    private void ApplyMarks(Game game, GameEntry entry)
    {
        if (entry.Hidden && !game.IsHidden)
            _gameRepository.SetHidden(game.Id, true);

        if (entry.Favorite && !game.IsFavorite)
            _gameRepository.SetFavorite(game.Id, true);

        if (game.Status == GameStatus.None && Enum.TryParse<GameStatus>(entry.Status, out var status) && status != GameStatus.None)
            _gameRepository.SetStatus(game.Id, status);
    }

    private sealed class HistoryFile
    {
        public string? App { get; set; }
        public int FormatVersion { get; set; }
        public DateTime ExportedAt { get; set; }
        public List<GameEntry>? Games { get; set; }
    }

    private sealed class GameEntry
    {
        public string? Platform { get; set; }
        public string? PlatformGameId { get; set; }
        public string? Name { get; set; }
        public bool Hidden { get; set; }
        public bool Favorite { get; set; }
        public string? Status { get; set; }
        public List<SessionEntry>? Sessions { get; set; }
        public List<CampaignEntry>? Campaigns { get; set; }
    }

    private sealed record SessionEntry(DateTime Start, DateTime End);

    private sealed record CampaignEntry(DateTime Start, DateTime? End, long PlaytimeAtStartTicks, long? PlaytimeAtEndTicks);
}
