namespace GameLauncher.Infrastructure.Platforms.Steam;

/// <summary>
/// Nó de uma árvore VDF (formato "KeyValues" da Valve, usado em
/// libraryfolders.vdf e appmanifest_*.acf). Um nó ou é uma folha (string)
/// ou tem filhos nomeados.
/// </summary>
public class VdfNode
{
    public string? Value { get; set; }

    public Dictionary<string, VdfNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);

    public VdfNode? this[string key] => Children.TryGetValue(key, out var child) ? child : null;

    public string? GetString(string key) => this[key]?.Value;
}
