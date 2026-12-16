#nullable enable
using System;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.UnitTests.TrdBx.BillingData;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Billing;

public class BillingCalendarTests
{
    [TestCase(2024, 366)]
    [TestCase(2025, 365)]
    [TestCase(2100, 365)]
    public void DaysInYear_CountsLeapYears(int year, int expected) =>
        BillingCalendar.DaysInYear(year).Should().Be(expected);

    [Test]
    public void DaysBetween_IsEndMinusStart() =>
        BillingCalendar.DaysBetween(D(2025, 7, 1), D(2025, 12, 31)).Should().Be(183);

    [TestCase(3, 31, DateRelation.Before)]
    [TestCase(7, 1, DateRelation.On)]
    [TestCase(12, 31, DateRelation.After)]
    public void Relate_ComparesPeriodEndWithTaskDate(int month, int day, DateRelation expected) =>
        BillingCalendar.Relate(D(2025, month, day), D(2025, 7, 1)).Should().Be(expected);

    [Test]
    public void DailyRate_DividesByTheDaysOfTheYear()
    {
        BillingCalendar.DailyRate(365m, 2025).Should().Be(1m);
        BillingCalendar.DailyRate(366m, 2024).Should().Be(1m);
    }

    [Test]
    public void DailyRateForSpan_RejectsAnEmptyPeriod()
    {
        var act = () => BillingCalendar.DailyRateForSpan(100m, D(2025, 7, 1), D(2025, 7, 1));
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void LastDayOfYear_And_StartOfNextYear()
    {
        BillingCalendar.LastDayOfYear(D(2025, 7, 1)).Should().Be(D(2025, 12, 31));
        BillingCalendar.StartOfNextYear(D(2025, 7, 1)).Should().Be(D(2026, 1, 1));
        BillingCalendar.IsLastDayOfYear(D(2025, 12, 31)).Should().BeTrue();
    }
}

public class PackagesTests
{
    [TestCase(UStatus.InstalledActive, true)]
    [TestCase(UStatus.InstalledActiveGprs, true)]
    [TestCase(UStatus.InstalledActiveHosting, true)]
    [TestCase(UStatus.InstalledInactive, false)]
    [TestCase(UStatus.New, false)]
    [TestCase(UStatus.Reserved, false)]
    [TestCase(UStatus.Recovered, false)]
    [TestCase(UStatus.Lost, false)]
    public void IsActive_OnlyTheThreeInstalledActiveStatuses(UStatus status, bool expected) =>
        Packages.IsActive(status).Should().Be(expected);

    [TestCase(SubPackage.Active, UStatus.InstalledActive, SubPackageFees.FullFees)]
    [TestCase(SubPackage.ActiveGprs, UStatus.InstalledActiveGprs, SubPackageFees.GprsFees)]
    [TestCase(SubPackage.ActiveHosting, UStatus.InstalledActiveHosting, SubPackageFees.HostFees)]
    public void PackageStatusAndFees_MapBothWays(SubPackage package, UStatus status, SubPackageFees fees)
    {
        Packages.StatusOf(package).Should().Be(status);
        Packages.FromStatus(status).Should().Be(package);
        Packages.FeesOf(package).Should().Be(fees);
        Packages.FromFees(fees).Should().Be(package);
    }

    [Test]
    public void FromStatus_RejectsAStatusWithoutAPackage()
    {
        var act = () => Packages.FromStatus(UStatus.InstalledInactive);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Test]
    public void FeeFor_ActiveIsGprsPlusHost()
    {
        var price = Price(gprs: 100m, host: 265m);

        Packages.FeeFor(price, SubPackage.ActiveGprs).Should().Be(100m);
        Packages.FeeFor(price, SubPackage.ActiveHosting).Should().Be(265m);
        Packages.FeeFor(price, SubPackage.Active).Should().Be(365m);
    }
}

public class PeriodsTests
{
    [Test]
    public void Current_IsNull_WhenTheUnitHasNoPeriods() =>
        Periods.Current(Unit(UStatus.InstalledActive), D(2025, 7, 1)).Should().BeNull();

    [Test]
    public void Current_PrefersThePeriodInForceOnTheTaskDate()
    {
        var unit = Unit(UStatus.InstalledActive, periods:
        [
            Period(1, D(2024, 1, 1), D(2024, 12, 31), 1m),
            Period(2, D(2025, 1, 1), D(2025, 12, 31), 1m),
            Period(3, D(2026, 1, 1), D(2026, 12, 31), 1m)
        ]);

        Periods.Current(unit, D(2025, 7, 1))!.Id.Should().Be(2);
    }

    [Test]
    public void Current_FallsBackToTheLatestPeriodThatStartedBeforeTheTaskDate()
    {
        var unit = Unit(UStatus.InstalledActive, periods:
        [
            Period(1, D(2024, 1, 1), D(2024, 12, 31), 1m),
            Period(2, D(2025, 1, 1), D(2025, 3, 31), 1m)
        ]);

        Periods.Current(unit, D(2025, 7, 1))!.Id.Should().Be(2);
    }

    [Test]
    public void Current_TreatsThePeriodEndAsExclusive()
    {
        var unit = Unit(UStatus.InstalledActive, periods: [Period(1, D(2025, 1, 1), D(2025, 7, 1), 1m)]);

        // Not in force on its end date, but still the latest period.
        Periods.Current(unit, D(2025, 7, 1))!.Id.Should().Be(1);
    }

    [Test]
    public void IsInvoiced_FollowsTheServiceLogBilledFlag()
    {
        Period(1, D(2025, 1, 1), D(2025, 12, 31), 1m, billed: true).IsInvoiced().Should().BeTrue();
        Period(1, D(2025, 1, 1), D(2025, 12, 31), 1m, billed: false).IsInvoiced().Should().BeFalse();
    }
}
