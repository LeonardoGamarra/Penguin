using Penguin.Core.Entities;
using Penguin.Infrastructure.Persistence;
using Xunit;

namespace Penguin.Tests;

public class SessionRepositoryTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}.db");
    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        SqliteConnectionClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    private static void SqliteConnectionClearAllPools() =>
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

    /// <summary>
    /// Reproduz o bug de round-trip: uma sessão é inserida com StartedAt/EndedAt em
    /// UTC (como o resto do app faz), persistida como texto ISO-8601 ("O"), e lida de
    /// volta via SessionRepository.ReadSession (DateTime.Parse). Nesta máquina o fuso
    /// local é UTC-3, então se o Parse não preservar Kind=Utc, os ticks lidos de volta
    /// vêm deslocados 3h em relação aos ticks originais -- e GetPlaytimeByDay atribui a
    /// sessão ao dia errado perto da meia-noite local.
    /// </summary>
    [Fact]
    public void GetByGame_RoundTripsThroughSqlite_PreservesUtcInstant()
    {
        var repo = new SessionRepository(ConnectionString);
        DatabaseInitializer.Initialize(ConnectionString);
        SeedGame(repo: null, connectionString: ConnectionString, out var gameId);

        var startedAtUtc = new DateTime(2026, 8, 14, 3, 0, 0, DateTimeKind.Utc);
        var endedAtUtc = new DateTime(2026, 8, 14, 4, 0, 0, DateTimeKind.Utc);
        var session = new GameSession { GameId = gameId, StartedAt = startedAtUtc, EndedAt = endedAtUtc };
        repo.Add(session);

        var roundTripped = repo.GetByGame(gameId).Single();

        // Deve preservar Kind=Utc e os mesmos ticks -- não só "o mesmo instante depois
        // de reconvertido". Comparar só via ToUniversalTime() mascararia o bug, porque
        // reconverter um DateTime Kind=Local de volta pra UTC desfaz corretamente a
        // conversão que o Parse aplicou, mesmo que o valor armazenado esteja errado
        // (é exatamente esse valor "errado" que AggregateByDay usa na comparação crua
        // de Ticks).
        Assert.Equal(DateTimeKind.Utc, roundTripped.StartedAt.Kind);
        Assert.Equal(startedAtUtc.Ticks, roundTripped.StartedAt.Ticks);
        Assert.Equal(DateTimeKind.Utc, roundTripped.EndedAt!.Value.Kind);
        Assert.Equal(endedAtUtc.Ticks, roundTripped.EndedAt.Value.Ticks);
    }

    /// <summary>
    /// Teste de ponta a ponta do bug relatado, com uma sessão que cruza a meia-noite
    /// local (fuso local desta máquina = Brasília, UTC-3): a sessão roda de
    /// 2026-08-14T02:30Z a 2026-08-14T03:30Z, que em hora local é 23:30 do dia 13 até
    /// 00:30 do dia 14 -- ou seja, 30min devem ser atribuídos a cada um dos dois dias
    /// locais. Isso só se manifesta depois de um round-trip real pelo SQLite (o texto
    /// ISO-8601 gravado e lido de volta via DateTime.Parse); com DateTimes construídos
    /// em memória com Kind=Utc explícito (como nos testes de AggregateByDay acima) o
    /// bug não aparece.
    /// Antes da correção, DateTime.Parse devolve Kind=Local com ticks deslocados pelo
    /// offset do fuso, e a comparação de Ticks-puros em AggregateByDay atribui a hora
    /// inteira ao dia 13 e nada ao dia 14.
    /// </summary>
    [Fact]
    public void GetPlaytimeByDay_SessionCrossingLocalMidnight_SplitsAcrossBothLocalDaysAfterSqliteRoundTrip()
    {
        var repo = new SessionRepository(ConnectionString);
        DatabaseInitializer.Initialize(ConnectionString);
        SeedGame(repo: null, connectionString: ConnectionString, out var gameId);

        var startedAtUtc = new DateTime(2026, 8, 14, 2, 30, 0, DateTimeKind.Utc);
        var endedAtUtc = new DateTime(2026, 8, 14, 3, 30, 0, DateTimeKind.Utc);
        repo.Add(new GameSession { GameId = gameId, StartedAt = startedAtUtc, EndedAt = endedAtUtc });

        var day13 = repo.GetPlaytimeByDay(new DateTime(2026, 8, 13, 0, 0, 0, DateTimeKind.Local));
        var day14 = repo.GetPlaytimeByDay(new DateTime(2026, 8, 14, 0, 0, 0, DateTimeKind.Local));

        Assert.Equal(TimeSpan.FromMinutes(30), Assert.Single(day13).Duration);
        Assert.Equal(TimeSpan.FromMinutes(30), Assert.Single(day14).Duration);
    }

    /// <summary>Usado pelo "Resetar tempos jogados" das Configurações -- apaga sessões de TODOS os jogos, não só de um.</summary>
    [Fact]
    public void DeleteAll_RemovesSessionsFromEveryGame()
    {
        var repo = new SessionRepository(ConnectionString);
        DatabaseInitializer.Initialize(ConnectionString);
        SeedGame(repo: null, connectionString: ConnectionString, out var gameA);
        SeedGame(repo: null, connectionString: ConnectionString, out var gameB);

        repo.Add(new GameSession { GameId = gameA, StartedAt = DayStart, EndedAt = DayStart.AddHours(1) });
        repo.Add(new GameSession { GameId = gameB, StartedAt = DayStart, EndedAt = DayStart.AddHours(2) });

        repo.DeleteAll();

        Assert.Empty(repo.GetByGame(gameA));
        Assert.Empty(repo.GetByGame(gameB));
        Assert.Equal(TimeSpan.Zero, repo.GetTotalPlaytime(gameA));
    }

    private static void SeedGame(SessionRepository? repo, string connectionString, out Guid gameId)
    {
        gameId = Guid.NewGuid();
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        // platform_game_id usa o próprio gameId (não um literal fixo) --
        // testes que chamam SeedGame mais de uma vez (ex.: DeleteAll_...)
        // precisam de jogos distintos, e platform_game_id é UNIQUE(platform, ...).
        command.CommandText = """
            INSERT INTO games (id, name, platform, platform_game_id, installed_at)
            VALUES ($id, 'Test Game', 'test', $id, $installedAt);
            """;
        command.Parameters.AddWithValue("$id", gameId.ToString());
        command.Parameters.AddWithValue("$installedAt", DateTime.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    private static readonly DateTime DayStart = new(2026, 8, 13, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DayEnd = DayStart.AddDays(1);

    [Fact]
    public void AggregateByDay_SessionFullyInsideDay_CountsWholeDuration()
    {
        var gameId = Guid.NewGuid();
        var sessions = new[]
        {
            new GameSession { GameId = gameId, StartedAt = DayStart.AddHours(10), EndedAt = DayStart.AddHours(11) },
        };

        var result = SessionRepository.AggregateByDay(sessions, DayStart, DayEnd, now: DayEnd);

        Assert.Single(result);
        Assert.Equal(gameId, result[0].GameId);
        Assert.Equal(TimeSpan.FromHours(1), result[0].Duration);
    }

    [Fact]
    public void AggregateByDay_SessionCrossingMidnight_ClipsToRequestedDay()
    {
        var gameId = Guid.NewGuid();
        // Começa 1h antes da meia-noite e termina 2h depois -- só as 2h
        // dentro do dia pedido devem contar.
        var sessions = new[]
        {
            new GameSession { GameId = gameId, StartedAt = DayStart.AddHours(-1), EndedAt = DayStart.AddHours(2) },
        };

        var result = SessionRepository.AggregateByDay(sessions, DayStart, DayEnd, now: DayEnd);

        Assert.Equal(TimeSpan.FromHours(2), result[0].Duration);
    }

    [Fact]
    public void AggregateByDay_MultipleGames_OrdersByDurationDescending()
    {
        var shortGame = Guid.NewGuid();
        var longGame = Guid.NewGuid();
        var sessions = new[]
        {
            new GameSession { GameId = shortGame, StartedAt = DayStart.AddHours(1), EndedAt = DayStart.AddHours(1).AddMinutes(30) },
            new GameSession { GameId = longGame, StartedAt = DayStart.AddHours(5), EndedAt = DayStart.AddHours(8) },
        };

        var result = SessionRepository.AggregateByDay(sessions, DayStart, DayEnd, now: DayEnd);

        Assert.Equal(2, result.Count);
        Assert.Equal(longGame, result[0].GameId);
        Assert.Equal(shortGame, result[1].GameId);
    }

    [Fact]
    public void AggregateByDay_SameGameMultipleSessions_SumsDuration()
    {
        var gameId = Guid.NewGuid();
        var sessions = new[]
        {
            new GameSession { GameId = gameId, StartedAt = DayStart.AddHours(1), EndedAt = DayStart.AddHours(2) },
            new GameSession { GameId = gameId, StartedAt = DayStart.AddHours(5), EndedAt = DayStart.AddHours(5).AddMinutes(30) },
        };

        var result = SessionRepository.AggregateByDay(sessions, DayStart, DayEnd, now: DayEnd);

        Assert.Single(result);
        Assert.Equal(TimeSpan.FromMinutes(90), result[0].Duration);
    }

    [Fact]
    public void AggregateByDay_OngoingSessionWithoutEndedAt_UsesNowAsEnd()
    {
        var gameId = Guid.NewGuid();
        var sessions = new[]
        {
            new GameSession { GameId = gameId, StartedAt = DayStart.AddHours(3), EndedAt = null },
        };
        var now = DayStart.AddHours(3).AddMinutes(45);

        var result = SessionRepository.AggregateByDay(sessions, DayStart, DayEnd, now);

        Assert.Equal(TimeSpan.FromMinutes(45), result[0].Duration);
    }

    [Fact]
    public void AggregateByDay_SessionOutsideDay_IsIgnored()
    {
        var gameId = Guid.NewGuid();
        var sessions = new[]
        {
            new GameSession { GameId = gameId, StartedAt = DayStart.AddDays(-2), EndedAt = DayStart.AddDays(-2).AddHours(1) },
        };

        var result = SessionRepository.AggregateByDay(sessions, DayStart, DayEnd, now: DayEnd);

        Assert.Empty(result);
    }

    [Fact]
    public void GetLastPlayedByGame_ReturnsMostRecentEndPerGame_AndOmitsNeverPlayed()
    {
        var repo = new SessionRepository(ConnectionString);
        DatabaseInitializer.Initialize(ConnectionString);
        SeedGame(repo: null, connectionString: ConnectionString, out var playedTwice);
        SeedGame(repo: null, connectionString: ConnectionString, out var playedOnce);
        SeedGame(repo: null, connectionString: ConnectionString, out var neverPlayed);

        var older = new DateTime(2026, 8, 10, 20, 0, 0, DateTimeKind.Utc);
        var newer = new DateTime(2026, 8, 14, 3, 0, 0, DateTimeKind.Utc);
        repo.Add(new GameSession { GameId = playedTwice, StartedAt = older, EndedAt = older.AddHours(1) });
        repo.Add(new GameSession { GameId = playedTwice, StartedAt = newer, EndedAt = newer.AddHours(2) });
        // Sessão sem fim (ex.: app fechou com o jogo aberto): conta o início.
        repo.Add(new GameSession { GameId = playedOnce, StartedAt = older, EndedAt = null });

        var lastPlayed = repo.GetLastPlayedByGame();

        Assert.Equal(newer.AddHours(2), lastPlayed[playedTwice]);
        Assert.Equal(DateTimeKind.Utc, lastPlayed[playedTwice].Kind);
        Assert.Equal(older, lastPlayed[playedOnce]);
        Assert.False(lastPlayed.ContainsKey(neverPlayed));
    }
}
