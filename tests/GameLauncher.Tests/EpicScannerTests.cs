using GameLauncher.Core.Entities;
using GameLauncher.Infrastructure.Platforms.Epic;
using Xunit;

namespace GameLauncher.Tests;

public class EpicScannerTests
{
    [Fact]
    public void ParseManifestJson_ValidInstalledGame_ReturnsGame()
    {
        var json = """
            {
                "DisplayName": "Fortnite",
                "AppName": "Fortnite",
                "InstallLocation": "D:\\Epic Games\\Fortnite",
                "LaunchExecutable": "FortniteGame\\Binaries\\Win64\\FortniteClient-Win64-Shipping.exe",
                "CatalogNamespace": "fn",
                "CatalogItemId": "4fe75bbc5a674f4f9b356b5c90567da5",
                "bIsIncompleteInstall": false
            }
            """;

        var game = EpicScanner.ParseManifestJson(json);

        Assert.NotNull(game);
        Assert.Equal("Fortnite", game!.Name);
        Assert.Equal(Platform.EpicGames, game.Platform);
        Assert.Equal("fn:4fe75bbc5a674f4f9b356b5c90567da5:Fortnite", game.PlatformGameId);
        Assert.Equal("FortniteClient-Win64-Shipping.exe", game.ProcessName);
    }

    [Fact]
    public void ParseManifestJson_IncompleteInstall_ReturnsNull()
    {
        var json = """
            {
                "DisplayName": "Algum Jogo",
                "AppName": "SomeGame",
                "bIsIncompleteInstall": true
            }
            """;

        var game = EpicScanner.ParseManifestJson(json);

        Assert.Null(game);
    }

    [Fact]
    public void ParseManifestJson_MissingDisplayName_ReturnsNull()
    {
        var json = """
            {
                "AppName": "SomeGame"
            }
            """;

        var game = EpicScanner.ParseManifestJson(json);

        Assert.Null(game);
    }
}
