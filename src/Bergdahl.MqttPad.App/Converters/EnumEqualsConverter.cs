using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Bergdahl.MqttPad.App.Converters;

/// <summary>
/// Converts an enum value to true when it equals the member named in ConverterParameter, and back.
/// Used to bind a group of toggle buttons, radio buttons or tabs to one enum property.
/// </summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public static EnumEqualsConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Enum && parameter is string name && string.Equals(value.ToString(), name, StringComparison.Ordinal);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true && parameter is string name)
        {
            var enumType = Nullable.GetUnderlyingType(targetType) ?? targetType;
            return Enum.Parse(enumType, name);
        }

        // Unchecking one option doesn't select another, so leave the source alone.
        return BindingOperations.DoNothing;
    }
}
