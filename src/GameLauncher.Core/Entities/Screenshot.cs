namespace GameLauncher.Core.Entities;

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
}
