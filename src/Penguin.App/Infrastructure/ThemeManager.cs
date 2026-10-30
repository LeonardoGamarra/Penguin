using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Penguin.App.Infrastructure;

/// <summary>Tema escolhido pelo usuário. <see cref="System"/> acompanha o modo claro/escuro do Windows.</summary>
public enum AppTheme
{
    Dark,
    Light,
    Cream,
    System,
}

/// <summary>
/// Troca o tema do app em tempo de execução: cada tema é um dicionário de cores (Themes\*.xaml) com as mesmas chaves
/// (Brush.*, Color.*), e as telas usam DynamicResource, então trocar o dicionário atualiza tudo na hora.
/// "Seguir o Windows" escolhe Claro ou Escuro conforme a configuração de aplicativos do Windows e reage quando ela muda.
/// </summary>
public static class ThemeManager
{
    private static AppTheme _selected = AppTheme.Dark;
    private static bool _watchingSystem;

    /// <summary>O que o usuário escolheu (pode ser "Seguir o Windows").</summary>
    public static AppTheme Selected => _selected;

    /// <summary>O tema que está de fato aplicado (nunca <see cref="AppTheme.System"/>).</summary>
    public static AppTheme Effective { get; private set; } = AppTheme.Dark;

    public static event EventHandler? EffectiveThemeChanged;

    /// <summary>Aplica a escolha do usuário (e passa a acompanhar o Windows se for "Seguir o Windows").</summary>
    public static void Apply(AppTheme selected)
    {
        _selected = selected;
        ApplyEffective(Resolve(selected));

        if (selected == AppTheme.System && !_watchingSystem)
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            _watchingSystem = true;
        }
        else if (selected != AppTheme.System && _watchingSystem)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _watchingSystem = false;
        }
    }

    public static AppTheme Parse(string? value) =>
        Enum.TryParse<AppTheme>(value, ignoreCase: true, out var theme) ? theme : AppTheme.Dark;

    private static AppTheme Resolve(AppTheme selected) =>
        selected == AppTheme.System ? (WindowsUsesLightApps() ? AppTheme.Light : AppTheme.Dark) : selected;

    /// <summary>Configurações > Personalização > Cores > "Escolha seu modo padrão de aplicativo" (1 = claro).</summary>
    private static bool WindowsUsesLightApps()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color) || _selected != AppTheme.System)
            return;

        // O evento vem de outra thread.
        Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_selected == AppTheme.System)
                ApplyEffective(Resolve(AppTheme.System));
        }));
    }

    private static void ApplyEffective(AppTheme effective)
    {
        var application = Application.Current;
        if (application is null)
            return;

        var changed = effective != Effective;
        var dictionary = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{effective}.xaml", UriKind.Absolute) };

        // O dicionário do tema é sempre o primeiro (ver App.xaml); trocar o item atualiza todos os DynamicResource.
        var merged = application.Resources.MergedDictionaries;
        if (merged.Count > 0)
            merged[0] = dictionary;
        else
            merged.Add(dictionary);

        Effective = effective;
        RefreshIcons(application);

        if (changed)
            EffectiveThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Os ícones vetoriais (Icon.*) têm traço na cor do texto, mas um DrawingImage já usado não repinta sozinho quando o tema
    /// muda: cada ícone é clonado com o traço no pincel do tema novo e o recurso é substituído (as telas usam DynamicResource,
    /// então os Image trocam na hora).
    /// </summary>
    private static void RefreshIcons(Application application)
    {
        if (application.Resources["Brush.Text"] is not System.Windows.Media.Brush text)
            return;

        var keys = application.Resources.Keys.OfType<string>()
            .Where(key => key.StartsWith("Icon.", StringComparison.Ordinal) && key != "Icon.Pen")
            .ToList();

        foreach (var key in keys)
        {
            if (application.Resources[key] is not System.Windows.Media.DrawingImage image)
                continue;

            var copy = (System.Windows.Media.DrawingImage)image.Clone();
            if (copy.Drawing is { } drawing)
                Recolor(drawing, text);

            application.Resources[key] = copy;
        }
    }

    private static void Recolor(System.Windows.Media.Drawing drawing, System.Windows.Media.Brush brush)
    {
        switch (drawing)
        {
            case System.Windows.Media.DrawingGroup group:
                foreach (var child in group.Children)
                    Recolor(child, brush);
                break;
            case System.Windows.Media.GeometryDrawing { Pen: { } pen } geometry:
                var colored = pen.Clone();
                colored.Brush = brush;
                geometry.Pen = colored;
                break;
        }
    }
}
