namespace Penguin.Core.Entities;

/// <summary>
/// Etiqueta que o usuário cria pra organizar screenshots (ex.: "boss
/// fight", "paisagem"), com uma cor própria. Uma screenshot pode ter
/// várias tags; a ligação fica numa tabela à parte (ver ITagRepository).
/// </summary>
public class Tag
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Único sem diferenciar maiúsculas de minúsculas.</summary>
    public required string Name { get; set; }

    /// <summary>Cor no formato "#RRGGBB".</summary>
    public required string Color { get; set; }
}
