namespace Penguin.Core.Interfaces;

/// <summary>
/// Leva o histórico de uma máquina pra outra: exporta tempo jogado (sessões), campanhas e as marcações
/// do usuário (oculto, favorito, status) pra um arquivo, e importa esse arquivo juntando ao que já existe.
/// Não inclui screenshots, tags, capas nem nada que dependa de arquivos da máquina.
/// </summary>
public interface IHistoryTransferService
{
    /// <summary>Grava o histórico em <paramref name="filePath"/> (JSON). Devolve quantos jogos entraram no arquivo.</summary>
    HistoryExportResult Export(string filePath);

    /// <summary>
    /// Lê um arquivo exportado e junta à biblioteca. Importar o mesmo arquivo de novo não duplica nada.
    /// Lança <see cref="InvalidDataException"/> se o arquivo não for um histórico do Penguin que dê pra ler.
    /// </summary>
    HistoryImportResult Import(string filePath);
}

public sealed record HistoryExportResult(int Games, int Sessions, int Campaigns);

/// <summary>Resumo de uma importação, mostrado ao usuário.</summary>
/// <param name="GamesMatched">Jogos do arquivo que existem nesta biblioteca.</param>
/// <param name="GamesNotFound">Nomes dos jogos do arquivo que não estão nesta biblioteca (ficam de fora; dá pra importar de novo depois de instalar/escanear).</param>
/// <param name="SessionsAdded">Sessões novas gravadas.</param>
/// <param name="SessionsSkipped">Sessões que já existiam (mesmo jogo, início e fim).</param>
/// <param name="CampaignsAdded">Campanhas novas gravadas.</param>
/// <param name="CampaignsSkipped">Campanhas que já existiam.</param>
public sealed record HistoryImportResult(
    int GamesMatched,
    IReadOnlyList<string> GamesNotFound,
    int SessionsAdded,
    int SessionsSkipped,
    int CampaignsAdded,
    int CampaignsSkipped);
