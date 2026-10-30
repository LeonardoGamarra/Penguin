using System.Windows;

namespace Penguin.App.Infrastructure;

/// <summary>
/// Marca um elemento da interface como alvo de um passo do tutorial (ver TutorialOverlay): o tour procura na
/// janela, pelo id, o elemento visível a destacar. Vários elementos podem ter o mesmo id (ex.: cada card da
/// biblioteca) -- vale o primeiro visível.
/// </summary>
public static class Tutorial
{
    public static readonly DependencyProperty TargetProperty =
        DependencyProperty.RegisterAttached("Target", typeof(string), typeof(Tutorial), new PropertyMetadata(null));

    public static string? GetTarget(DependencyObject element) => (string?)element.GetValue(TargetProperty);

    public static void SetTarget(DependencyObject element, string? value) => element.SetValue(TargetProperty, value);
}
