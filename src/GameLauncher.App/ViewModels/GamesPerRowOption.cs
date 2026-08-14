namespace GameLauncher.App.ViewModels;

/// <summary>
/// Item de exibição pro seletor "Jogos por linha" — os valores de
/// TileWidth foram calibrados pelo usuário testando com a janela
/// maximizada, então são fixos, não calculados dinamicamente.
/// </summary>
public record GamesPerRowOption(string Label, double TileWidth)
{
    public override string ToString() => Label;
}
