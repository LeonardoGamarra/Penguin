namespace Penguin.Core.Entities;

/// <summary>
/// Um screenshot capturado de um jogo — manual (atalho) ou automático
/// (intervalo). A imagem em si fica no disco; aqui só o metadado.
/// </summary>
public class Screenshot
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required Guid GameId { get; set; }

    public required DateTime TakenAt { get; set; }

    public required string FilePath { get; set; }

    /// <summary>Legenda opcional escrita pelo usuário -- null quando nunca foi definida (a maioria das screenshots).</summary>
    public string? Caption { get; set; }

    /// <summary>Marcada pelo usuário como um dos melhores momentos -- estrela na miniatura e chip "Favoritas" nas Memórias.</summary>
    public bool IsFavorite { get; set; }
}
