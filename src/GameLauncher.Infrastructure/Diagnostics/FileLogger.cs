namespace GameLauncher.Infrastructure.Diagnostics;

/// <summary>
/// Log simples em arquivo texto, usado para depurar fluxos assíncronos
/// (ex.: lançamento de jogos em background) que não dependem da UI estar
/// funcionando pra registrar o que aconteceu — útil justamente quando o
/// evento de erro da UI também pode estar falhando silenciosamente.
/// </summary>
public static class FileLogger
{
    private static readonly string LogFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GameLauncher",
        "launcher.log");

    private static readonly object Lock = new();

    /// <summary>
    /// True depois da primeira escrita desta execução -- é o que faz o
    /// arquivo ser sobrescrito (não acrescentado) uma única vez, logo no
    /// primeiro Log() do processo, em vez de crescer pra sempre a cada
    /// abertura do app. Dali em diante, dentro da mesma execução, os logs
    /// seguintes continuam sendo acrescentados normalmente.
    /// </summary>
    private static bool _hasTruncatedThisRun;

    public static void Log(string message)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFilePath)!);

                if (!_hasTruncatedThisRun)
                {
                    File.WriteAllText(LogFilePath, string.Empty);
                    _hasTruncatedThisRun = true;
                }

                File.AppendAllText(LogFilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Log é best-effort — nunca deve derrubar o fluxo principal.
        }
    }

    public static void LogException(string context, Exception ex) =>
        Log($"{context} -- EXCEÇÃO: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
}
