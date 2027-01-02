

using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Shared;

public enum DateRelation { Before, On, After }

public static class BillingCalendar
{
    public static int DaysInYear(int year) => DateTime.IsLeapYear(year) ? 366 : 365;
    public static int DaysBetween(DateOnly s, DateOnly e) => e.DayNumber - s.DayNumber;
    public static DateRelation Relate(DateOnly periodEnd, DateOnly taskDate) =>
        periodEnd < taskDate ? DateRelation.Before
        : periodEnd == taskDate ? DateRelation.On
        : DateRelation.After;

    public static DateOnly StartOfNextYear(DateOnly d) => new(d.Year + 1, 1, 1);
    public static DateOnly LastDayOfYear(DateOnly d) => new(d.Year, 12, 31);
    public static bool IsLastDayOfYear(DateOnly d) => d == LastDayOfYear(d);

    public static decimal DailyRate(decimal annualFee, int year) => annualFee / DaysInYear(year);
    public static decimal DailyRateForSpan(decimal annualFee, DateOnly start, DateOnly end)
    {
        var days = DaysBetween(start, end);
        if (days <= 0) throw new ArgumentOutOfRangeException(nameof(end), end, "A period must cover at least one day.");
        return annualFee / days;
    }

    /// <summary>Last paid day of a renewal: a year after the last period, or the end of the task date's year.</summary>
    public static DateOnly RenewalEnd(DateOnly lastPeriodEnd, DateOnly taskDate, bool annual) =>
        annual ? lastPeriodEnd.AddYears(1) : LastDayOfYear(taskDate);

    /// <summary>
    /// Whether an expired subscription can be renewed for one year: not when that year would already be over,
    /// and not before it expires.
    /// </summary>
    public static bool AnnualRenewalApplies(DateOnly lastPeriodEnd, DateOnly today) =>
        lastPeriodEnd < today && lastPeriodEnd.AddYears(1) >= today;

    /// <summary>
    /// Daily fee of a renewal, whose end date is a paid day. An annual renewal costs exactly the annual
    /// fee, also when it includes 29 February.
    /// </summary>
    public static decimal RenewalRate(decimal annualFee, DateOnly start, DateOnly end, bool annual) =>
        annual ? DailyRateForSpan(annualFee, start, end.AddDays(1)) : DailyRate(annualFee, start.Year);
}

public static class Packages
{
    public static bool IsActive(UStatus s) =>
        s is UStatus.InstalledActiveGprs or UStatus.InstalledActiveHosting or UStatus.InstalledActive;

    public static UStatus StatusOf(SubPackage p) => p switch
    {
        SubPackage.ActiveGprs     => UStatus.InstalledActiveGprs,
        SubPackage.ActiveHosting  => UStatus.InstalledActiveHosting,
        SubPackage.Active         => UStatus.InstalledActive,
        _ => throw new ArgumentOutOfRangeException(nameof(p))
    };

    public static SubPackage FromStatus(UStatus s) => s switch
    {
        UStatus.InstalledActiveGprs    => SubPackage.ActiveGprs,
        UStatus.InstalledActiveHosting => SubPackage.ActiveHosting,
        UStatus.InstalledActive        => SubPackage.Active,
        _ => throw new ArgumentOutOfRangeException(nameof(s), s, "Only an active status carries a package.")
    };

    public static SubPackageFees FeesOf(SubPackage p) => p switch
    {
        SubPackage.ActiveGprs    => SubPackageFees.GprsFees,
        SubPackage.ActiveHosting => SubPackageFees.HostFees,
        SubPackage.Active        => SubPackageFees.FullFees,
        _ => throw new ArgumentOutOfRangeException(nameof(p))
    };

    public static SubPackage FromFees(SubPackageFees f) => f switch
    {
        SubPackageFees.GprsFees => SubPackage.ActiveGprs,
        SubPackageFees.HostFees => SubPackage.ActiveHosting,
        SubPackageFees.FullFees => SubPackage.Active,
        _ => throw new ArgumentOutOfRangeException(nameof(f))
    };

    public static decimal FeeFor(CPrice cp, SubPackage p) => p switch
    {
        SubPackage.ActiveGprs    => cp.Gprs,
        SubPackage.ActiveHosting => cp.Host,
        SubPackage.Active        => cp.Gprs + cp.Host,
        _ => throw new ArgumentOutOfRangeException(nameof(p))
    };

    public static string Label(SubPackage p) => p switch
    {
        SubPackage.ActiveGprs    => "ف1",
        SubPackage.ActiveHosting => "ف2",
        SubPackage.Active        => "ف3",
        _ => throw new ArgumentOutOfRangeException(nameof(p))
    };
}

public static class Periods
{
    public static Subscription? Current(TrackingUnit unit, DateOnly taskDate)
    {
        var all = unit.Subscriptions;
        if (all is null || all.Count == 0) return null;

        var inForce = all
            .Where(s => s.SsDate <= taskDate && taskDate < s.SeDate)
            .OrderByDescending(s => s.SsDate)
            .FirstOrDefault();
        if (inForce is not null) return inForce;

        return all
            .Where(s => s.SsDate <= taskDate)
            .OrderByDescending(s => s.SeDate)
            .ThenByDescending(s => s.Id)
            .FirstOrDefault();
    }

    public static bool IsInvoiced(this Subscription s) => s.ServiceLog?.IsBilled ?? false;
    /// <summary>The first day after the paid days of the period.</summary>
    public static DateOnly PaidUntil(this Subscription s) => s.EndDateIncluded ? s.SeDate.AddDays(1) : s.SeDate;
}