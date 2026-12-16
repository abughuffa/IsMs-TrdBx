#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.UnitTests.TrdBx.BillingData;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Billing;

/// <summary>
/// MergeSubscriptionsAsync (replace a unit): BLogic MergeSubscriptionsAsyncMethod matrix and
/// formula.txt, where a billed replaced unit's unused days move to the selected unit.
/// </summary>
public class SubscriptionServicesMergeTests
{
    private static readonly System.DateOnly TaskDate = D(2025, 7, 1);
    private readonly SubscriptionServices _sut = new();

    private static List<CPrice> Prices() => [Price(), Price()];

    private Task<ReplacementResult> Merge(TrackingUnit ru, TrackingUnit su, SubPackage target = SubPackage.Active, List<CPrice>? prices = null) =>
        _sut.MergeSubscriptionsAsync(ru, su, TaskDate, prices ?? Prices(), target, CancellationToken.None);

    [Test]
    public async Task FewerThanTwoPrices_IsRejected()
    {
        var result = await Merge(Unit(UStatus.InstalledActive, id: 1), Unit(UStatus.New, id: 2), prices: [Price()]);

        result.RejectReason.Should().Contain("Two price records");
        result.SelectedUnit.Should().BeNull();
    }

    [TestCase(UStatus.New)]
    [TestCase(UStatus.Reserved)]
    [TestCase(UStatus.Recovered)]
    [TestCase(UStatus.Lost)]
    public async Task ReplacedUnitThatIsNotInstalled_IsRejected(UStatus status)
    {
        var result = await Merge(Unit(status, id: 1), Unit(UStatus.New, id: 2));

        result.RejectReason.Should().Contain("cannot be replaced");
    }

    [TestCase(UStatus.InstalledActive)]
    [TestCase(UStatus.InstalledInactive)]
    [TestCase(UStatus.Lost)]
    public async Task SelectedUnitThatIsNotFree_IsRejected(UStatus status)
    {
        var result = await Merge(Unit(UStatus.InstalledActive, id: 1), Unit(status, id: 2));

        result.RejectReason.Should().Contain("cannot take a new package");
    }

    [Test]
    public async Task BilledReplacedPeriod_CarriesItsUnusedDaysToTheSelectedUnit()
    {
        // 183 unused days x 1 = 183 of credit, which buys 183 days of Active at 1 a day.
        var ru = Unit(UStatus.InstalledActive, id: 1,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 1m, billed: true)]);

        var result = await Merge(ru, Unit(UStatus.New, id: 2));

        result.RejectReason.Should().BeNull();

        result.SelectedUnit!.NewStatus.Should().Be(UStatus.InstalledActive);
        var line = result.SelectedUnit.SubscriptionActions.Should().ContainSingle().Subject;
        line.Type.Should().Be(TakenActionType.CreateNew);
        line.SsDate.Should().Be(TaskDate);
        line.SeDate.Should().Be(TaskDate.AddDays(183));
        line.ServiceLogIsBilled.Should().BeFalse();

        result.ReplacedUnit!.NewStatus.Should().Be(UStatus.Recovered);
        var ended = result.ReplacedUnit.SubscriptionActions.Should().ContainSingle().Subject;
        ended.Type.Should().Be(TakenActionType.UpdateCurrent);
        ended.TargetSubscriptionId.Should().Be(10);
        ended.SeDate.Should().Be(TaskDate);
    }

    [Test]
    public async Task CarriedCredit_IsConvertedAtTheSelectedPackagesRate()
    {
        // 183 days x 1 = 183 of credit; Gprs costs 100/365 a day, so floor(183 x 365 / 100) = 667 days.
        var ru = Unit(UStatus.InstalledActive, id: 1,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 1m, billed: true)]);

        var result = await Merge(ru, Unit(UStatus.Reserved, id: 2), SubPackage.ActiveGprs);

        result.SelectedUnit!.SubscriptionActions.Single().SeDate.Should().Be(TaskDate.AddDays(667));
    }

    [Test]
    public async Task UnbilledReplacedPeriod_IsDeleted_AndCarriesNothing()
    {
        var ru = Unit(UStatus.InstalledActive, id: 1,
            periods: [Period(10, D(2025, 1, 1), D(2025, 12, 31), 1m, billed: false)]);

        var result = await Merge(ru, Unit(UStatus.New, id: 2));

        result.SelectedUnit!.SubscriptionActions.Single().SeDate.Should().Be(D(2026, 7, 1));

        var deleted = result.ReplacedUnit!.SubscriptionActions.Should().ContainSingle().Subject;
        deleted.Type.Should().Be(TakenActionType.Delete);
        deleted.SubscriptionId.Should().Be(10);
    }

    [Test]
    public async Task ExpiredReplacedPeriod_IsNotInvoiced_AndCarriesNothing()
    {
        var ru = Unit(UStatus.InstalledActive, id: 1,
            periods: [Period(10, D(2025, 1, 1), D(2025, 3, 31), 1m, billed: true)]);

        var result = await Merge(ru, Unit(UStatus.New, id: 2));

        result.ReplacedUnit!.SubscriptionActions.Should().BeEmpty();
        result.SelectedUnit!.SubscriptionActions.Single().SeDate.Should().Be(D(2026, 7, 1));
    }

    [Test]
    public async Task UsedSelectedUnitWithoutPeriods_GetsAPartialPeriodExtendedByTheCredit()
    {
        var ru = Unit(UStatus.InstalledActive, id: 1,
            periods: [Period(10, D(2025, 1, 1), D(2025, 9, 1), 1m, billed: true)]);

        var result = await Merge(ru, Unit(UStatus.Used, id: 2));

        // 62 days x 1 = 62 of credit at 1 a day.
        result.SelectedUnit!.SubscriptionActions.Single().SeDate.Should().Be(TaskDate.AddDays(62));
    }

    [TestCase(false, false, WialonAPIAction.AddToWialon)]
    [TestCase(false, true, WialonAPIAction.UpdateOnWialon)]
    [TestCase(true, false, WialonAPIAction.CheckOnWialon)]
    [TestCase(true, true, WialonAPIAction.RemoveFromWialon)]
    public async Task SelectedUnitWialonTasks_DependOnWhichUnitsAreOnWialon(bool ruOnWialon, bool suOnWialon, WialonAPIAction first)
    {
        var result = await Merge(Unit(UStatus.InstalledActive, ruOnWialon, id: 1), Unit(UStatus.New, suOnWialon, id: 2));

        result.SelectedUnit!.WialonTaskActions.Select(t => t.WialonAPIAction).Should()
            .Equal(first, WialonAPIAction.ActivateOnWialon);
    }

    [Test]
    public async Task HostingTarget_KeepsTheSelectedUnitInactiveOnWialon()
    {
        var result = await Merge(Unit(UStatus.InstalledActive, id: 1), Unit(UStatus.New, id: 2), SubPackage.ActiveHosting);

        result.SelectedUnit!.NewStatus.Should().Be(UStatus.InstalledActiveHosting);
        result.SelectedUnit.WialonTaskActions.Last().WialonAPIAction.Should().Be(WialonAPIAction.DeactivateOnWialon);
    }

    [TestCase(true, new[] { WialonAPIAction.UpdateOnWialon })]
    [TestCase(false, new WialonAPIAction[0])]
    public async Task ReplacedUnit_IsUpdatedOnWialonOnlyWhenItIsThere(bool ruOnWialon, WialonAPIAction[] expected)
    {
        var result = await Merge(Unit(UStatus.InstalledActive, ruOnWialon, id: 1), Unit(UStatus.New, id: 2));

        result.ReplacedUnit!.WialonTaskActions.Select(t => t.WialonAPIAction).Should().Equal(expected);
    }
}
