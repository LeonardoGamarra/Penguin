using GameLauncher.Core.Entities;
using GameLauncher.Infrastructure.Platforms.Ea;
using Xunit;

namespace GameLauncher.Tests;

public class EaScannerTests
{
    [Fact]
    public void TryBuildGame_ValidInstallDir_ReturnsGameWithNameFromFolder()
    {
        var game = EaScanner.TryBuildGame(
            offerId: "Origin.OFR.50.0001672",
            installDir: @"D:\EA Games\Battlefield 4",
            findExecutable: dir => @"D:\EA Games\Battlefield 4\bf4.exe");

        Assert.NotNull(game);
        Assert.Equal("Battlefield 4", game!.Name);
        Assert.Equal(Platform.Ea, game.Platform);
        Assert.Equal("Origin.OFR.50.0001672", game.PlatformGameId);
        Assert.Equal(@"D:\EA Games\Battlefield 4\bf4.exe", game.ExecutablePath);
        Assert.Equal("bf4.exe", game.ProcessName);
    }

    [Fact]
    public void TryBuildGame_NoInstallDir_ReturnsNull()
    {
        var game = EaScanner.TryBuildGame(
            offerId: "abc",
            installDir: null,
            findExecutable: _ => null);

        Assert.Null(game);
    }

    [Fact]
    public void TryBuildGame_ExecutableNotFound_StillReturnsGameWithoutProcessName()
    {
        var game = EaScanner.TryBuildGame(
            offerId: "abc",
            installDir: @"D:\EA Games\Algum Jogo",
            findExecutable: _ => null);

        Assert.NotNull(game);
        Assert.Null(game!.ExecutablePath);
        Assert.Null(game.ProcessName);
    }

    [Theory]
    [InlineData(@"D:\EA Games\Battlefield 4", "Battlefield 4")]
    [InlineData(@"D:\EA Games\Star_Wars_Squadrons\", "Star Wars Squadrons")]
    public void DeriveDisplayName_UsesFolderName(string installDir, string expectedName)
    {
        var name = EaScanner.DeriveDisplayName(installDir);

        Assert.Equal(expectedName, name);
    }
}
