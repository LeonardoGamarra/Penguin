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
        if (clientProcessNames.Any(name => Process.GetProcessesByName(name).Length > 0))
        {
            FileLogger.Log($"[ExternalClientLauncher] Client já rodando ({string.Join("/", clientProcessNames)}). Nada a fazer.");
            return;
        }

        FileLogger.Log($"[ExternalClientLauncher] Client não está rodando ({string.Join("/", clientProcessNames)}). Procurando executável...");
        var executablePath = findExecutable();
        if (executablePath is null)
        {
            FileLogger.Log("[ExternalClientLauncher] Executável do client não encontrado. Seguindo sem abrir o client.");
            return; // Sem o caminho, quem chamou tenta a ação mesmo assim como último recurso.
        }

        FileLogger.Log($"[ExternalClientLauncher] Executável encontrado: {executablePath}. Iniciando...");
        Process.Start(new ProcessStartInfo { FileName = executablePath, UseShellExecute = true });

        for (var attempt = 0; attempt < 20 && clientProcessNames.All(name => Process.GetProcessesByName(name).Length == 0); attempt++)
            Thread.Sleep(500);

        var isRunningNow = clientProcessNames.Any(name => Process.GetProcessesByName(name).Length > 0);
        FileLogger.Log($"[ExternalClientLauncher] Após espera, client rodando: {isRunningNow}. Aguardando warmup...");

        // Tempo extra pro client terminar de subir a UI/autenticação —
        // agir cedo demais faz a ação seguinte (deep link, abrir o jogo)
        // ser perdida ou recusada pelo client.
        Thread.Sleep(warmupDelay ?? TimeSpan.FromSeconds(3));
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
