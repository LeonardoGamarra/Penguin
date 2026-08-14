using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace GameLauncher.App.Infrastructure;

/// <summary>Visible quando o valor não é nulo (ex.: mostrar a capa quando ela existe).</summary>
public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>O inverso — visible quando o valor é nulo (ex.: mostrar o placeholder quando não há capa).</summary>
public class NullToVisibilityInvertedConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visible quando o bool é false — o inverso do BooleanToVisibilityConverter embutido do WPF.</summary>
public class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Multiplica um double por uma proporção (ex.: largura do card -> altura
/// dele, mantendo proporção 2:3 de capa de jogo). ConverterParameter é a
/// proporção, ex. "1.5".
/// </summary>
public class RatioConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var ratio = parameter is string s && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var r) ? r : 1.0;
        return value is double d ? d * ratio : 0.0;
    }

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
