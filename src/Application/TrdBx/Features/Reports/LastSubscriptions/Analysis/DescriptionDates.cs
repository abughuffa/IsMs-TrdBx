using System.Text.RegularExpressions;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;

/// <summary>
/// Reads the start and end dates written in a subscription description. They are written yyyy-mm-dd after
/// "من" / "حتى" (uploaded records) or "بدءًا بـ" / "وانتهاءً بـ" (SubscriptionDescriptions). Older texts, still found in
/// backups and in databases that were not converted, use (dd-mm-yyyy) or m/d/yyyy.
/// Other formats are not read.
/// </summary>
public static partial class DescriptionDates
{
    [GeneratedRegex(@"(?:من|بدءًا بـ) (?:التاريخ )?\(?\u200E?(\d{4})-(\d{2})-(\d{2})")]
    private static partial Regex StartYearMonthDay();

    [GeneratedRegex(@"(?:حتى|وانتهاءً بـ) (?:التاريخ )?\(?\u200E?(\d{4})-(\d{2})-(\d{2})")]
    private static partial Regex EndYearMonthDay();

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
        return (Read(description, StartYearMonthDay(), StartDayMonthYear(), StartMonthDayYear()),
                Read(description, EndYearMonthDay(), EndDayMonthYear(), EndMonthDayYear()));
    }

    private static DateOnly? Read(string text, Regex yearMonthDay, Regex dayMonthYear, Regex monthDayYear)
    {
        var m = yearMonthDay.Match(text);
        if (m.Success) return Make(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
        m = dayMonthYear.Match(text);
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
