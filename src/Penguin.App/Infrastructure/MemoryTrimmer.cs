using System.Windows.Threading;

namespace Penguin.App.Infrastructure;

/// <summary>
/// O app passa quase todo o tempo escondido na bandeja, só contando tempo de jogo e tirando screenshots. Enquanto a
/// janela está escondida, devolve ao Windows a memória que não está em uso (uma coleta de lixo + esvaziar o working set),
/// pra o Gerenciador de Tarefas mostrar poucos MB. As páginas necessárias voltam sozinhas, sob demanda.
/// Quando roda: logo depois de a janela (ou o menu da bandeja) sumir, depois de uma sessão de jogo terminar, e
/// de 30 em 30 s enquanto a memória em uso passar de ~40 MB (um jogo rodando com screenshots, por exemplo).
/// </summary>
public static class MemoryTrimmer
{
    private const long ThresholdBytes = 40L * 1024 * 1024;

    private static readonly DispatcherTimer Once = new();
    private static readonly DispatcherTimer Periodic = new() { Interval = TimeSpan.FromSeconds(30) };
    private static Func<bool>? _isHidden;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimum, IntPtr maximum);

    /// <param name="isHidden">True quando nenhuma janela do app está à vista (janela principal e menu da bandeja).</param>
    public static void Start(Func<bool> isHidden)
    {
        _isHidden = isHidden;
        Once.Tick += (_, _) =>
        {
            Once.Stop();
            TrimIfHidden();
        };
        Periodic.Tick += (_, _) =>
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            if (process.WorkingSet64 > ThresholdBytes)
                TrimIfHidden();
        };
        Periodic.Start();
    }

    /// <summary>Pede uma limpeza daqui a <paramref name="delay"/> (pedidos seguidos se juntam: vale o último), só feita se tudo continuar escondido.</summary>
    public static void Request(TimeSpan delay)
    {
        Once.Stop();
        Once.Interval = delay;
        Once.Start();
    }

    private static void TrimIfHidden()
    {
        if (_isHidden is null || !_isHidden())
            return;

        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        SetProcessWorkingSetSize(process.Handle, new IntPtr(-1), new IntPtr(-1));
    }
}
