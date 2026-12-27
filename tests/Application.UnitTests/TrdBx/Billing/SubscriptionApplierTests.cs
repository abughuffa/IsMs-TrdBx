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
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using static CleanArchitecture.Blazor.Application.UnitTests.TrdBx.BillingData;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Billing;

/// <summary>ApplyAsync / ApplyMergeAsync: the plan lands in the database in one save.</summary>
public class SubscriptionApplierTests
{
    private static readonly System.DateOnly TaskDate = D(2025, 7, 1);
    private readonly SubscriptionServices _sut = new();
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" },
            new Customer { Id = 1, Name = "Customer", Account = "Cus", UserName = "cus" });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static TrackingUnit NewUnit(int id, UStatus status, bool onWialon = false) => new()
    {
        Id = id, SNo = $"SN-{id}", TrackingUnitModelId = 1, CustomerId = 1, UStatus = status, IsOnWialon = onWialon
    };

    private static ServiceLog NewLog() => new()
    {
        ServiceNo = "SL-1", CustomerId = 1, SerDate = TaskDate, ServiceTask = ServiceTask.ActivateUnit, Description = "test"
    };

    [Test]
    public async Task ApplyAsync_SavesStatusPeriodAndWialonTasksTogether()
    {
        await _db.SeedAsync(NewUnit(1, UStatus.New));

        await using (var context = _db.CreateContext())
        {
            var unit = await context.TrackingUnits.Include(u => u.Subscriptions).SingleAsync(u => u.Id == 1);
            var plan = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

            var outcome = await _sut.ApplyAsync(context, unit, NewLog(), plan);

            outcome.Status.Should().Be(ApplyStatus.Applied);
        }

        await using var check = _db.CreateContext();
        var saved = await check.TrackingUnits.Include(u => u.Subscriptions).Include(u => u.WialonTasks).SingleAsync();
        saved.UStatus.Should().Be(UStatus.InstalledActive);

        var period = saved.Subscriptions.Should().ContainSingle().Subject;
        period.SsDate.Should().Be(TaskDate);
        period.SeDate.Should().Be(D(2026, 7, 1));
        period.DailyFees.Should().Be(1m);
        period.LastPaidFees.Should().Be(SubPackageFees.FullFees);
        period.DescriptionKey.Should().Be("FirstYear.F3");
        period.Description.Should().Be("دورة أول اشتراك ف3 لسنة واحدة من تاريخ التركيب بدءًا بـ (\u200E2025-07-01) وانتهاءً بـ (\u200E2026-07-01).");

        saved.WialonTasks.Select(t => t.WialonAPIAction).Should()
            .Equal(WialonAPIAction.AddToWialon, WialonAPIAction.ActivateOnWialon);
        saved.WialonTasks.Should().OnlyContain(t => !t.IsExecuted);
        (await check.ServiceLogs.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task ApplyAsync_RejectedPlan_ChangesNothing()
    {
        await _db.SeedAsync(NewUnit(1, UStatus.InstalledActive));

        await using (var context = _db.CreateContext())
        {
            var unit = await context.TrackingUnits.SingleAsync();
            var plan = await _sut.ActivateAsync(unit, TaskDate, Price(), CancellationToken.None);

            var outcome = await _sut.ApplyAsync(context, unit, NewLog(), plan);

            outcome.Status.Should().Be(ApplyStatus.Rejected);
            outcome.Reason.Should().Contain("already active");
        }

        await using var check = _db.CreateContext();
        (await check.ServiceLogs.CountAsync()).Should().Be(0);
        (await check.TrackingUnits.SingleAsync()).UStatus.Should().Be(UStatus.InstalledActive);
    }

    [Test]
    public async Task ApplyAsync_EndsTheRunningPeriodOnTheTaskDate()
    {
        var oldLog = NewLog();
        oldLog.ServiceNo = "SL-0";
        var unit = NewUnit(1, UStatus.InstalledActive, onWialon: true);
        unit.Subscriptions.Add(new Subscription
        {
            Id = 10, ServiceLog = oldLog, SsDate = D(2025, 1, 1), SeDate = D(2025, 12, 31),
            DailyFees = 1m, LastPaidFees = SubPackageFees.FullFees
        });
        await _db.SeedAsync(unit);

        await using (var context = _db.CreateContext())
        {
            var loaded = await context.TrackingUnits
                .Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog)
                .SingleAsync();
            var plan = await _sut.DeactivateAsync(loaded, TaskDate, Price(), CancellationToken.None);

            (await _sut.ApplyAsync(context, loaded, NewLog(), plan)).Status.Should().Be(ApplyStatus.Applied);
        }

        await using var check = _db.CreateContext();
        var saved = await check.TrackingUnits.Include(u => u.Subscriptions).Include(u => u.WialonTasks).SingleAsync();
        saved.UStatus.Should().Be(UStatus.InstalledInactive);
        saved.Subscriptions.Single().SeDate.Should().Be(TaskDate);
        saved.Subscriptions.Single().DescriptionKey.Should().Be("EndedUnpaid.F3");
        saved.Subscriptions.Single().Description.Should()
            .Be("إنهاء اشتراك ف3 غير مسدد بتاريخ التنفيذ لتصبح بدءًا بـ (\u200E2025-01-01) وانتهاءً بـ (\u200E2025-07-01).");
        saved.WialonTasks.Single().WialonAPIAction.Should().Be(WialonAPIAction.RemoveFromWialon);
    }

    [Test]
    public async Task ApplyMergeAsync_RejectedMerge_IsRejectedWithItsReason()
    {
        await using var context = _db.CreateContext();

        var outcome = await _sut.ApplyMergeAsync(context, NewUnit(1, UStatus.New), NewUnit(2, UStatus.New), NewLog(),
            ReplacementResult.Rejected("nope"));

        outcome.Status.Should().Be(ApplyStatus.Rejected);
        outcome.Reason.Should().Be("nope");
    }

    [Test]
    public async Task ApplyMergeAsync_DeletesTheUnbilledReplacedPeriod_AndGivesTheSelectedUnitANewOne()
    {
        var oldLog = NewLog();
        oldLog.ServiceNo = "SL-0";
        var ru = NewUnit(1, UStatus.InstalledActive);
        ru.Subscriptions.Add(new Subscription
        {
            Id = 10, ServiceLog = oldLog, SsDate = D(2025, 1, 1), SeDate = D(2025, 12, 31),
            DailyFees = 1m, LastPaidFees = SubPackageFees.FullFees
        });
        await _db.SeedAsync(ru, NewUnit(2, UStatus.New));

        await using (var context = _db.CreateContext())
        {
            var units = await context.TrackingUnits
                .Include(u => u.Subscriptions).ThenInclude(s => s.ServiceLog)
                .OrderBy(u => u.Id).ToListAsync();
            var plan = await _sut.MergeSubscriptionsAsync(units[0], units[1], TaskDate,
                new List<CPrice> { Price(), Price() }, SubPackage.Active, CancellationToken.None);

            (await _sut.ApplyMergeAsync(context, units[0], units[1], NewLog(), plan)).Status.Should().Be(ApplyStatus.Applied);
        }

        await using var check = _db.CreateContext();
        var saved = await check.TrackingUnits.Include(u => u.Subscriptions).OrderBy(u => u.Id).ToListAsync();
        saved[0].UStatus.Should().Be(UStatus.Recovered);
        saved[0].Subscriptions.Should().BeEmpty();
        saved[1].UStatus.Should().Be(UStatus.InstalledActive);
        saved[1].Subscriptions.Single().SeDate.Should().Be(D(2026, 7, 1));
    }
}
