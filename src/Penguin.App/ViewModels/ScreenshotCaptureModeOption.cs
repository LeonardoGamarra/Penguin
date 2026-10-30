using Penguin.App.Infrastructure;
using Penguin.Core.Entities;

namespace Penguin.App.ViewModels;

/// <summary>
/// Item de exibição pro ComboBox de modo de captura — mesma ideia de AutoScreenshotIntervalOption, mas
/// com IsAvailable: o modo NVIDIA Overlay fica desativado (cinza, não selecionável) num PC que não tem como usá-lo.
/// </summary>
public sealed class ScreenshotCaptureModeOption : ObservableObject
{
    public ScreenshotCaptureModeOption(string label, ScreenshotCaptureMode mode)
    {
        Label = label;
        Mode = mode;
    }

    public string Label { get; }
    public ScreenshotCaptureMode Mode { get; }

    private bool _isAvailable = true;
    public bool IsAvailable
    {
        get => _isAvailable;
        set => SetField(ref _isAvailable, value);
    }

    public override string ToString() => Label;
}
