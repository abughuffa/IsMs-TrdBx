#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Renew;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.RenewSubscription;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.DailyTasks;

/// <summary>Both renewal commands store the renewal template key and its text with the new period's dates.</summary>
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
            .Handle(new RenewSubscriptionCommand { Id = 1, TsDate = TaskDate }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        await ShouldHaveRenewedAsync(key, label);
    }

    [TestCase(UStatus.InstalledActiveGprs, "Renewal.F1", "ف1")]
    [TestCase(UStatus.InstalledActiveHosting, "Renewal.F2", "ف2")]
    [TestCase(UStatus.InstalledActive, "Renewal.F3", "ف3")]
    public async Task RenewingSeveralUnits(UStatus status, string key, string label)
    {
        await SeedAsync(status);

        var result = await new RenewTrackingUnitSubscriptionCommandHandler(Db.Factory.Object, Mock.Of<IWialonService>(), Services.Object)
            .Handle(new RenewTrackingUnitSubscriptionCommand([1]) { TsDate = TaskDate }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        await ShouldHaveRenewedAsync(key, label);
    }
}
