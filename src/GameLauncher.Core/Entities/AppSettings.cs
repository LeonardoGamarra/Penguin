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

    /// <summary>Se o screenshot automático (por intervalo) está ligado -- null (nunca configurado) é tratado como desligado, o padrão do app.</summary>
    public bool? AutoScreenshotEnabled { get; set; }

    /// <summary>
    /// Intervalo do screenshot automático, em segundos -- guardado em
    /// segundos (não minutos) pra caber tanto as opções normais ("5 min"
    /// = 300) quanto a de teste rápido ("5s (debug)" = 5) sem precisar de
    /// um campo por unidade. Null (nunca configurado) cai no padrão de
    /// 10 minutos (ver MainViewModel).
    /// </summary>
    public int? AutoScreenshotIntervalSeconds { get; set; }

    /// <summary>Qual técnica de captura usar (F9 manual e automática por intervalo) -- null (nunca configurado) cai no padrão Standard. Ver GameScreenshotService.CaptureMode.</summary>
    public ScreenshotCaptureMode? CaptureMode { get; set; }
}
