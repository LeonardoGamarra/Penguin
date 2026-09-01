using System.Diagnostics;
using Penguin.Infrastructure.ProcessTracking;
using Xunit;

namespace Penguin.Tests;

public class RunningProcessListerTests
{
    [Fact]
    public void TryGetByPid_CurrentProcess_ResolvesExecutablePath()
    {
        var currentProcess = Process.GetCurrentProcess();
        var expectedPath = currentProcess.MainModule!.FileName;

        var result = RunningProcessLister.TryGetByPid(currentProcess.Id);

        Assert.NotNull(result);
        Assert.Equal(currentProcess.Id, result!.Pid);
        Assert.Equal(expectedPath, result.ExecutablePath);
    }

    [Fact]
    public void TryGetByPid_NonExistentPid_ReturnsNull()
    {
        // PID improvável de existir -- se por acaso existir nesta máquina, o
        // teste não quebra (só deixaria de cobrir o caminho "não existe"),
        // já que TryGetByPid só teria que devolver algum resultado válido.
        const int unlikelyPid = 999_999;

        var result = RunningProcessLister.TryGetByPid(unlikelyPid);

        Assert.Null(result);
    }

    [Fact]
    public void ListWithWindows_DoesNotThrow_AndReturnsOnlyEntriesWithResolvedPath()
    {
        var result = RunningProcessLister.ListWithWindows();

        Assert.All(result, p => Assert.False(string.IsNullOrWhiteSpace(p.ExecutablePath)));
    }
}
