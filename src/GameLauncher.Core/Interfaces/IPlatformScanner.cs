using GameLauncher.Core.Entities;

namespace GameLauncher.Core.Interfaces;

/// <summary>
/// Descobre jogos instalados de uma plataforma específica (Steam, Epic, GOG, EA...).
/// Cada plataforma nova = uma nova implementação desta interface, sem
/// tocar em mais nada do sistema.
/// </summary>
public interface IPlatformScanner
{
    Platform Platform { get; }

    IReadOnlyList<Game> ScanInstalledGames();
}
