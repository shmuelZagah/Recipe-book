using System.Globalization;

namespace Recipe_book.Helpers.Converters;

/// <summary>DateTime? to a short Hebrew "how long ago" text. "עוד לא הוכן" when there is no date.</summary>
public class TimeAgoConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DateTime date) return "עוד לא הוכן";

        int days = Math.Max(0, (int)(DateTime.Today - date.Date).TotalDays);

        return days switch
        {
            0 => "היום",
            1 => "אתמול",
            < 14 => $"לפני {days} ימים",
            < 60 => $"לפני {days / 7} שבועות",
            < 730 => Months(days / 30),
            _ => $"לפני {days / 365} שנים"
        };
    }

    private static string Months(int months) => months switch
    {
        <= 1 => "לפני חודש",
        2 => "לפני חודשיים",
        _ => $"לפני {months} חודשים"
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
