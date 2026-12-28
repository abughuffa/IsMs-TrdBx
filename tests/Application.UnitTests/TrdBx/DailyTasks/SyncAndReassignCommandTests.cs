#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.ReassignOwner;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Sync;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.DailyTasks;

/// <summary>Shared setup: a parent (1) with children 2 and 3, and another parent (4).</summary>
public abstract class DailyTaskCommandTestBase
{
    protected TrdBxTestDb Db = null!;
    protected Mock<IWialonTaskExecutor> Executor = null!;
    protected Mock<ISubscriptionServices> Services = null!;

    [SetUp]
    public async Task SetUpBase()
    {
        Db = await TrdBxTestDb.CreateAsync();
        Executor = new Mock<IWialonTaskExecutor>();
        Executor.Setup(e => e.ExecuteServiceLogTasksAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonSyncReport(1, 0, []));
        Services = new Mock<ISubscriptionServices>();
        Services.Setup(s => s.GetSerialNumberAsync(It.IsAny<IApplicationDbContext>(), It.IsAny<SerialFor>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("202601-001");

        await Db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" },
            new Customer { Id = 1, Name = "Parent", Account = "Par", UserName = "par" },
            new Customer { Id = 2, ParentId = 1, Name = "ChildA", Account = "Par.A", UserName = "par.a" },
            new Customer { Id = 3, ParentId = 1, Name = "ChildB", Account = "Par.B", UserName = "par.b" },
            new Customer { Id = 4, Name = "Other", Account = "Oth", UserName = "oth" });
    }

    [TearDown]
    public async Task TearDownBase() => await Db.DisposeAsync();

    protected Task SeedUnitAsync(UStatus status, int? customerId = 2, bool onWialon = true) =>
        Db.SeedAsync(new TrackingUnit
        {
            Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = customerId, UStatus = status, IsOnWialon = onWialon
        });

    protected async Task<ServiceLog?> SavedLogAsync()
    {
        await using var context = Db.CreateContext();
        return await context.ServiceLogs.Include(l => l.WialonTasks).SingleOrDefaultAsync();
    }
}

/// <summary>Sync Unit: only units that are on Wialon (the three active statuses) can be synced.</summary>
public class SyncTrackingUnitCommandTests : DailyTaskCommandTestBase
{
    private SyncTrackingUnitCommandHandler Handler => new(Db.Factory.Object, Executor.Object, Services.Object);

    [Test]
    public async Task UnknownUnit_Fails()
    {
        var result = await Handler.Handle(new SyncTrackingUnitCommand { Id = 99 }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
    }

    [TestCase(UStatus.InstalledInactive)]
    [TestCase(UStatus.New)]
    [TestCase(UStatus.Reserved)]
    [TestCase(UStatus.Recovered)]
    [TestCase(UStatus.Used)]
    [TestCase(UStatus.Lost)]
    public async Task UnitThatIsNotOnWialon_CannotBeSynced(UStatus status)
    {
        await SeedUnitAsync(status);

        var result = await Handler.Handle(new SyncTrackingUnitCommand { Id = 1 }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        (await SavedLogAsync()).Should().BeNull();
        Executor.VerifyNoOtherCalls();
    }

    [Test]
    public async Task UnitWithoutCustomer_Fails()
    {
        await SeedUnitAsync(UStatus.InstalledActive, customerId: null);

        (await Handler.Handle(new SyncTrackingUnitCommand { Id = 1 }, CancellationToken.None)).Succeeded.Should().BeFalse();
    }

    [TestCase(UStatus.InstalledActive, WialonAPIAction.ActivateOnWialon)]
    [TestCase(UStatus.InstalledActiveGprs, WialonAPIAction.ActivateOnWialon)]
    [TestCase(UStatus.InstalledActiveHosting, WialonAPIAction.DeactivateOnWialon)]
    public async Task ActiveUnit_GetsAFreeServiceLogWithUpdateAndStateTasks(UStatus status, WialonAPIAction stateTask)
    {
        await SeedUnitAsync(status);
        var taskDate = new DateOnly(2025, 7, 1);

        var result = await Handler.Handle(
            new SyncTrackingUnitCommand { Id = 1, TsDate = taskDate, ApplyChangesOnWialon = false }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        result.Data.Should().Be(1);

        var log = (await SavedLogAsync())!;
        log.ServiceTask.Should().Be(ServiceTask.SyncUnit);
        log.CustomerId.Should().Be(2);
        log.Amount.Should().Be(0m);
        log.IsDeserved.Should().BeFalse();
        log.IsBilled.Should().BeFalse();
        log.SerDate.Should().Be(taskDate);
        log.WialonTasks.Select(t => t.WialonAPIAction).Should().Equal(WialonAPIAction.UpdateOnWialon, stateTask);
        log.WialonTasks.Should().OnlyContain(t => !t.IsExecuted && t.ExcDate == taskDate && t.TrackingUnitId == 1);

        Executor.VerifyNoOtherCalls();
    }

    [Test]
    public async Task ApplyOnWialon_RunsTheTasks_AndReportsFailuresAsWarnings()
    {
        await SeedUnitAsync(UStatus.InstalledActive);
        Executor.Setup(e => e.ExecuteServiceLogTasksAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonSyncReport(1, 1, ["timeout"]));

        var result = await Handler.Handle(new SyncTrackingUnitCommand { Id = 1 }, CancellationToken.None);

        var log = (await SavedLogAsync())!;
        Executor.Verify(e => e.ExecuteServiceLogTasksAsync(log.Id, It.IsAny<CancellationToken>()), Times.Once);
        result.Succeeded.Should().BeTrue();
        result.ErrorMessage.Should().Contain("timeout");
    }
}

/// <summary>
/// Reassign Owner: any status except New and Reserved; the new owner must be under the same
/// parent account; a unit on Wialon gets an Update task that moves it between unit groups.
/// </summary>
public class ReassignTrackingUnitOwnerCommandTests : DailyTaskCommandTestBase
{
    private ReassignTrackingUnitOwnerCommandHandler Handler => new(Db.Factory.Object, Executor.Object, Services.Object);

    private async Task<int?> OwnerAsync()
    {
        await using var context = Db.CreateContext();
        return (await context.TrackingUnits.SingleAsync()).CustomerId;
    }

    [TestCase(UStatus.New)]
    [TestCase(UStatus.Reserved)]
    public async Task NewOrReservedUnit_CannotBeReassigned(UStatus status)
    {
        await SeedUnitAsync(status, onWialon: false);

        var result = await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 3 }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        (await OwnerAsync()).Should().Be(2);
    }

    [TestCase(null)]
    [TestCase(0)]
    public async Task MissingNewOwner_Fails(int? customerId)
    {
        await SeedUnitAsync(UStatus.InstalledActive);

        (await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = customerId }, CancellationToken.None))
            .Succeeded.Should().BeFalse();
    }

    [Test]
    public async Task SameOwner_Fails()
    {
        await SeedUnitAsync(UStatus.InstalledActive);

        (await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 2 }, CancellationToken.None))
            .Succeeded.Should().BeFalse();
    }

    [Test]
    public async Task UnknownNewOwner_Fails()
    {
        await SeedUnitAsync(UStatus.InstalledActive);

        (await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 99 }, CancellationToken.None))
            .Succeeded.Should().BeFalse();
    }

    [Test]
    public async Task OwnerUnderAnotherParent_IsRefused()
    {
        await SeedUnitAsync(UStatus.InstalledActive);

        var result = await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 4 }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("same parent account");
        (await OwnerAsync()).Should().Be(2);
    }

    [TestCase(3)] // sibling child
    [TestCase(1)] // the parent itself
    public async Task OwnerInTheSameFamily_IsAccepted(int newOwner)
    {
        await SeedUnitAsync(UStatus.InstalledActive, onWialon: false);

        var result = await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = newOwner }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        (await OwnerAsync()).Should().Be(newOwner);
    }

    [TestCase(UStatus.InstalledInactive)]
    [TestCase(UStatus.Recovered)]
    [TestCase(UStatus.Used)]
    [TestCase(UStatus.Damaged)]
    [TestCase(UStatus.Lost)]
    public async Task AnyStatusExceptNewAndReserved_CanBeReassigned(UStatus status)
    {
        await SeedUnitAsync(status, onWialon: false);

        (await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 3 }, CancellationToken.None))
            .Succeeded.Should().BeTrue();
    }

    [Test]
    public async Task UnitNotOnWialon_NeedsNoServiceLogOrWialonTask()
    {
        await SeedUnitAsync(UStatus.InstalledInactive, onWialon: false);

        await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 3 }, CancellationToken.None);

        (await SavedLogAsync()).Should().BeNull();
        Executor.VerifyNoOtherCalls();
    }

    [Test]
    public async Task UnitOnWialon_GetsAFreeServiceLogWithAnUpdateTask_AndRunsIt()
    {
        await SeedUnitAsync(UStatus.InstalledActive, onWialon: true);

        var result = await Handler.Handle(new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 3 }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        var log = (await SavedLogAsync())!;
        log.ServiceTask.Should().Be(ServiceTask.ReassignOwner);
        log.CustomerId.Should().Be(3);
        log.Amount.Should().Be(0m);
        log.IsDeserved.Should().BeFalse();
        log.WialonTasks.Should().ContainSingle().Which.WialonAPIAction.Should().Be(WialonAPIAction.SwitchSubUnitGroupOnWialon);
        Executor.Verify(e => e.ExecuteServiceLogTasksAsync(log.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ApplyOnWialonOff_SavesTheTaskButDoesNotRunIt()
    {
        await SeedUnitAsync(UStatus.InstalledActive, onWialon: true);

        var result = await Handler.Handle(
            new ReassignTrackingUnitOwnerCommand { Id = 1, CustomerId = 3, ApplyChangesOnWialon = false }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        (await SavedLogAsync())!.WialonTasks.Should().ContainSingle();
        Executor.VerifyNoOtherCalls();
    }
}
