namespace Penguin.Core.Entities;

/// <summary>Configurações persistidas do app (não relacionadas a um jogo específico).</summary>
public class AppSettings
{
    public string? SteamGridDbApiKey { get; set; }

    /// <summary>Última ordenação escolhida na biblioteca (nome do LibrarySortOption) -- null cai no padrão (nome A-Z).</summary>
    public string? LibrarySort { get; set; }

    /// <summary>Último "jogos por linha" escolhido na biblioteca -- null (ou valor que não existe mais) cai no padrão, 6.</summary>
    public int? GamesPerRow { get; set; }

    /// <summary>Últimas cores livres (hex "#RRGGBB") escolhidas ao criar tags, mais recente primeiro, no máximo 3 -- reaparecem na paleta de nova tag.</summary>
    public List<string>? RecentCustomTagColors { get; set; }

    /// <summary>
    /// Código do idioma da interface ("pt-BR" ou "en-US") — controla tanto
    /// os textos da UI (ver Penguin.App.Localization.Loc) quanto o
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

    /// <summary>
    /// Pasta raiz onde as screenshots são salvas (uma subpasta por jogo
    /// dentro dela) -- null (nunca configurado) cai no padrão
    /// %LOCALAPPDATA%\Penguin\Screenshots (ver
    /// GameScreenshotService.GetDefaultScreenshotsRootDirectory). Trocar
    /// essa pasta não move sozinho as screenshots já salvas na pasta
    /// antiga -- isso é uma ação separada, explícita, pra não mexer em
    /// arquivo do usuário sem confirmação (ver MainViewModel.ChangeScreenshotsDirectory).
    /// </summary>
    public string? ScreenshotsDirectory { get; set; }

    /// <summary>
    /// Nome do valor do enum System.Windows.Input.Key ("F9", "F10", ...)
    /// -- guardado como texto (não o Core não pode referenciar WPF) pra
    /// evitar acoplar essa entidade de domínio a um tipo de UI. Null
    /// (nunca configurado) cai no padrão F9.
    /// </summary>
    public string? ScreenshotShortcutKey { get; set; }

    /// <summary>Flags do enum System.Windows.Input.ModifierKeys (None=0, Alt=1, Control=2, Shift=4, Windows=8). Null (nunca configurado) cai no padrão None.</summary>
    public int? ScreenshotShortcutModifiers { get; set; }

    /// <summary>Backup automático do banco (uma cópia por dia de uso, só as últimas ficam) -- null (nunca configurado) é tratado como ligado, o padrão do app.</summary>
    public bool? AutoBackupEnabled { get; set; }

    /// <summary>Tema da interface: "Dark", "Light", "Cream" ou "System" (segue o Windows) -- null (nunca configurado) é tratado como "Dark", o visual de antes dos temas.</summary>
    public string? Theme { get; set; }

    /// <summary>O tutorial de primeiro uso já foi mostrado (concluído ou dispensado) -- null/false = ainda não, abre sozinho na próxima vez que a janela aparecer.</summary>
    public bool? TutorialSeen { get; set; }

    /// <summary>Esconde a janela na bandeja depois de um tempo de jogo e a traz de volta quando o jogo fecha -- null (nunca configurado) é tratado como ligado.</summary>
    public bool? HideWindowWhilePlaying { get; set; }
}
