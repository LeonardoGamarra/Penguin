using Penguin.Core.Entities;

namespace Penguin.App.ViewModels;

/// <summary>
/// Nome "de marca" de cada plataforma pra exibir na UI -- o enum Platform
/// tem valores em PascalCase pensados pro código (EpicGames, Gog, Ea), não
/// pro usuário ver. GOG e EA são siglas (ficariam "Gog"/"Ea" com
/// Enum.ToString()); Epic Games tem espaço no nome oficial.
/// </summary>
public static class PlatformDisplay
{
    public static string GetLabel(Platform platform) => platform switch
    {
        Platform.Steam => "Steam",
        Platform.EpicGames => "Epic Games",
        Platform.Gog => "GOG",
        Platform.Ea => "EA",
        Platform.Manual => Localization.Loc.Instance["Platform_Manual"],
        _ => platform.ToString(),
    };
}
