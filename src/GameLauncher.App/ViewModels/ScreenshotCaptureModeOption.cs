using GameLauncher.Core.Entities;

namespace GameLauncher.App.ViewModels;

/// <summary>Item de exibição pro ComboBox de modo de captura — mesma ideia de AutoScreenshotIntervalOption.</summary>
public record ScreenshotCaptureModeOption(string Label, ScreenshotCaptureMode Mode)
{
    public override string ToString() => Label;
}
