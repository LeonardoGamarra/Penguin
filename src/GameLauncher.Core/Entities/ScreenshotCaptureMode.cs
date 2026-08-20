namespace GameLauncher.Core.Entities;

/// <summary>
/// Qual técnica usar pra tirar screenshot -- a mesma escolha vale tanto
/// pro atalho manual (F9) quanto pra captura automática por intervalo
/// (ver GameScreenshotService.CaptureMode e AppSettings.CaptureMode).
/// </summary>
public enum ScreenshotCaptureMode
{
    /// <summary>
    /// BitBlt via GDI a partir da janela do jogo (GdiScreenshotCapturer).
    /// Funciona bem na maioria dos casos, mas pode ficar preso no mesmo
    /// frame em fullscreen exclusivo (ver Game.AutoScreenshotStaleWarning)
    /// -- o compositor do Windows não compõe nada nesse modo, e é dele
    /// que essa técnica depende.
    /// </summary>
    Standard,

    /// <summary>
    /// Simula o atalho de screenshot do NVIDIA Overlay (Alt+F1) e
    /// reaproveita o PNG que a própria NVIDIA salva (NvidiaOverlayScreenshotCapturer).
    /// Não sofre da limitação de fullscreen exclusivo -- a captura
    /// acontece no nível do driver da GPU, direto no framebuffer, sem
    /// depender do compositor. Só funciona com GPU NVIDIA e o Overlay
    /// (GeForce Experience / app NVIDIA) habilitado com o atalho padrão
    /// (Alt+F1).
    /// </summary>
    Nvidia,
}
