using GameLauncher.Core.Entities;
using GameLauncher.Infrastructure.Platforms.Ea;
using Xunit;

namespace GameLauncher.Tests;

public class EaScannerTests
{
    [Fact]
    public void TryBuildGame_EaPublisherWithDisplayIcon_UsesDisplayIconAsExecutable()
    {
        var game = EaScanner.TryBuildGame(
            entryId: "{E0A32336-AA27-4053-99B2-C3380B7B95AC}",
            publisher: "Electronic Arts",
            displayName: "Need for Speed™ Rivals",
            installLocation: @"G:\Need for Speed(TM) Rivals\",
            displayIcon: "\"G:\\Need for Speed(TM) Rivals\\NFS14.exe\"",
            findExecutable: _ => throw new InvalidOperationException("não deveria precisar da heurística de busca"));

        Assert.NotNull(game);
        Assert.Equal("Need for Speed™ Rivals", game!.Name);
        Assert.Equal(Platform.Ea, game.Platform);
        Assert.Equal(@"G:\Need for Speed(TM) Rivals\NFS14.exe", game.ExecutablePath);
        Assert.Equal("NFS14.exe", game.ProcessName);
    }

    [Fact]
    public void TryBuildGame_NonEaPublisher_ReturnsNull()
    {
        // Caso real: "Need for Speed Carbon" instalado fora do EA App/Origin,
        // sem Publisher nem InstallLocation no registro.
        var game = EaScanner.TryBuildGame(
            entryId: "{259C0ABB-A3B2-4D70-008F-BF7EE491B70B}",
            publisher: null,
            displayName: "Need for Speed™ Carbon",
            installLocation: null,
            displayIcon: @"G:\NFSCARBON\NFS_icon.ico",
            findExecutable: _ => null);

        Assert.Null(game);
    }

    [Fact]
    public void TryBuildGame_DisplayIconIsIconFile_FallsBackToDirectorySearch()
    {
        var game = EaScanner.TryBuildGame(
            entryId: "abc",
            publisher: "Electronic Arts",
            displayName: "Algum Jogo EA",
            installLocation: @"D:\EA Games\Algum Jogo",
            displayIcon: @"D:\EA Games\Algum Jogo\icon.ico",
            findExecutable: dir => Path.Combine(dir, "jogo.exe"));

        Assert.NotNull(game);
        Assert.Equal(@"D:\EA Games\Algum Jogo\jogo.exe", game!.ExecutablePath);
    }

    [Theory]
    [InlineData("\"C:\\Games\\App\\app.exe\"", @"C:\Games\App\app.exe")]
    [InlineData(@"C:\Games\App\app.exe,0", @"C:\Games\App\app.exe")]
    [InlineData(@"C:\Games\App\icon.ico", null)]
    [InlineData(null, null)]
    public void TryGetExecutableFromDisplayIcon_ParsesVariousFormats(string? displayIcon, string? expected)
    {
        var result = EaScanner.TryGetExecutableFromDisplayIcon(displayIcon);

        Assert.Equal(expected, result);
    }
}
