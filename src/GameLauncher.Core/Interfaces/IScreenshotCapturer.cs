namespace GameLauncher.Core.Interfaces;

/// <summary>
/// Sabe capturar a imagem de uma janela específica do Windows e salvá-la
/// em disco. Implementação concreta fica em Infrastructure (é P/Invoke +
/// System.Drawing, bem específico de plataforma).
/// </summary>
public interface IScreenshotCapturer
{
    /// <summary>
    /// Captura a janela identificada por <paramref name="windowHandle"/> e
    /// salva como PNG em <paramref name="outputFilePath"/>. Retorna false
    /// se a janela não existe/não está visível (ex.: jogo minimizado numa
    /// forma que a API não enxerga, ou já fechou).
    /// </summary>
    bool CaptureWindow(IntPtr windowHandle, string outputFilePath);
}
