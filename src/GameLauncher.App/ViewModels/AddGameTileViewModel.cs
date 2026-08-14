namespace GameLauncher.App.ViewModels;

/// <summary>
/// Marcador vazio — representa o card "Adicionar Jogo" que fica sempre na
/// última posição da grade da biblioteca. Não carrega dado nenhum, só
/// existe pra ter um tipo diferente de GameViewModel que o WPF usa pra
/// escolher automaticamente o DataTemplate certo (ver LibraryView.xaml).
/// </summary>
public sealed class AddGameTileViewModel
{
    public static AddGameTileViewModel Instance { get; } = new();

    private AddGameTileViewModel() { }
}
