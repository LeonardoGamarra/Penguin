using Penguin.App.Infrastructure;

namespace Penguin.App.ViewModels;

/// <summary>Item de exibição do seletor de tema (Configurações) -- mesma ideia de ScreenshotCaptureModeOption.</summary>
public record ThemeOption(string Label, AppTheme Theme)
{
    public override string ToString() => Label;
}
