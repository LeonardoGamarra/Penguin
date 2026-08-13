namespace GameLauncher.Core.Entities;

/// <summary>
/// Representa um jogo instalado, independente da plataforma de origem.
/// </summary>
public class Game
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public required string Name { get; set; }

    public required Platform Platform { get; set; }

    /// <summary>Identificador do jogo dentro da plataforma de origem (ex.: AppId da Steam).</summary>
    public required string PlatformGameId { get; set; }

    /// <summary>Caminho completo do executável, usado para localizar o jogo e montar a capa/ícone.</summary>
    public string? ExecutablePath { get; set; }

    /// <summary>Nome do processo (sem caminho, ex.: "csgo.exe") usado pelo ProcessWatcher para detectar sessões.</summary>
    public string? ProcessName { get; set; }

    public string? CoverImagePath { get; set; }

    public DateTime InstalledAt { get; set; } = DateTime.UtcNow;
}
