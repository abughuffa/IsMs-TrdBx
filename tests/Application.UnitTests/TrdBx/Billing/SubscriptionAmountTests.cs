#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Renew;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.RenewSubscription;
using CleanArchitecture.Blazor.Application.UnitTests.TrdBx.DailyTasks;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.UnitTests.TrdBx.BillingData;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Billing;

/// <summary>A one-year subscription costs exactly the annual fee; shorter ones are charged by the day.</summary>
public class SubscriptionAmountTests
{
    private readonly SubscriptionServices _sut = new();

    /// <summary>The amount after the daily fee is stored with the column's 8 decimals.</summary>
    private static decimal StoredAmount(DateOnly start, DateOnly end, decimal dailyFee, bool endIncluded) => new Subscription
    {
        SsDate = start, SeDate = end, DailyFees = Math.Round(dailyFee, 8), EndDateIncluded = endIncluded
    }.Amount;

    [TestCase(2026, 12, 24, "225")]
    [TestCase(2027, 12, 24, "225")] // includes 29 February 2028
    [TestCase(2028, 1, 1, "195")]
    [TestCase(2026, 5, 7, "99.999")]
    public async Task FirstYear_CostsTheAnnualFee(int y, int m, int d, string annualFee)
    {
        var fee = decimal.Parse(annualFee, CultureInfo.InvariantCulture);
        var result = await _sut.ActivateAsync(Unit(UStatus.New), D(y, m, d), Price(fee, 0m), CancellationToken.None);

        var line = result.Unit!.SubscriptionActions.Single();
        StoredAmount(line.SsDate!.Value, line.SeDate!.Value, line.DailyFee!.Value, false).Should().Be(fee);
    }

    [TestCase("2026-12-31", false, "2027-12-31", 225, "225")]
    [TestCase("2026-12-31", false, "2027-12-31", 195, "195")]
    [TestCase("2027-12-31", false, "2028-12-31", 225, "225")]
    [TestCase("2027-06-30", false, "2027-12-31", 225, "113.425")]
    [TestCase("2027-12-24", true, "2028-12-24", 225, "225")]
    [TestCase("2026-12-31", true, "2027-12-31", 225, "225")]
    public void Renewal_Amount(string lastEnd, bool annual, string expectedEnd, decimal fee, string expected)
    {
        var last = DateOnly.Parse(lastEnd);
        var start = last.AddDays(1);
        var end = BillingCalendar.RenewalEnd(last, start, annual);

        end.Should().Be(DateOnly.Parse(expectedEnd));
        StoredAmount(start, end, BillingCalendar.RenewalRate(fee, start, end, annual), true).Should().Be(decimal.Parse(expected, CultureInfo.InvariantCulture));
    }

    [Test]
    public void OldSubscriptions_KeepTheirAmount()
    {
        StoredAmount(D(2026, 12, 24), D(2027, 12, 24), 0.616m, false).Should().Be(224.840m);
        StoredAmount(D(2026, 1, 1), D(2026, 12, 31), 0.534m, false).Should().Be(194.376m);
    }

    private static Subscription Renewed(bool billed)
    {
        var period = Period(10, D(2027, 1, 1), D(2027, 12, 31), Math.Round(225m / 365m, 8), billed: billed);
        period.EndDateIncluded = true;
        return period;
    }

    [Test]
    public async Task MovingARenewalToAnotherUnit_AtTheSameFee_LosesNoDay()
    {
        // 1 July to 31 December with the last day: 184 paid days left.
        var ru = Unit(UStatus.InstalledActive, id: 1, periods: [Renewed(billed: true)]);

        var result = await _sut.MergeSubscriptionsAsync(ru, Unit(UStatus.Used, id: 2), D(2027, 7, 1),
            [Price(225m, 0m), Price(225m, 0m)], SubPackage.Active, CancellationToken.None);

        result.SelectedUnit!.SubscriptionActions.Single().SeDate.Should().Be(D(2027, 7, 1).AddDays(184));
    }

    [Test]
    public async Task ExpiredRenewal_AccruesFromTheDayAfterItsLastPaidDay()
    {
        var unit = Unit(UStatus.InstalledActive, periods: [Renewed(billed: true)]);

        var result = await _sut.DeactivateAsync(unit, D(2028, 1, 11), Price(), CancellationToken.None);

        var accrued = result.Unit!.SubscriptionActions.Single();
        accrued.SsDate.Should().Be(D(2028, 1, 1));
        accrued.SeDate.Should().Be(D(2028, 1, 11));
    }

    [Test]
    public async Task RenewalExpiredYesterday_HasNothingToAccrue()
    {
        var unit = Unit(UStatus.InstalledActive, periods: [Renewed(billed: true)]);

        var result = await _sut.DeactivateAsync(unit, D(2028, 1, 1), Price(), CancellationToken.None);

        result.Unit!.SubscriptionActions.Should().BeEmpty();
    }
}

/// <summary>The renewal commands, from the unit to the saved amount.</summary>
public class RenewalAmountTests : DailyTaskCommandTestBase
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task BothCommands_SaveTheAnnualFee_AndTheSameDates(bool several, bool annual)
    {
        Services.Setup(s => s.PriceResolverForCustomerAsync(It.IsAny<IApplicationDbContext>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Price(75m, 150m));
        await Db.SeedAsync(new TrackingUnit
        {
            Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 2, UStatus = UStatus.InstalledActive,
            Subscriptions =
            [
                new Subscription
                {
                    Id = 10, SsDate = D(2026, 1, 1), SeDate = D(2026, 12, 31),
                    ServiceLog = new ServiceLog { ServiceNo = "SL-0", CustomerId = 2, SerDate = D(2026, 1, 1), Description = "old" }
                }
            ]
        });
        var taskDate = D(2027, 1, 5);

        var result = several
            ? await new RenewTrackingUnitSubscriptionCommandHandler(Db.Factory.Object, Mock.Of<IWialonService>(), Services.Object)
                .Handle(new RenewTrackingUnitSubscriptionCommand([1]) { TsDate = taskDate, CreateAnnualSub = annual }, CancellationToken.None)
            : await new RenewSubscriptionCommandHandler(Db.Factory.Object, Services.Object)
                .Handle(new RenewSubscriptionCommand { Id = 1, TsDate = taskDate, CreateAnnualSub = annual }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        await using var context = Db.CreateContext();
        var renewal = await context.Subscriptions.SingleAsync(s => s.Id != 10);
        renewal.SsDate.Should().Be(D(2027, 1, 1));
        renewal.SeDate.Should().Be(D(2027, 12, 31));
        renewal.Days.Should().Be(365);
        renewal.Amount.Should().Be(225m);
    }

    [Test]
    public async Task EndingARenewal_StopsCountingItsEndDate()
    {
        await Db.SeedAsync(new TrackingUnit
        {
            Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 2, UStatus = UStatus.InstalledActive,
            Subscriptions =
            [
                new Subscription
                {
                    Id = 10, SsDate = D(2027, 1, 1), SeDate = D(2027, 12, 31), EndDateIncluded = true, DailyFees = 1m, LastPaidFees = SubPackageFees.FullFees,
                    ServiceLog = new ServiceLog { ServiceNo = "SL-0", CustomerId = 2, SerDate = D(2027, 1, 1), Description = "old" }
                }
            ]
        });
        var sut = new SubscriptionServices();

        await using (var context = Db.CreateContext())
        {
            var unit = await context.TrackingUnits.Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog).SingleAsync();
            var plan = await sut.DeactivateAsync(unit, D(2027, 1, 11), Price(), CancellationToken.None);
            await sut.ApplyAsync(context, unit, new ServiceLog { ServiceNo = "SL-1", CustomerId = 2, SerDate = D(2027, 1, 11), Description = "end" }, plan);
        }

        await using var check = Db.CreateContext();
        var ended = await check.Subscriptions.SingleAsync();
        ended.EndDateIncluded.Should().BeFalse();
        ended.Days.Should().Be(10);
    }
}
