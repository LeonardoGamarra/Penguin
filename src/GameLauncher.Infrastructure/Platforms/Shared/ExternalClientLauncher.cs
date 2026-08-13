using System.Diagnostics;
using GameLauncher.Infrastructure.Diagnostics;
using Microsoft.Win32;

namespace GameLauncher.Infrastructure.Platforms.Shared;

/// <summary>
/// Lógica compartilhada entre plataformas cujo client precisa estar
/// rodando antes de lançar um jogo (Epic, EA) — diferente da Steam, que se
/// auto-inicia de forma confiável a partir do próprio protocolo.
/// </summary>
public static class ExternalClientLauncher
{
    /// <summary>
    /// Garante que algum processo dentre <paramref name="clientProcessNames"/>
    /// esteja rodando, iniciando o client (achado via <paramref name="findExecutable"/>)
    /// e aguardando ele subir, se necessário. Bloqueia a thread chamadora —
    /// deve ser chamado de dentro de um Task.Run, nunca da UI thread.
    /// </summary>
    public static void EnsureRunning(string[] clientProcessNames, Func<string?> findExecutable, TimeSpan? warmupDelay = null)
    {
        var hasVisibleWindow = HasRunningProcessWithVisibleWindow(clientProcessNames);
        FileLogger.Log($"[ExternalClientLauncher] Client com janela visível no início: {hasVisibleWindow}.");

        var executablePath = findExecutable();
        if (executablePath is null)
        {
            FileLogger.Log("[ExternalClientLauncher] Executável do client não encontrado. Seguindo sem abrir/focar o client.");
            return; // Sem o caminho, quem chamou tenta a ação mesmo assim como último recurso.
        }

        // Sempre chama o executável, mesmo que um processo já pareça estar
        // rodando: um simples "processo existe" não distingue uma instância
        // funcional de uma minimizada na bandeja / zumbi — e apps
        // single-instance apenas trazem a janela existente pra frente
        // quando chamados de novo, o que ajuda a "acordar" esse caso.
        FileLogger.Log($"[ExternalClientLauncher] Chamando executável: {executablePath}");
        Process.Start(new ProcessStartInfo
        {
            FileName = executablePath,
            // Sem isso, o processo herda o WorkingDirectory do NOSSO app
            // (não o do client) — diferente de abrir pelo ícone/Menu
            // Iniciar, onde o shell sempre define o CWD como a própria
            // pasta do executável. Alguns clients dependem disso pra achar
            // seus próprios arquivos locais na inicialização.
            WorkingDirectory = Path.GetDirectoryName(executablePath),
            UseShellExecute = true,
        });

        const int maxAttempts = 40; // até ~20s esperando uma janela real aparecer
        for (var attempt = 0; attempt < maxAttempts && !HasRunningProcessWithVisibleWindow(clientProcessNames); attempt++)
            Thread.Sleep(500);

        var isReadyNow = HasRunningProcessWithVisibleWindow(clientProcessNames);
        FileLogger.Log($"[ExternalClientLauncher] Após espera, client com janela visível: {isReadyNow}. Aguardando warmup...");

        // Tempo extra pro client terminar de subir de verdade (login,
        // checagem de update, etc.) — a janela aparecer não significa que
        // ele já está pronto pra processar um deep link ou deixar o jogo
        // abrir; agir cedo demais faz a ação seguinte falhar silenciosamente
        // ou o jogo abrir e cair na hora.
        Thread.Sleep(warmupDelay ?? TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// "Processo existe" não é suficiente pra saber se o client está
    /// realmente disponível — muitos ficam residentes em segundo plano
    /// (bandeja do sistema, serviço zumbi) sem UI de verdade. Checa se
    /// existe uma janela visível de fato.
    /// </summary>
    private static bool HasRunningProcessWithVisibleWindow(string[] processNames)
    {
        foreach (var name in processNames)
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                foreach (var process in processes)
                {
                    try
                    {
                        if (process.MainWindowHandle != IntPtr.Zero)
                            return true;
                    }
                    catch (InvalidOperationException)
                    {
                        // Processo pode ter saído entre a listagem e a checagem.
                    }
                }
            }
            finally
            {
                foreach (var p in processes) p.Dispose();
            }
        }

        return false;
    }

    /// <summary>
    /// Acha o executável de um client instalado, procurando no registro de
    /// "Programas Instalados" do Windows por um DisplayName que bata com
    /// algum dos candidatos, e depois testando caminhos de executável
    /// derivados do InstallLocation encontrado (via <paramref name="candidateExecutablePaths"/>,
    /// já que cada client organiza suas pastas de um jeito diferente —
    /// ex.: EA App fica direto no InstallLocation, Epic fica num subcaminho
    /// "Portal\Binaries\Win64").
    /// </summary>
    public static string? FindInstalledExecutable(
        string[] candidateDisplayNames,
        Func<string, IEnumerable<string>> candidateExecutablePaths,
        string[]? fallbackPaths = null)
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var uninstallKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstallKey is null)
                continue;

            foreach (var subKeyName in uninstallKey.GetSubKeyNames())
            {
                // Algumas entradas (ex.: pacotes MSIX/Store, ou chaves com
                // ACL restrita) lançam exceção só de tentar abrir — sem
                // isso, uma única entrada problemática interrompe a busca
                // inteira e nenhum client é encontrado.
                try
                {
                    using var subKey = uninstallKey.OpenSubKey(subKeyName);
                    var displayName = subKey?.GetValue("DisplayName") as string;
                    if (displayName is null || !candidateDisplayNames.Any(c => displayName.Contains(c, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    var installLocation = subKey?.GetValue("InstallLocation") as string;
                    if (string.IsNullOrWhiteSpace(installLocation))
                        continue;

                    var exePath = candidateExecutablePaths(installLocation).FirstOrDefault(File.Exists);
                    if (exePath is not null)
                        return exePath;
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
                {
                    continue;
                }
            }
        }

        return fallbackPaths?.FirstOrDefault(File.Exists);
    }
}
