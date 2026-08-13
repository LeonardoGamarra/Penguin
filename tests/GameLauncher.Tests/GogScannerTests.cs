using GameLauncher.Core.Entities;
using GameLauncher.Infrastructure.Platforms.Gog;
using Xunit;

namespace GameLauncher.Tests;

public class GogScannerTests
{
    [Fact]
    public void TryBuildGame_AbsoluteExePath_UsesExeAsIs()
    {
        var game = GogScanner.TryBuildGame(
            gameId: "1207658930",
            gameName: "The Witcher 3: Wild Hunt",
            exe: @"D:\GOG Games\The Witcher 3\witcher3.exe",
            installPath: @"D:\GOG Games\The Witcher 3");

        Assert.NotNull(game);
        Assert.Equal("The Witcher 3: Wild Hunt", game!.Name);
        Assert.Equal(Platform.Gog, game.Platform);
        Assert.Equal(@"D:\GOG Games\The Witcher 3\witcher3.exe", game.ExecutablePath);
        Assert.Equal("witcher3.exe", game.ProcessName);
    }

    [Fact]
    public void TryBuildGame_RelativeExePath_CombinesWithInstallPath()
    {
        var game = GogScanner.TryBuildGame(
            gameId: "123",
            gameName: "Algum Jogo",
            exe: "game.exe",
            installPath: @"D:\GOG Games\Algum Jogo");

        Assert.NotNull(game);
        Assert.Equal(@"D:\GOG Games\Algum Jogo\game.exe", game!.ExecutablePath);
    }

    [Fact]
    public void TryBuildGame_MissingExe_ReturnsNull()
    {
        var game = GogScanner.TryBuildGame(
            gameId: "123",
            gameName: "Algum Jogo",
            exe: null,
            installPath: @"D:\GOG Games\Algum Jogo");

        Assert.Null(game);
    }

    [Fact]
    public void TryBuildGame_MissingGameName_ReturnsNull()
    {
        var game = GogScanner.TryBuildGame(
            gameId: "123",
            gameName: null,
            exe: "game.exe",
            installPath: @"D:\GOG Games\Algum Jogo");

        Assert.Null(game);
    }
}
