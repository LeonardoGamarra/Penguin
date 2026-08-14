using GameLauncher.Core.Entities;
using Xunit;

namespace GameLauncher.Tests;

public class CampaignRunTests
{
    [Fact]
    public void IsCompleted_WithoutEndedAt_IsFalse()
    {
        var run = new CampaignRun { GameId = Guid.NewGuid(), PlaytimeAtStart = TimeSpan.FromHours(2) };

        Assert.False(run.IsCompleted);
        Assert.Null(run.CampaignPlaytime);
    }

    [Fact]
    public void IsCompleted_WithEndedAt_IsTrue()
    {
        var run = new CampaignRun
        {
            GameId = Guid.NewGuid(),
            PlaytimeAtStart = TimeSpan.FromHours(2),
            EndedAt = DateTime.UtcNow,
            PlaytimeAtEnd = TimeSpan.FromHours(10),
        };

        Assert.True(run.IsCompleted);
    }

    [Fact]
    public void CampaignPlaytime_SubtractsStartFromEnd()
    {
        // O jogo já tinha 2h de tempo total quando a campanha começou, e 10h
        // quando terminou -- a campanha em si levou 8h, não as 10h totais
        // (que podem incluir tempo jogado antes de começar a história).
        var run = new CampaignRun
        {
            GameId = Guid.NewGuid(),
            PlaytimeAtStart = TimeSpan.FromHours(2),
            EndedAt = DateTime.UtcNow,
            PlaytimeAtEnd = TimeSpan.FromHours(10),
        };

        Assert.Equal(TimeSpan.FromHours(8), run.CampaignPlaytime);
    }
}
