using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Penguin.App.Infrastructure;

/// <summary>
/// Altura do elemento -> CornerRadius de metade dessa altura (pílula de
/// verdade). Um CornerRadius fixo bem maior que a altura (ex.: 999) não
/// funciona: o WPF reduz cada raio proporcionalmente e as pontas ficam
/// elípticas, em formato de bola de futebol, em vez de semicírculos.
/// </summary>
public class HalfCornerRadiusConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        new CornerRadius(value is double height ? height / 2 : 0);

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
