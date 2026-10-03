using System.Diagnostics;
using Penguin.Infrastructure.Diagnostics;

namespace Penguin.Infrastructure.ProcessTracking;

/// <summary>Um processo em execução no momento, já resolvido pro que o SelectProcessWindow precisa mostrar/gravar.</summary>
public record RunningProcessInfo(int Pid, string ProcessName, string? ExecutablePath, string? WindowTitle);

/// <summary>
/// Lista os processos em execução no momento -- usado pela seleção manual de
/// processo (ver MainViewModel.SetProcessFromRunningInstance): quando o
/// scanner automático não acha o executável certo dentro da pasta do jogo
/// (ex.: launcher que abre um sub-executável em outra pasta, ou nem tem
/// nada na pasta que pareça o jogo de verdade), o usuário identifica o
/// processo pelo PID ou pela lista, e a gente grava o caminho resolvido
/// como se fosse uma correção manual normal (ver GameRepository.SetExecutablePath).
/// </summary>
public static class RunningProcessLister
{
    /// <summary>
    /// Todos os processos com janela visível (título não vazio) e caminho de
    /// executável acessível -- processos de sistema/serviço normalmente não
    /// têm janela, então esse filtro já corta a maior parte do ruído sem
    /// esconder jogos de verdade (que sempre têm uma janela).
    /// </summary>
    public static IReadOnlyList<RunningProcessInfo> ListWithWindows()
    {
        var result = new List<RunningProcessInfo>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                if (string.IsNullOrWhiteSpace(process.MainWindowTitle))
                    continue;

                if (!TryGetExecutablePath(process, out var path) || path is null)
                    continue;

                result.Add(new RunningProcessInfo(process.Id, process.ProcessName, path, process.MainWindowTitle));
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // Processo pode ter fechado entre GetProcesses() e agora, ou
                // ser inacessível (elevado, outra arquitetura) -- pula.
            }
            finally
            {
                process.Dispose();
            }
        }

        return result.OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Resolve um processo específico pelo PID -- caminho de fallback pra
    /// quando o processo desejado não tem janela (ou a janela ainda não
    /// apareceu) e por isso não aparece em ListWithWindows(), mas o usuário
    /// já sabe o PID (ex.: viu no Gerenciador de Tarefas).
    ///
    /// Diferente de ListWithWindows, NÃO exige que o caminho do executável
    /// seja legível -- processos rodando elevados (como administrador)
    /// negam acesso ao MainModule pra quem não está elevado (o Penguin não
    /// pede elevação), mas ProcessName continua legível independente disso
    /// (informação básica do processo, sem exigir nenhum privilégio). Nesse
    /// caso ExecutablePath volta null no resultado -- quem chama decide o
    /// que fazer (ver SelectProcessWindow: cai pra detecção só pelo nome,
    /// mesmo fallback que ProcessWatcher já usa quando não conhece o
    /// caminho de um jogo).
    /// </summary>
    public static RunningProcessInfo? TryGetByPid(int pid)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return null;
        }

        try
        {
            var title = SafeGetWindowTitle(process);

            if (!TryGetExecutablePath(process, out var path))
            {
                FileLogger.Log($"[RunningProcessLister] PID {pid} ('{process.ProcessName}'): caminho do executável não pôde ser lido (acesso negado) -- provavelmente o processo roda elevado (como administrador) e o Penguin não. Usando só o nome do processo.");
                return new RunningProcessInfo(process.Id, process.ProcessName, null, title);
            }

            return new RunningProcessInfo(process.Id, process.ProcessName, path, title);
        }
        finally
        {
            process.Dispose();
        }
    }

    private static string? SafeGetWindowTitle(Process process)
    {
        try
        {
            return process.MainWindowTitle;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool TryGetExecutablePath(Process process, out string? path)
    {
        try
        {
            path = process.MainModule?.FileName;
            return path is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // Acesso negado (elevado, outra arquitetura) -- não dá pra
            // confirmar o caminho, não é utilizável mesmo que apareça na lista.
            path = null;
            return false;
        }
    }
}
