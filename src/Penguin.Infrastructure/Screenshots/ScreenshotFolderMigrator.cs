using Penguin.Core.Entities;
using Penguin.Core.Interfaces;
using Penguin.Infrastructure.Diagnostics;

namespace Penguin.Infrastructure.Screenshots;

/// <summary>Resultado de uma migração — quantas screenshots foram movidas com sucesso e quantas falharam (arquivo já não existia, sem permissão, etc.).</summary>
public record ScreenshotFolderMigrationResult(int MovedCount, int FailedCount, int TotalCount);

/// <summary>
/// Move os arquivos de screenshot já salvos de uma pasta raiz pra outra
/// (ex.: trocar de disco por causa de espaço) e atualiza o caminho salvo
/// no banco pra cada uma -- ver MainViewModel.ChangeScreenshotsDirectory.
/// Separado do GameScreenshotService de propósito: trocar
/// ScreenshotsRootDirectory (pra onde vão as PRÓXIMAS capturas) é uma
/// operação instantânea e sempre segura; migrar as que já existem é uma
/// operação de I/O potencialmente longa e falível, que faz sentido ficar
/// isolada e só ser chamada quando o usuário confirma explicitamente.
/// </summary>
public static class ScreenshotFolderMigrator
{
    /// <summary>
    /// Move cada screenshot cujo caminho atual comece por <paramref name="oldRootDirectory"/>
    /// pra dentro de <paramref name="newRootDirectory"/>, preservando a
    /// subpasta por jogo (ex.: ".../Screenshots/Baba Is You/foo.png" vira
    /// ".../NovoDisco/Screenshots/Baba Is You/foo.png"). File.Move
    /// funciona entre discos diferentes no .NET (faz copy+delete por
    /// baixo quando precisa) -- não é só um Directory.Move, que exigiria
    /// o mesmo volume.
    /// </summary>
    public static ScreenshotFolderMigrationResult MigrateAll(
        IScreenshotRepository repository,
        string oldRootDirectory,
        string newRootDirectory)
    {
        var oldRoot = Path.GetFullPath(oldRootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var screenshots = repository.GetAll()
            .Where(s => Path.GetFullPath(s.FilePath).StartsWith(oldRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var movedCount = 0;
        var failedCount = 0;

        foreach (var screenshot in screenshots)
        {
            try
            {
                var relativePath = Path.GetFullPath(screenshot.FilePath)[(oldRoot.Length + 1)..];
                var newPath = Path.Combine(newRootDirectory, relativePath);

                if (!File.Exists(screenshot.FilePath))
                {
                    // Arquivo já não existe (apagado manualmente por fora
                    // do app) -- não tem o que mover, mas atualiza o
                    // caminho mesmo assim pra não ficar preso na pasta
                    // antiga caso reapareça, e pra não confundir com falha.
                    repository.UpdateFilePath(screenshot.Id, newPath);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
                File.Move(screenshot.FilePath, newPath, overwrite: true);
                repository.UpdateFilePath(screenshot.Id, newPath);
                movedCount++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Uma screenshot travada (ex.: aberta em outro programa)
                // não pode derrubar a migração inteira -- loga e segue
                // pras próximas; o resultado reporta quantas falharam.
                FileLogger.LogException($"[ScreenshotFolderMigrator] Falha ao mover '{screenshot.FilePath}'", ex);
                failedCount++;
            }
        }

        return new ScreenshotFolderMigrationResult(movedCount, failedCount, screenshots.Count);
    }
}
