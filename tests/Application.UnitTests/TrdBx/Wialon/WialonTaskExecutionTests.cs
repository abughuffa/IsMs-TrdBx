#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.WialonTasks.Commands.Execute;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Wialon;

/// <summary>
/// A Wialon task that ran successfully is marked IsExecuted = true and its ExcDate becomes the
/// execution date; a failed task stays pending with its scheduled date.
/// </summary>
public class WialonTaskExecutionTests
{
    private static readonly DateOnly Scheduled = new(2025, 1, 15);
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private TrdBxTestDb _db = null!;
    private Mock<IWialonService> _wialon = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        _wialon = new Mock<IWialonService>();

        await _db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" },
            new Customer { Id = 1, Name = "Customer", Account = "Cus", UserName = "cus" },
            new TrackingUnit
            {
                Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 1,
                UStatus = UStatus.InstalledInactive, IsOnWialon = true, WUnitId = 9001
            },
            new ServiceLog
            {
                Id = 1, ServiceNo = "SL-1", CustomerId = 1, SerDate = Scheduled,
                ServiceTask = ServiceTask.DeactivateUnit, Description = "test",
                WialonTasks =
                [
                    new WialonTask
                    {
                        Id = 1, TrackingUnitId = 1, WialonAPIAction = WialonAPIAction.RemoveFromWialon,
                        Description = "remove", ExcDate = Scheduled
                    }
                ]
            });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private WialonTaskExecutor Executor() => new(
        _db.Factory.Object, _wialon.Object, Mock.Of<IWialonAccessRightsService>(), NullLogger<WialonTaskExecutor>.Instance);

    private async Task<WialonTask> SavedTaskAsync()
    {
        await using var context = _db.CreateContext();
        return await context.WialonTasks.SingleAsync();
    }

    [Test]
    public async Task ExecuteTask_Success_MarksTheTaskExecutedOnToday()
    {
        _wialon.Setup(w => w.GetUnitByIdAsync(9001, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonUnitInfo { Id = 9001 });

        var report = await Executor().ExecuteTaskAsync(1);

        report.Succeeded.Should().BeTrue();
        report.Executed.Should().Be(1);
        _wialon.Verify(w => w.DeleteItem(9001, It.IsAny<CancellationToken>()), Times.Once);

        var task = await SavedTaskAsync();
        task.IsExecuted.Should().BeTrue();
        task.ExcDate.Should().Be(Today);
    }

    [Test]
    public async Task ExecuteServiceLogTasks_Success_MarksEveryTaskExecutedOnToday()
    {
        var report = await Executor().ExecuteServiceLogTasksAsync(1);

        report.Succeeded.Should().BeTrue();
        var task = await SavedTaskAsync();
        task.IsExecuted.Should().BeTrue();
        task.ExcDate.Should().Be(Today);
    }

    [Test]
    public async Task ExecuteTask_Failure_LeavesTheTaskPendingWithItsScheduledDate()
    {
        _wialon.Setup(w => w.GetUnitByIdAsync(9001, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonUnitInfo { Id = 9001 });
        _wialon.Setup(w => w.DeleteItem(9001, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("error 7"));

        var report = await Executor().ExecuteTaskAsync(1);

        report.Succeeded.Should().BeFalse();
        report.Pending.Should().Be(1);
        var task = await SavedTaskAsync();
        task.IsExecuted.Should().BeFalse();
        task.ExcDate.Should().Be(Scheduled);
    }

    [Test]
    public async Task ExecuteCommand_DoneByHandOnWialon_RecordsTheGivenExecutionDate()
    {
        var doneOn = new DateOnly(2025, 2, 3);
        var handler = new ExecuteWialonTaskCommandHandler(_db.Factory.Object, Mock.Of<IWialonTaskExecutor>());

        var result = await handler.Handle(
            new ExecuteWialonTaskCommand { Id = 1, ExcDate = doneOn, ApplyChangesToWialon = false }, CancellationToken.None);

        result.Succeeded.Should().BeTrue();
        var task = await SavedTaskAsync();
        task.IsExecuted.Should().BeTrue();
        task.ExcDate.Should().Be(doneOn);
    }

    [Test]
    public async Task ExecuteCommand_DeferredTask_IsNotExecuted()
    {
        var handler = new ExecuteWialonTaskCommandHandler(_db.Factory.Object, Mock.Of<IWialonTaskExecutor>());

        var result = await handler.Handle(
            new ExecuteWialonTaskCommand { Id = 1, ExcDate = Scheduled.AddDays(-1) }, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        var task = await SavedTaskAsync();
        task.IsExecuted.Should().BeFalse();
        task.ExcDate.Should().Be(Scheduled);
    }
}
