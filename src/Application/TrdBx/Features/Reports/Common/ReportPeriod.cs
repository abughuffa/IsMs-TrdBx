namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>
/// Renewal window of a report. Checks are always evaluated as of today; the period only decides
/// which subscriptions count as due (ending between today and the period end).
/// </summary>
public enum ReportPeriod
{
    Today = 0,
    ThisWeek = 1,
    ThisMonth = 2,
    ThisYear = 3
}

public static class ReportPeriods
{
    /// <summary>The week runs Saturday to Friday.</summary>
    public const DayOfWeek LastDayOfWeek = DayOfWeek.Friday;

    public static DateOnly EndOf(ReportPeriod period, DateOnly today) => period switch
    {
        ReportPeriod.Today => today,
        ReportPeriod.ThisWeek => today.AddDays(((int)LastDayOfWeek - (int)today.DayOfWeek + 7) % 7),
        ReportPeriod.ThisMonth => new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month)),
        ReportPeriod.ThisYear => new DateOnly(today.Year, 12, 31),
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null)
    };

    /// <summary>Lower-case phrase used in states and notes, for example "this month".</summary>
    public static string Phrase(ReportPeriod period) => period switch
    {
        ReportPeriod.Today => "today",
        ReportPeriod.ThisWeek => "this week",
        ReportPeriod.ThisMonth => "this month",
        ReportPeriod.ThisYear => "this year",
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null)
    };

    /// <summary>Token used in file names, for example "ThisMonth".</summary>
    public static string FileToken(ReportPeriod period) => period.ToString();

    /// <summary>First day of the period: today, Saturday of this week, the 1st of the month, or 1 January.</summary>
    public static DateOnly StartOf(ReportPeriod period, DateOnly today) => period switch
    {
        ReportPeriod.Today => today,
        ReportPeriod.ThisWeek => EndOf(period, today).AddDays(-6),
        ReportPeriod.ThisMonth => new DateOnly(today.Year, today.Month, 1),
        ReportPeriod.ThisYear => new DateOnly(today.Year, 1, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, null)
    };

    /// <summary>Phrase for an optional period used as a date range; null means all dates.</summary>
    public static string Phrase(ReportPeriod? period) => period is { } p ? Phrase(p) : "all dates";

    /// <summary>File name token for an optional period; null means all dates.</summary>
    public static string FileToken(ReportPeriod? period) => period is { } p ? FileToken(p) : "AllDates";
}
