using System.Globalization;

namespace Recipe_book.Helpers.Converters;

/// <summary>Rating 0 means "not rated": shows "לא דורג" instead of 0.</summary>
public class RatingTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is double rating && rating > 0 ? rating.ToString("0.#", culture) : "לא דורג";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
