using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

public interface IScreenshotRepository
{
    void Add(Screenshot screenshot);

    IReadOnlyList<Screenshot> GetByGame(Guid gameId);

    /// <summary>Todas as screenshots de todos os jogos, mais recente primeiro — usado pela galeria de Memórias.</summary>
    IReadOnlyList<Screenshot> GetAll();

    /// <summary>Remove os registros de screenshot de um jogo (usado ao remover o jogo da biblioteca). Não apaga os arquivos de imagem.</summary>
    void DeleteByGame(Guid gameId);

    /// <summary>Remove um registro de screenshot específico (usado pra limpar entradas órfãs — arquivo apagado manualmente do disco).</summary>
    void Delete(Guid id);

    /// <summary>Define (ou remove, se null/vazio) a legenda de uma screenshot — ver Screenshot.Caption.</summary>
    void SetCaption(Guid id, string? caption);
}
