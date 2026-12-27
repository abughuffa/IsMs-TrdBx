#nullable enable
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.UnitTests.TrdBx.BillingData;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Billing;

/// <summary>Which description template each SubscriptionServices case uses, and what it renders.</summary>
public class SubscriptionDescriptionsTests
{
    private static readonly System.DateOnly TaskDate = D(2025, 7, 1);
    private readonly SubscriptionServices _sut = new();

    private static Subscription Running(int id, SubPackageFees fees, bool billed, decimal daily = 1m) =>
        Period(id, D(2025, 1, 1), D(2025, 12, 31), daily, fees, billed);

    private static string?[] Keys(Application.Common.Results.UnitRecord unit) =>
        unit.SubscriptionActions.Select(a => a.DescriptionKey).ToArray();

    [Test]
    public void EveryTemplateHasBothDates_AndFitsTheColumn()
    {
        SubscriptionDescriptions.Keys.Should().HaveCount(36);
        foreach (var key in SubscriptionDescriptions.Keys)
        {
            key.Length.Should().BeLessThanOrEqualTo(64);
            var text = SubscriptionDescriptions.Render(key, D(2025, 1, 2), D(2025, 12, 31));
            text.Should().Contain("بدءًا بـ (\u200E2025-01-02) وانتهاءً بـ (\u200E2025-12-31).");
            text.Length.Should().BeLessThanOrEqualTo(256);
        }
    }

    [Test]
    public void UnknownKey_Throws() =>
        FluentActions.Invoking(() => SubscriptionDescriptions.Template("nope")).Should().Throw<System.ArgumentException>();

    [Test]
    public async Task InactiveUnitWithoutPeriods_RunsToTheYearEnd()
    {
        var result = await _sut.ActivateGprsAsync(Unit(UStatus.InstalledInactive), TaskDate, Price(), CancellationToken.None);

        Keys(result.Unit!).Should().Equal("ToYearEnd.F1");
    }

    [Test]
    public async Task ExpiredActiveUnit_AccruesTheOldPackage_ThenRunsToTheYearEnd()
    {
        var unit = Unit(UStatus.InstalledActiveGprs,
            periods: [Period(10, D(2025, 1, 1), D(2025, 3, 31), 1m, SubPackageFees.GprsFees)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        Keys(result.Unit!).Should().Equal("Accrued.F1", "ToYearEnd.F3");
    }

    [TestCase(true, "Ended.F1")]
    [TestCase(false, "EndedUnpaid.F1")]
    public async Task ChangingPackage_EndsTheOldPackage_AndSettlesTheNewOne(bool billed, string ended)
    {
        var unit = Unit(UStatus.InstalledActiveGprs, periods: [Running(10, SubPackageFees.GprsFees, billed)]);

        var result = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

        Keys(result.Unit!).Should().Equal(ended, "Settlement.F3");
    }

    [Test]
    public async Task RunningZeroFeePeriod_CanStillBeReplaced()
    {
        var unit = Unit(UStatus.InstalledInactive, periods: [Running(10, SubPackageFees.ZeroFees, true, 0m)]);

        var result = await _sut.ActivateHostingAsync(unit, TaskDate, Price(), CancellationToken.None);

        Keys(result.Unit!).Should().Equal("Ended.F2", "Settlement.F2");
    }

    [Test]
    public async Task Merge_PaidRemainderToANewUnit_IsATransfer()
    {
        var ru = Unit(UStatus.InstalledActive, id: 1, periods: [Running(10, SubPackageFees.FullFees, true)]);

        var result = await _sut.MergeSubscriptionsAsync(ru, Unit(UStatus.New, id: 2), TaskDate, [Price(), Price()], SubPackage.ActiveGprs, CancellationToken.None);

        Keys(result.ReplacedUnit!).Should().Equal("RemainderMoved.F3");
        Keys(result.SelectedUnit!).Should().Equal("Transferred.F3.F1");
    }

    [Test]
    public async Task Merge_BothUnitsHaveARemainder_IsAMerge()
    {
        var ru = Unit(UStatus.InstalledActive, id: 1, periods: [Running(10, SubPackageFees.FullFees, true)]);
        var su = Unit(UStatus.Used, id: 2, periods: [Running(20, SubPackageFees.HostFees, true)]);

        var result = await _sut.MergeSubscriptionsAsync(ru, su, TaskDate, [Price(), Price()], SubPackage.Active, CancellationToken.None);

        Keys(result.SelectedUnit!).Should().Equal("Ended.F2", "Merged.F3");
    }

    [Test]
    public async Task Merge_UnpaidReplacedPeriod_LeavesTheUsualDescription()
    {
        var ru = Unit(UStatus.InstalledActive, id: 1, periods: [Running(10, SubPackageFees.FullFees, false)]);

        var result = await _sut.MergeSubscriptionsAsync(ru, Unit(UStatus.New, id: 2), TaskDate, [Price(), Price()], SubPackage.Active, CancellationToken.None);

        Keys(result.ReplacedUnit!).Should().Equal((string?)null);
        Keys(result.SelectedUnit!).Should().Equal("FirstYear.F3");
    }

    [Test]
    public async Task Merge_ZeroFeeBilledPeriod_MovesNothing()
    {
        var ru = Unit(UStatus.InstalledActive, id: 1, periods: [Running(10, SubPackageFees.FullFees, true, 0m)]);

        var result = await _sut.MergeSubscriptionsAsync(ru, Unit(UStatus.New, id: 2), TaskDate, [Price(), Price()], SubPackage.Active, CancellationToken.None);

        Keys(result.ReplacedUnit!).Should().Equal("Ended.F3");
        Keys(result.SelectedUnit!).Should().Equal("FirstYear.F3");
    }
}
