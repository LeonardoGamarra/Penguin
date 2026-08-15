using GameLauncher.Infrastructure.Platforms.Steam;
using Xunit;

namespace GameLauncher.Tests;

public class SteamScannerTests : IDisposable
{
    private readonly string _installDir = Path.Combine(Path.GetTempPath(), $"gamelauncher-test-{Guid.NewGuid()}");

    public SteamScannerTests() => Directory.CreateDirectory(_installDir);

    public void Dispose()
    {
        if (Directory.Exists(_installDir))
            Directory.Delete(_installDir, recursive: true);
    }

    /// <summary>
    /// Bug real: a heurística escolhe o MAIOR .exe da pasta, e o crash
    /// handler do Unity (UnityCrashHandler64.exe) já foi visto maior, em
    /// bytes, que o executável de verdade de um jogo pequeno (demo) --
    /// fazendo o app rastrear/tentar tirar screenshot de um processo sem
    /// janela nenhuma, achando (incorretamente) que o jogo "não tem janela".
    /// </summary>
    [Fact]
    public void FindLikelyExecutable_IgnoresUnityCrashHandler_EvenWhenLarger()
    {
        WriteFile("UnityCrashHandler64.exe", sizeBytes: 5_000_000);
        WriteFile("Game.exe", sizeBytes: 2_000_000);

        var result = SteamScanner.FindLikelyExecutable(_installDir);

        Assert.Equal(Path.Combine(_installDir, "Game.exe"), result);
    }

    [Fact]
    public void FindLikelyExecutable_NoKnownHelpers_PicksLargestExe()
    {
        WriteFile("Launcher.exe", sizeBytes: 500_000);
        WriteFile("Game.exe", sizeBytes: 5_000_000);

        var result = SteamScanner.FindLikelyExecutable(_installDir);

        Assert.Equal(Path.Combine(_installDir, "Game.exe"), result);
    }

    [Fact]
    public void FindLikelyExecutable_OnlyHelperExecutablesPresent_ReturnsNull()
    {
        WriteFile("unins000.exe", sizeBytes: 100_000);
        WriteFile("UnityCrashHandler64.exe", sizeBytes: 5_000_000);

        var result = SteamScanner.FindLikelyExecutable(_installDir);

        Assert.Null(result);
    }

    private void WriteFile(string fileName, int sizeBytes) =>
        File.WriteAllBytes(Path.Combine(_installDir, fileName), new byte[sizeBytes]);
}
