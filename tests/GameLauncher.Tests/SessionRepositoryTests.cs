using GameLauncher.Core.Entities;
using GameLauncher.Infrastructure.Persistence;
using Xunit;

namespace GameLauncher.Tests;

public class SessionRepositoryTests
{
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
}
