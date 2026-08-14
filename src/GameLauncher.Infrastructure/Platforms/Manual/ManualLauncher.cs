using System.Diagnostics;
using GameLauncher.Core.Entities;
using GameLauncher.Core.Interfaces;

namespace GameLauncher.Infrastructure.Platforms.Manual;

/// <summary>
/// Inicia jogos adicionados manualmente pelo usuário — sempre pelo
/// executável direto, já que não há nenhum client/plataforma envolvido.
/// </summary>
public class ManualLauncher : IGameLauncher
{
    public Platform Platform => Platform.Manual;

    public event EventHandler<string>? LaunchStatusChanged;

    public void Launch(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            throw new InvalidOperationException(
                $"Executável de '{game.Name}' não encontrado em '{game.ExecutablePath}'.");

        Process.Start(new ProcessStartInfo
        {
            FileName = game.ExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath),
            UseShellExecute = true,
        });
    }
}
