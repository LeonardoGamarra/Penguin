using Microsoft.Data.Sqlite;

namespace Penguin.Infrastructure.Persistence;

/// <summary>
/// Backup automático do banco: uma cópia consistente (API de backup do SQLite, segura com o app aberto) numa
/// pasta própria, mantendo só as últimas cópias. Chamado na abertura do app; só cria uma nova se a mais
/// recente já tem mais de <c>minInterval</c>, então abrir o app várias vezes no dia não gera várias cópias.
/// </summary>
public static class DatabaseBackupService
{
    private const string FilePrefix = "penguin-";
    private const string FileExtension = ".db";

    public static string GetDefaultBackupDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Penguin", "Backups");

    /// <summary>Devolve o caminho da cópia criada, ou null se ainda não era hora (a última é recente).</summary>
    public static string? CreateIfDue(string databasePath, string backupDirectory, int keep = 5, TimeSpan? minInterval = null)
    {
        Directory.CreateDirectory(backupDirectory);

        var newest = ListBackups(backupDirectory).FirstOrDefault();
        if (newest is not null && DateTime.UtcNow - File.GetLastWriteTimeUtc(newest) < (minInterval ?? TimeSpan.FromHours(20)))
            return null;

        var backupPath = Path.Combine(backupDirectory, $"{FilePrefix}{DateTime.Now:yyyyMMdd-HHmmss}{FileExtension}");

        using (var source = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly"))
        using (var destination = new SqliteConnection($"Data Source={backupPath}"))
        {
            source.Open();
            destination.Open();
            source.BackupDatabase(destination);
        }

        // O pool de conexões segura o arquivo aberto; solta pra poder apagar/mover a cópia depois.
        SqliteConnection.ClearAllPools();

        foreach (var old in ListBackups(backupDirectory).Skip(keep))
            File.Delete(old);

        return backupPath;
    }

    private const string PendingRestoreSuffix = ".restore";
    private const string SafetyCopyPrefix = "antes-da-restauracao-";

    /// <summary>
    /// Primeira metade de "Restaurar backup": confere que <paramref name="backupPath"/> é um banco do Penguin
    /// legível e deixa uma cópia dele ao lado do banco atual, marcada como pendente. O banco em uso não é tocado
    /// (está aberto); a troca de verdade acontece na próxima abertura do app (ver <see cref="ApplyPendingRestore"/>).
    /// Lança <see cref="InvalidDataException"/> se o arquivo não for um banco do Penguin.
    /// </summary>
    public static void PrepareRestore(string backupPath, string databasePath)
    {
        try
        {
            using var connection = new SqliteConnection($"Data Source={backupPath};Mode=ReadOnly");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM games;";
            command.ExecuteScalar();
        }
        catch (SqliteException ex)
        {
            throw new InvalidDataException("O arquivo não é um backup do Penguin.", ex);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
        }

        File.Copy(backupPath, databasePath + PendingRestoreSuffix, overwrite: true);
    }

    /// <summary>
    /// Segunda metade: chamada na abertura do app, ANTES de abrir o banco. Se há uma restauração pendente, guarda o
    /// banco atual numa cópia de segurança (na pasta de backups, que a rotação não apaga) e coloca o backup no lugar.
    /// Espera um pouco se o app anterior ainda está fechando e segurando o arquivo. Devolve true se restaurou.
    /// </summary>
    public static bool ApplyPendingRestore(string databasePath, string backupDirectory)
    {
        var pending = databasePath + PendingRestoreSuffix;
        if (!File.Exists(pending))
            return false;

        for (var attempt = 0; attempt < 40; attempt++)
        {
            try
            {
                if (File.Exists(databasePath))
                {
                    Directory.CreateDirectory(backupDirectory);
                    var safetyCopy = Path.Combine(backupDirectory, $"{SafetyCopyPrefix}{DateTime.Now:yyyyMMdd-HHmmss}{FileExtension}");
                    File.Copy(databasePath, safetyCopy, overwrite: true);
                }

                File.Move(pending, databasePath, overwrite: true);
                return true;
            }
            catch (IOException)
            {
                Thread.Sleep(250); // o processo anterior ainda não soltou o arquivo
            }
        }

        // Não deu pra trocar: descarta o pendente pra não ficar tentando (e travando a abertura) pra sempre.
        File.Delete(pending);
        return false;
    }

    /// <summary>Cópias existentes, da mais recente pra mais antiga (o nome carrega a data).</summary>
    public static IReadOnlyList<string> ListBackups(string backupDirectory) =>
        !Directory.Exists(backupDirectory)
            ? Array.Empty<string>()
            : Directory.GetFiles(backupDirectory, $"{FilePrefix}*{FileExtension}")
                .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToList();
}
