using Penguin.Infrastructure.Screenshots;
using Xunit;

namespace Penguin.Tests;

public class NvidiaOverlayDetectorTests
{
    [Theory]
    [InlineData("NVIDIA", "NVIDIA GeForce RTX 4070", true)]
    [InlineData("nvidia ", null, true)]
    [InlineData(null, "NVIDIA GeForce GTX 1060", true)]
    [InlineData("Advanced Micro Devices, Inc.", "AMD Radeon RX 6700", false)]
    [InlineData("Intel Corporation", "Intel(R) UHD Graphics", false)]
    [InlineData("Microsoft", "Microsoft Basic Display Adapter", false)]
    [InlineData(null, null, false)]
    public void IsNvidiaAdapter_RecognizesNvidiaCardsOnly(string? provider, string? description, bool expected) =>
        Assert.Equal(expected, NvidiaOverlayDetector.IsNvidiaAdapter(provider, description));

    [Fact]
    public void Classify_WithoutGpu_CannotUse_EvenWithAppAndPastCaptures()
    {
        var result = NvidiaOverlayDetector.Classify(hasNvidiaGpu: false, hasNvidiaApp: true, usedBefore: true);

        Assert.Equal(NvidiaOverlayStatus.NoNvidiaGpu, result.Status);
        Assert.False(result.CanUse);
        Assert.False(result.UsedBefore);
    }

    [Fact]
    public void Classify_GpuWithoutApp_CannotUse()
    {
        var result = NvidiaOverlayDetector.Classify(hasNvidiaGpu: true, hasNvidiaApp: false, usedBefore: false);

        Assert.Equal(NvidiaOverlayStatus.MissingNvidiaApp, result.Status);
        Assert.False(result.CanUse);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Classify_GpuAndApp_CanUse_AndRemembersPastCaptures(bool usedBefore)
    {
        var result = NvidiaOverlayDetector.Classify(hasNvidiaGpu: true, hasNvidiaApp: true, usedBefore);

        Assert.Equal(NvidiaOverlayStatus.Available, result.Status);
        Assert.True(result.CanUse);
        Assert.Equal(usedBefore, result.UsedBefore);
    }

    [Fact]
    public void HasNvidiaApp_ChecksTheKnownInstallFolders()
    {
        Assert.False(NvidiaOverlayDetector.HasNvidiaApp(_ => false));
        Assert.True(NvidiaOverlayDetector.HasNvidiaApp(path => path.EndsWith("NVIDIA app", StringComparison.OrdinalIgnoreCase)));
        Assert.True(NvidiaOverlayDetector.HasNvidiaApp(path => path.EndsWith("NVIDIA GeForce Experience", StringComparison.OrdinalIgnoreCase)));
    }
}
