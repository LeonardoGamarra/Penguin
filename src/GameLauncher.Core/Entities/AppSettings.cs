namespace GameLauncher.Core.Entities;

/// <summary>Configurações persistidas do app (não relacionadas a um jogo específico).</summary>
public class AppSettings
{
    public string? SteamGridDbApiKey { get; set; }

    /// <summary>
    /// Código do idioma da interface ("pt-BR" ou "en-US") — controla tanto
    /// os textos da UI (ver GameLauncher.App.Localization.Loc) quanto o
    /// idioma pedido à Steam Store API pras descrições dos jogos. Null
    /// (nunca configurado ainda) é tratado como "pt-BR", o padrão do app.
    /// </summary>
    public string? Language { get; set; }
}
