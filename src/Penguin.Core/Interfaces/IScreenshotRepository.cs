using Penguin.Core.Entities;

namespace Penguin.Core.Interfaces;

public interface IScreenshotRepository
{
    void Add(Screenshot screenshot);

    IReadOnlyList<Screenshot> GetByGame(Guid gameId);

    /// <summary>Quantas screenshots existem no total (o resumo da pílula de status) -- sem carregar as linhas.</summary>
    int Count();

    /// <summary>Todas as screenshots de todos os jogos, mais recente primeiro — usado pela galeria de Memórias.</summary>
    IReadOnlyList<Screenshot> GetAll();

    /// <summary>Remove os registros de screenshot de um jogo (usado ao remover o jogo da biblioteca). Não apaga os arquivos de imagem.</summary>
    void DeleteByGame(Guid gameId);

    /// <summary>Remove um registro de screenshot específico (usado pra limpar entradas órfãs — arquivo apagado manualmente do disco).</summary>
    void Delete(Guid id);

    /// <summary>Define (ou remove, se null/vazio) a legenda de uma screenshot — ver Screenshot.Caption.</summary>
    void SetCaption(Guid id, string? caption);

    /// <summary>Marca/desmarca screenshots como favoritas (várias de uma vez, numa transação só).</summary>
    void SetFavorite(IEnumerable<Guid> ids, bool isFavorite);

    /// <summary>
    /// Atualiza só o caminho do arquivo de uma screenshot -- usado ao
    /// migrar a pasta de screenshots pra outro lugar/disco (ver
    /// MainViewModel.ChangeScreenshotsDirectory). Legenda e demais
    /// metadados ficam intactos: são colunas da mesma linha, não algo
    /// derivado do caminho.
    /// </summary>
    void UpdateFilePath(Guid id, string filePath);
}
