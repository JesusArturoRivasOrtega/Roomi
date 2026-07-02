using System.Globalization;

namespace Roomi.Presentation.Shared.Converters;

/// <summary>
/// null → false, anything → true
/// </summary>
public class NullToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value != null && value.ToString() != string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Invierte un bool
/// </summary>
public class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b && !b;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b && !b;
}

/// <summary>
/// List.Count > 0 → true
/// </summary>
public class CountToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int count)
        {
            if (parameter is string s && int.TryParse(s, out int min))
                return count >= min;
            return count > 0;
        }
        return false;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public class Base64ImageSourceConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var base64 = value as string;
        if (string.IsNullOrWhiteSpace(base64)) return null;

        try
        {
            var commaIndex = base64.IndexOf(',');
            if (commaIndex >= 0)
                base64 = base64[(commaIndex + 1)..];

            var bytes = System.Convert.FromBase64String(base64);
            return ImageSource.FromStream(() => new MemoryStream(bytes));
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// null → AccentPurple border, non-null → Error border
/// </summary>
public class NullToBorderConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value != null && value.ToString() != string.Empty)
            return Color.FromArgb("#EF4444");
        return Color.FromArgb("#21262D");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Onboarding: currentIndex == parameterIndex → purple, else surface
/// </summary>
public class IndexColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int current && parameter != null &&
            int.TryParse(parameter.ToString(), out int index))
        {
            return current == index
                ? Color.FromArgb("#7C3AED")
                : Color.FromArgb("#21262D");
        }
        return Color.FromArgb("#21262D");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// HP int → progress 0..1, parameter is max HP (default 5)
/// </summary>
public class HpProgressConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        int max = 5;
        if (parameter is string s && int.TryParse(s, out var m) && m > 0) max = m;
        if (value is int hp) return Math.Clamp(hp / (double)max, 0d, 1d);
        return 1d;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// "X" → blue, "O" → purple, anything else → transparent
/// </summary>
public class SymbolColorConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var s = value as string;
        return s switch
        {
            "X" => Color.FromArgb("#3B82F6"),
            "O" => Color.FromArgb("#A855F7"),
            _ => Colors.Transparent,
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Memorama card state → color (verde si matched, azul si flipped, gris si oculta)
/// </summary>
public class CardStateColorConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        bool isFlipped = values.Length > 0 && values[0] is bool b1 && b1;
        bool isMatched = values.Length > 1 && values[1] is bool b2 && b2;

        if (isMatched) return Color.FromArgb("#10B981"); // verde
        if (isFlipped) return Color.FromArgb("#4F46E5");  // indigo
        return Color.FromArgb("#21262D"); // gris oscuro
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        targetTypes.Select(_ => Binding.DoNothing).ToArray();
}
