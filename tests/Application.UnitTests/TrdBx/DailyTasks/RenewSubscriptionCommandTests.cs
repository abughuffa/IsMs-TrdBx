#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.RenewSubscription;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.DailyTasks;

/// <summary>The renewal command stores the renewal template key and its text with the new period's dates.</summary>
public class RenewSubscriptionCommandTests : DailyTaskCommandTestBase
{
    private static readonly DateOnly TaskDate = new(2026, 1, 5);

    [SetUp]
    public async Task SetUpUnit()
    {
        Services.Setup(s => s.PriceResolverForCustomerAsync(It.IsAny<IApplicationDbContext>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BillingData.Price());
        await Db.SeedAsync(new TrackedAsset { Id = 1, TrackedAssetNo = "A-1" });
    }

    private Task SeedAsync(UStatus status) => Db.SeedAsync(new TrackingUnit
    {
        Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 2, TrackedAssetId = 1, UStatus = status,
        Subscriptions =
        [
            new Subscription
            {
                Id = 10, SsDate = new DateOnly(2025, 1, 1), SeDate = new DateOnly(2025, 12, 31),
                ServiceLog = new ServiceLog { ServiceNo = "SL-0", CustomerId = 2, SerDate = new DateOnly(2025, 1, 1), Description = "old" }
            }
        ]
    });

    private async Task ShouldHaveRenewedAsync(string key, string label)
    {
        await using var context = Db.CreateContext();
        var renewal = await context.Subscriptions.SingleAsync(s => s.Id != 10);
        renewal.DescriptionKey.Should().Be(key);
        renewal.Days.Should().Be(365);
        renewal.Description.Should().Be($"تجديد اشتراك {label} بدءًا بـ (\u200E2026-01-01) وانتهاءً بـ (\u200E2026-12-31).");
    }

    [TestCase(UStatus.InstalledActiveGprs, "Renewal.F1", "ف1")]
    [TestCase(UStatus.InstalledActiveHosting, "Renewal.F2", "ف2")]
    [TestCase(UStatus.InstalledActive, "Renewal.F3", "ف3")]
    public async Task RenewingOneUnit(UStatus status, string key, string label)
    {
        await SeedAsync(status);

        var result = await new RenewSubscriptionCommandHandler(Db.Factory.Object, Services.Object)
            .Handle(new RenewSubscriptionCommand { Ids = [1], TsDate = TaskDate }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        await ShouldHaveRenewedAsync(key, label);
    }

    private ValueTask<Result<RenewSubscriptionResult>> RenewAsync(DateOnly taskDate, bool expiredOnly, params int[] ids) =>
        new RenewSubscriptionCommandHandler(Db.Factory.Object, Services.Object)
            .Handle(new RenewSubscriptionCommand { Ids = ids, TsDate = taskDate, ExpiredOnly = expiredOnly }, CancellationToken.None);

    private Task SeedUnitAsync(int id, UStatus status, DateOnly end, int customerId = 2) => Db.SeedAsync(new TrackingUnit
    {
        Id = id, SNo = $"SN-{id}", TrackingUnitModelId = 1, CustomerId = customerId, UStatus = status,
        Subscriptions =
        [
            new Subscription
            {
                SsDate = end.AddYears(-1), SeDate = end,
                ServiceLog = new ServiceLog { ServiceNo = $"SL-{id}", CustomerId = customerId, SerDate = end.AddYears(-1), Description = "old" }
            }
        ]
    });

    [Test]
    public async Task RenewingSeveralUnits_RenewsTheAllowedOnes_AndNamesTheOthers()
    {
        var lastYear = new DateOnly(2025, 12, 31);
        await SeedUnitAsync(1, UStatus.InstalledActive, lastYear);
        await SeedUnitAsync(2, UStatus.InstalledInactive, lastYear);
        await SeedUnitAsync(3, UStatus.InstalledActiveGprs, lastYear);
        await SeedUnitAsync(4, UStatus.InstalledActive, new DateOnly(2027, 1, 1));
        await SeedUnitAsync(5, UStatus.InstalledActive, lastYear, customerId: 4);
        await SeedUnitAsync(6, UStatus.InstalledActive, lastYear); // not requested
        Services.Setup(s => s.PriceResolverForCustomerAsync(It.IsAny<IApplicationDbContext>(), 4, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no price"));

        var result = await RenewAsync(TaskDate, false, 1, 2, 3, 3, 4, 5, 99);

        result.Succeeded.Should().BeTrue();
        result.Data!.Renewed.Should().Be(2);
        result.Data.Failures.Select(f => f.Split(':')[0]).Should().BeEquivalentTo("SN-2", "SN-4", "SN-5", "#99");
        await using var context = Db.CreateContext();
        var logs = await context.ServiceLogs.Include(l => l.Subscriptions).Where(l => l.ServiceTask == ServiceTask.RenewUnitSub).OrderBy(l => l.Id).ToListAsync();
        logs.Select(l => l.ServiceNo).Should().Equal("202601-001", "202601-002");
        logs.SelectMany(l => l.Subscriptions).Select(s => s.TrackingUnitId).Should().Equal(1, 3);
    }

    [Test]
    public async Task NothingRenewed_Fails()
    {
        await SeedAsync(UStatus.InstalledInactive);

        var result = await RenewAsync(TaskDate, false, 1);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().StartWith("SN-1:");
    }

    [Test]
    public async Task ExpiredOnly_RefusesAUnitThatWasRenewedMeanwhile()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        await SeedUnitAsync(1, UStatus.InstalledActive, today.AddDays(-1));
        await SeedUnitAsync(2, UStatus.InstalledActive, today);

        var result = await RenewAsync(new DateOnly(today.Year + 1, 6, 1), true, 1, 2);

        result.Data!.Renewed.Should().Be(1);
        result.Data.Failures.Should().ContainSingle().Which.Should().StartWith("SN-2:");
    }
}
