using System.Text.RegularExpressions;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;

/// <summary>
/// Reads the start and end dates written in a subscription description. Three formats are used in the data:
/// "من (dd-mm-yyyy) حتى (dd-mm-yyyy)", "من [التاريخ] m/d/yyyy حتى [التاريخ] m/d/yyyy"
/// and "بدءًا بـ (dd-mm-yyyy) وانتهاءً بـ (dd-mm-yyyy)" (SubscriptionDescriptions).
/// Other formats are not read.
/// </summary>
public static partial class DescriptionDates
{
    [GeneratedRegex(@"(?:من|بدءًا بـ) \((\d{2})-(\d{2})-(\d{4})\)")]
    private static partial Regex StartDayMonthYear();

    [GeneratedRegex(@"من (?:التاريخ )?(\d{1,2})/(\d{1,2})/(\d{4})")]
    private static partial Regex StartMonthDayYear();

    [GeneratedRegex(@"(?:حتى|وانتهاءً بـ) \((\d{2})-(\d{2})-(\d{4})\)")]
    private static partial Regex EndDayMonthYear();

    [GeneratedRegex(@"حتى (?:التاريخ )?(\d{1,2})/(\d{1,2})/(\d{4})")]
    private static partial Regex EndMonthDayYear();

    public static (DateOnly? Start, DateOnly? End) Parse(string? description)
    {
        if (string.IsNullOrEmpty(description)) return (null, null);
        return (Read(description, StartDayMonthYear(), StartMonthDayYear()),
                Read(description, EndDayMonthYear(), EndMonthDayYear()));
    }

    private static DateOnly? Read(string text, Regex dayMonthYear, Regex monthDayYear)
    {
        var m = dayMonthYear.Match(text);
        if (m.Success) return Make(m.Groups[3].Value, m.Groups[2].Value, m.Groups[1].Value);
        m = monthDayYear.Match(text);
        if (m.Success) return Make(m.Groups[3].Value, m.Groups[1].Value, m.Groups[2].Value);
        return null;
    }

    private static DateOnly? Make(string year, string month, string day)
    {
        int y = int.Parse(year, CultureInfo.InvariantCulture);
        int mo = int.Parse(month, CultureInfo.InvariantCulture);
        int d = int.Parse(day, CultureInfo.InvariantCulture);
        if (mo is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo)) return null;
        return new DateOnly(y, mo, d);
    }
}
