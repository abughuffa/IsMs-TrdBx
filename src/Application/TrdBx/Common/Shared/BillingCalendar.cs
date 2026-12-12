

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
}

public static class Descriptions
{
    public static string FirstYear(SubPackage p)  => $"دورة أول اشتراك {Packages.Label(p)} لمدة سنة من تاريخ التركيب.";
    public static string Partial(SubPackage p)    => $"دورة اشتراك {Packages.Label(p)} جزئية من تاريخ التنفيد حتى اخر يوم بالسنة الحالية.";
    public static string FromSettlement(SubPackage p) => $"دورة اشتراك {Packages.Label(p)} من تاريخ التنفيذ حتى تاريخ معالجة القيمة.";
    public static string Accrued(SubPackage p)    => $"قيمة اشتراك {Packages.Label(p)} مستحق حتى تاريخ التنفيذ.";
    public static string Truncated(SubPackage p)  => $"إنهاء اشتراك {Packages.Label(p)} غير مسدد بتاريخ التنفيذ.";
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
    public static int Days(Subscription s) => BillingCalendar.DaysBetween(s.SsDate, s.SeDate);
}