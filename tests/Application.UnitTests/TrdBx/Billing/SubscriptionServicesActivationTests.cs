#nullable enable
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.UnitTests.TrdBx.BillingData;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Billing;

/// <summary>
/// ActivateAsync / ActivateGprsAsync / ActivateHostingAsync (BLogic Activate*AsyncMethod matrices
/// and formula.txt). Prices: Gprs 100 + Host 265, so in 2025 Active costs 1 a day.
/// </summary>
public class SubscriptionServicesActivationTests
{
    private static readonly System.DateOnly TaskDate = D(2025, 7, 1);
    private readonly SubscriptionServices _sut = new();

    [TestCase(UStatus.New)]
    [TestCase(UStatus.Reserved)]
    public async Task NewOrReservedUnit_GetsAFirstYearPeriod(UStatus status)
    {
        var result = await _sut.ActivateAsync(Unit(status), TaskDate, Price(), CancellationToken.None);

        result.IsAllowed.Should().BeTrue();
        result.Unit!.NewStatus.Should().Be(UStatus.InstalledActive);

        var line = result.Unit.SubscriptionActions.Should().ContainSingle().Subject;
        line.Type.Should().Be(TakenActionType.CreateNew);
        line.SsDate.Should().Be(TaskDate);
        line.SeDate.Should().Be(D(2026, 7, 1));
        line.LastPaidFees.Should().Be(SubPackageFees.FullFees);
        line.DailyFee.Should().Be(1m);
        line.ServiceLogIsBilled.Should().BeFalse();
    }

    [Test]
    public async Task UnitNotOnWialon_IsAddedThenActivated()
    {
        var result = await _sut.ActivateAsync(Unit(UStatus.New, onWialon: false), TaskDate, Price(), CancellationToken.None);

        result.Unit!.WialonTaskActions.Select(t => t.WialonAPIAction).Should()
            .Equal(WialonAPIAction.AddToWialon, WialonAPIAction.ActivateOnWialon);
    }

    [Test]
    public async Task HostingOnAUnitAlreadyOnWialon_IsCheckedThenDeactivated()
    {
        var result = await _sut.ActivateHostingAsync(Unit(UStatus.Reserved, onWialon: true), TaskDate, Price(), CancellationToken.None);

        result.Unit!.NewStatus.Should().Be(UStatus.InstalledActiveHosting);
        result.Unit.SubscriptionActions.Single().DailyFee.Should().Be(265m / 365m);
        result.Unit.WialonTaskActions.Select(t => t.WialonAPIAction).Should()
            .Equal(WialonAPIAction.CheckOnWialon, WialonAPIAction.DeactivateOnWialon);
    }

    [Test]
    public async Task Gprs_UsesTheGprsFee()
    {
        var result = await _sut.ActivateGprsAsync(Unit(UStatus.New), TaskDate, Price(), CancellationToken.None);

        result.Unit!.NewStatus.Should().Be(UStatus.InstalledActiveGprs);
        result.Unit.SubscriptionActions.Single().LastPaidFees.Should().Be(SubPackageFees.GprsFees);
        result.Unit.SubscriptionActions.Single().DailyFee.Should().Be(100m / 365m);
        result.Unit.WialonTaskActions.Last().WialonAPIAction.Should().Be(WialonAPIAction.ActivateOnWialon);
    }

    [Test]
    public async Task LeapYear_DividesTheFeeBy366()
    {
        var result = await _sut.ActivateAsync(Unit(UStatus.InstalledInactive), D(2024, 3, 1), Price(gprs: 100m, host: 266m), CancellationToken.None);

        result.Unit!.SubscriptionActions.Single().DailyFee.Should().Be(1m);
    }

    [TestCase(UStatus.InstalledActive)]
    public async Task AlreadyOnTheSamePackage_IsRejected(UStatus status)
    {
        var result = await _sut.ActivateAsync(Unit(status), TaskDate, Price(), CancellationToken.None);

        result.IsAllowed.Should().BeFalse();
        result.RejectReason.Should().Contain("already active");
    }

    [Test]
    public async Task InactiveUnitWithoutPeriods_GetsAPartialPeriodToTheEndOfTheYear()
    {
        var result = await _sut.ActivateAsync(Unit(UStatus.InstalledInactive), TaskDate, Price(), CancellationToken.None);

        var line = result.Unit!.SubscriptionActions.Should().ContainSingle().Subject;
        line.SsDate.Should().Be(TaskDate);
        line.SeDate.Should().Be(D(2025, 12, 31));
    }

    [Test]
    public async Task ActiveUnitWithAnExpiredPeriod_PaysTheAccruedDaysThenGetsAPartialPeriod()
    {
        var unit = Unit(UStatus.InstalledActiveGprs,
            periods: [Period(10, D(2025, 1, 1), D(2025, 3, 31), 0.5m, SubPackageFees.GprsFees)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.SubscriptionActions.Should().HaveCount(2);
        var accrued = result.Unit.SubscriptionActions[0];
        accrued.Type.Should().Be(TakenActionType.CreateNew);
        accrued.SsDate.Should().Be(D(2025, 3, 31));
        accrued.SeDate.Should().Be(TaskDate);
        accrued.DailyFee.Should().Be(0.5m);
        accrued.LastPaidFees.Should().Be(SubPackageFees.GprsFees);
        accrued.ServiceLogIsBilled.Should().BeFalse();

        var partial = result.Unit.SubscriptionActions[1];
        partial.SsDate.Should().Be(TaskDate);
        partial.SeDate.Should().Be(D(2025, 12, 31));
        partial.LastPaidFees.Should().Be(SubPackageFees.FullFees);
    }

    [Test]
    public async Task InactiveUnitWithAnExpiredPeriod_GetsNoAccruedLine()
    {
        var unit = Unit(UStatus.InstalledInactive,
            periods: [Period(10, D(2025, 1, 1), D(2025, 3, 31), 0.5m, SubPackageFees.GprsFees)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.SubscriptionActions.Should().ContainSingle()
            .Which.SeDate.Should().Be(D(2025, 12, 31));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RunningPeriod_IsSettled_AndTheNewPeriodInheritsTheBilledFlag(bool billed)
    {
        // 183 unused days x 0.5 = 91.5 of credit; at 1 a day that is floor(91.5) = 91 days.
        var unit = Unit(UStatus.InstalledActiveGprs,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 0.5m, SubPackageFees.GprsFees, billed)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.NewStatus.Should().Be(UStatus.InstalledActive);
        result.Unit.SubscriptionActions.Should().HaveCount(2);

        var ended = result.Unit.SubscriptionActions[0];
        ended.Type.Should().Be(TakenActionType.UpdateCurrent);
        ended.TargetSubscriptionId.Should().Be(10);
        ended.SeDate.Should().Be(TaskDate);

        var settled = result.Unit.SubscriptionActions[1];
        settled.Type.Should().Be(TakenActionType.CreateNew);
        settled.SsDate.Should().Be(TaskDate);
        settled.SeDate.Should().Be(TaskDate.AddDays(91));
        settled.LastPaidFees.Should().Be(SubPackageFees.FullFees);
        settled.DailyFee.Should().Be(1m);
        settled.ServiceLogIsBilled.Should().Be(billed);
    }

    [Test]
    public async Task InactiveUnitWithARunningPeriod_SettlementIsNeverBilled()
    {
        var unit = Unit(UStatus.InstalledInactive,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 0.5m, SubPackageFees.HostFees, billed: true)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.SubscriptionActions[1].ServiceLogIsBilled.Should().BeFalse();
    }

    [Test]
    public async Task SmallCredit_StillCoversAtLeastOneDay()
    {
        // 1 unused day x 0.01 = 0.01 of credit, less than one day of the new package.
        var unit = Unit(UStatus.InstalledActiveGprs,
            periods: [Period(10, D(2025, 1, 1), D(2025, 7, 2), 0.01m, SubPackageFees.GprsFees)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.SubscriptionActions[1].SeDate.Should().Be(TaskDate.AddDays(1));
    }

    [Test]
    public async Task FreePackage_SettlesToTheEndOfTheYear()
    {
        var unit = Unit(UStatus.InstalledActiveGprs,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 0.5m, SubPackageFees.GprsFees)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(gprs: 0m, host: 0m), CancellationToken.None);

        result.Unit!.SubscriptionActions[1].SeDate.Should().Be(D(2025, 12, 31));
    }

    [Test]
    public void CancelledToken_Throws()
    {
        // EvaluateActivation runs before the task is created, so the call itself throws.
        System.Action act = () => _sut.ActivateAsync(Unit(UStatus.New), TaskDate, Price(), new CancellationToken(canceled: true));
        act.Should().Throw<System.OperationCanceledException>();
    }
}

/// <summary>DeactivateAsync (BLogic DeactivateAsyncMethod matrix).</summary>
public class SubscriptionServicesDeactivationTests
{
    private static readonly System.DateOnly TaskDate = D(2025, 7, 1);
    private readonly SubscriptionServices _sut = new();

    [TestCase(UStatus.InstalledInactive)]
    [TestCase(UStatus.New)]
    [TestCase(UStatus.Recovered)]
    public async Task UnitThatIsNotActive_IsRejected(UStatus status)
    {
        var result = await _sut.DeactivateAsync(Unit(status), TaskDate, Price(), CancellationToken.None);

        result.IsAllowed.Should().BeFalse();
        result.RejectReason.Should().Contain("not active");
    }

    [Test]
    public async Task UnbilledRunningPeriod_IsEndedOnTheTaskDate()
    {
        var unit = Unit(UStatus.InstalledActive, onWialon: true,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 1m)]);

        var result = await _sut.DeactivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.NewStatus.Should().Be(UStatus.InstalledInactive);
        var ended = result.Unit.SubscriptionActions.Should().ContainSingle().Subject;
        ended.Type.Should().Be(TakenActionType.UpdateCurrent);
        ended.TargetSubscriptionId.Should().Be(10);
        ended.SeDate.Should().Be(TaskDate);
    }

    [Test]
    public async Task BilledRunningPeriod_IsLeftAsItIs()
    {
        var unit = Unit(UStatus.InstalledActiveGprs,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 1m, SubPackageFees.GprsFees, billed: true)]);

        var result = await _sut.DeactivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.SubscriptionActions.Should().BeEmpty();
    }

    [Test]
    public async Task ExpiredPeriod_AccruesTheDaysUpToTheTaskDate()
    {
        var unit = Unit(UStatus.InstalledActiveHosting,
            periods: [Period(10, D(2025, 1, 1), D(2025, 3, 31), 0.7m, SubPackageFees.HostFees, billed: true)]);

        var result = await _sut.DeactivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        var accrued = result.Unit!.SubscriptionActions.Should().ContainSingle().Subject;
        accrued.Type.Should().Be(TakenActionType.CreateNew);
        accrued.SsDate.Should().Be(D(2025, 3, 31));
        accrued.SeDate.Should().Be(TaskDate);
        accrued.DailyFee.Should().Be(0.7m);
        accrued.LastPaidFees.Should().Be(SubPackageFees.HostFees);
        accrued.ServiceLogIsBilled.Should().BeFalse();
    }

    [Test]
    public async Task PeriodEndingOnTheTaskDate_NeedsNoChange()
    {
        var unit = Unit(UStatus.InstalledActive, periods: [Period(10, D(2025, 1, 1), TaskDate, 1m)]);

        var result = await _sut.DeactivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        result.Unit!.SubscriptionActions.Should().BeEmpty();
    }

    [TestCase(true, new[] { WialonAPIAction.RemoveFromWialon })]
    [TestCase(false, new WialonAPIAction[0])]
    public async Task UnitIsRemovedFromWialon_OnlyWhenItIsThere(bool onWialon, WialonAPIAction[] expected)
    {
        var result = await _sut.DeactivateAsync(Unit(UStatus.InstalledActive, onWialon), TaskDate, Price(), CancellationToken.None);

        result.Unit!.WialonTaskActions.Select(t => t.WialonAPIAction).Should().Equal(expected);
    }
}

/// <summary>KeepPackageAsync: transfer of an active unit that keeps its package.</summary>
public class SubscriptionServicesKeepPackageTests
{
    private readonly SubscriptionServices _sut = new();

    [Test]
    public async Task InactiveUnit_IsRejected()
    {
        var result = await _sut.KeepPackageAsync(Unit(UStatus.InstalledInactive), CancellationToken.None);

        result.IsAllowed.Should().BeFalse();
    }

    [Test]
    public async Task ActiveUnitOnWialon_IsUpdatedAndActivated_WithoutSubscriptionChanges()
    {
        var result = await _sut.KeepPackageAsync(Unit(UStatus.InstalledActive, onWialon: true), CancellationToken.None);

        result.Unit!.NewStatus.Should().Be(UStatus.InstalledActive);
        result.Unit.SubscriptionActions.Should().BeEmpty();
        result.Unit.WialonTaskActions.Select(t => t.WialonAPIAction).Should()
            .Equal(WialonAPIAction.UpdateOnWialon, WialonAPIAction.ActivateOnWialon);
    }

    [Test]
    public async Task HostingUnitNotOnWialon_IsAddedAndKeptInactive()
    {
        var result = await _sut.KeepPackageAsync(Unit(UStatus.InstalledActiveHosting, onWialon: false), CancellationToken.None);

        result.Unit!.WialonTaskActions.Select(t => t.WialonAPIAction).Should()
            .Equal(WialonAPIAction.AddToWialon, WialonAPIAction.DeactivateOnWialon);
    }
}
