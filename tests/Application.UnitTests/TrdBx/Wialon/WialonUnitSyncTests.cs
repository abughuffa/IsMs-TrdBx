#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Services;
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
/// What a daily task leaves on Wialon for a unit: name, phone, groups and access rights.
/// Parent 1 (user 100, group 1000) with child 2 (user 200, group 2000); another parent 5
/// (group 5000). Unit 1 belongs to child 2; its Wialon id is 9001.
/// </summary>
public class WialonUnitSyncTests
{
    private const int WUnit = 9001;

    private TrdBxTestDb _db = null!;
    private Mock<IWialonService> _wialon = null!;
    private Mock<IWialonAccessRightsService> _access = null!;
    private WialonUnitInfo? _onWialon;
    private Dictionary<long, IReadOnlyList<long>> _groups = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        _onWialon = null;
        _groups = new() { [1000] = [1L], [2000] = [2L], [5000] = [3L] };

        _wialon = new Mock<IWialonService>();
        _wialon.Setup(w => w.GetUnitByIdAsync(WUnit, It.IsAny<CancellationToken>())).ReturnsAsync(() => _onWialon);
        _wialon.Setup(w => w.FindUnitByUniqueIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string uid, CancellationToken _) => _onWialon?.UniqueId == uid ? _onWialon : null);
        _wialon.Setup(w => w.CreateUnitAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((long _, string name, long hw, CancellationToken _) =>
            {
                _onWialon = new WialonUnitInfo { Id = WUnit, Name = name, HwTypeId = hw, IsActive = true };
                return WUnit;
            });
        _wialon.Setup(w => w.UpdateUnitDeviceTypeUniqueId(WUnit, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((int _, int hw, string uid, CancellationToken _) => { _onWialon!.HwTypeId = hw; _onWialon.UniqueId = uid; })
            .ReturnsAsync((WialonResponse?)null);
        _wialon.Setup(w => w.ListUnitGroupMembersAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _groups);
        _wialon.Setup(w => w.SetUnitGroupUnitsAsync(It.IsAny<long>(), It.IsAny<IEnumerable<long>>(), It.IsAny<CancellationToken>()))
            .Callback((long group, IEnumerable<long> units, CancellationToken _) => _groups[group] = units.ToList())
            .Returns(Task.CompletedTask);

        _wialon.Setup(w => w.GetUnitGroupUnitsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((long group, CancellationToken _) => _groups[group]);

        _access = new Mock<IWialonAccessRightsService>();
        _access.Setup(a => a.ApplyUnitAsync(It.IsAny<IApplicationDbContext>(), It.IsAny<TrackingUnit>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await _db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1", WhwTypeId = 11 },
            new Customer { Id = 1, Name = "Parent", Account = "Par", UserName = "par", BillingPlan = BillingPlan.Advanced, WUserId = 100, WUnitGroupId = 1000 },
            new Customer { Id = 2, ParentId = 1, Name = "Child", Account = "Par.A", UserName = "par.a", BillingPlan = BillingPlan.Advanced, WUserId = 200, WUnitGroupId = 2000 },
            new Customer { Id = 5, Name = "Other", Account = "Oth", UserName = "oth", BillingPlan = BillingPlan.Advanced, WUserId = 500, WUnitGroupId = 5000 });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private async Task SeedUnitAsync(string unitName = "8-772436", int customerId = 2, bool isOnWialon = false)
    {
        await _db.SeedAsync(
            new SPackage { Id = 1, Name = "P", SProvider = new SProvider { Id = 1, Name = "SP" } },
            new SimCard { Id = 1, SimCardNo = "921810924", SPackageId = 1 },
            new TrackingUnit
            {
                Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = customerId, SimCardId = 1, UnitName = unitName,
                UStatus = UStatus.InstalledActive, IsOnWialon = isOnWialon, WUnitId = isOnWialon ? WUnit : null
            });
        await _db.SeedAsync(new ServiceLog
        {
            Id = 1, ServiceNo = "SL-1", CustomerId = customerId, SerDate = new DateOnly(2025, 1, 15),
            ServiceTask = ServiceTask.Install, Description = "test",
            WialonTasks =
            [
                new WialonTask { Id = 1, TrackingUnitId = 1, WialonAPIAction = WialonAPIAction.AddToWialon, Description = "add" },
                new WialonTask { Id = 2, TrackingUnitId = 1, WialonAPIAction = WialonAPIAction.ActivateOnWialon, Description = "activate" }
            ]
        });
    }

    private Task<WialonSyncReport> RunAsync() => new WialonTaskExecutor(
        _db.Factory.Object, _wialon.Object, _access.Object, NullLogger<WialonTaskExecutor>.Instance).ExecuteServiceLogTasksAsync(1);

    private void VerifyAccessApplied(Times times) => _access.Verify(a => a.ApplyUnitAsync(
        It.IsAny<IApplicationDbContext>(), It.IsAny<TrackingUnit>(), WUnit, It.IsAny<CancellationToken>()), times);

    [Test]
    public async Task NewUnit_GetsNamePhoneGroupsAndAccess()
    {
        await SeedUnitAsync();

        var report = await RunAsync();

        report.Errors.Should().BeEmpty();
        report.Executed.Should().Be(2);
        _wialon.Verify(w => w.CreateUnitAsync(100, "8-772436", 11, It.IsAny<CancellationToken>()), Times.Once);
        _wialon.Verify(w => w.UpdateUnitPhoneNumber(WUnit, "+218921810924", It.IsAny<CancellationToken>()), Times.Once);
        _groups[1000].Should().BeEquivalentTo(new long[] { 1, WUnit });
        _groups[2000].Should().BeEquivalentTo(new long[] { 2, WUnit });
        _groups[5000].Should().BeEquivalentTo(new long[] { 3 });
        VerifyAccessApplied(Times.Once());
    }

    [Test]
    public async Task ExistingUnit_NameCaseAndPhoneFormatAreCorrected_AndOtherParentsGroupIsLeft()
    {
        await SeedUnitAsync("Truck-A", isOnWialon: true);
        _onWialon = new WialonUnitInfo { Id = WUnit, Name = "TRUCK-A", UniqueId = "SN-1", HwTypeId = 11, Phone = "0921810924", IsActive = true };
        _groups[5000] = [3L, WUnit];

        (await RunAsync()).Errors.Should().BeEmpty();

        _wialon.Verify(w => w.UpdateItemNameAsync(WUnit, "Truck-A", It.IsAny<CancellationToken>()), Times.Once);
        _wialon.Verify(w => w.UpdateUnitPhoneNumber(WUnit, "+218921810924", It.IsAny<CancellationToken>()), Times.Once);
        _groups[5000].Should().BeEquivalentTo(new long[] { 3 });
    }

    [Test]
    public async Task ExistingUnit_AlreadyCorrect_IsNotRewritten()
    {
        await SeedUnitAsync(isOnWialon: true);
        _onWialon = new WialonUnitInfo { Id = WUnit, Name = "8-772436", UniqueId = "SN-1", HwTypeId = 11, Phone = "+218921810924", IsActive = true };
        _groups[1000] = [WUnit];
        _groups[2000] = [WUnit];

        (await RunAsync()).Errors.Should().BeEmpty();

        _wialon.Verify(w => w.UpdateItemNameAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _wialon.Verify(w => w.UpdateUnitPhoneNumber(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _wialon.Verify(w => w.SetUnitGroupUnitsAsync(It.IsAny<long>(), It.IsAny<IEnumerable<long>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task RejectedPhone_DoesNotSkipGroupsAndAccess_AndKeepsTheTasksPending()
    {
        await SeedUnitAsync();
        _wialon.Setup(w => w.UpdateUnitPhoneNumber(WUnit, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new WialonApiException(6, "unit/update_phone"));

        var report = await RunAsync();

        report.Pending.Should().Be(2);
        report.Errors.Should().ContainSingle().Which.Should().Contain("Phone:");
        _groups[2000].Should().Contain(WUnit);
        VerifyAccessApplied(Times.Once());
        await using var context = _db.CreateContext();
        (await context.TrackingUnits.SingleAsync()).WUnitId.Should().Be(WUnit);
    }

    [Test]
    public async Task GroupChangeAcceptedButNotSaved_KeepsTheTaskPending()
    {
        await SeedUnitAsync();
        _wialon.Setup(w => w.SetUnitGroupUnitsAsync(2000, It.IsAny<IEnumerable<long>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask); // success, but the list does not change

        var report = await RunAsync();

        report.Pending.Should().Be(2);
        report.Errors.Should().ContainSingle().Which.Should().Contain("group 2000").And.Contain("not in the group");
        _groups[1000].Should().Contain(WUnit);
    }

    [Test]
    public async Task AccessErrors_KeepTheTaskPending()
    {
        await SeedUnitAsync();
        _access.Setup(a => a.ApplyUnitAsync(It.IsAny<IApplicationDbContext>(), It.IsAny<TrackingUnit>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["access refused"]);

        var report = await RunAsync();

        report.Pending.Should().Be(2);
        report.Errors.Should().ContainSingle().Which.Should().Contain("access refused");
    }

    [Test]
    public async Task ShortUnitName_IsRefusedBeforeCreatingTheUnit()
    {
        await SeedUnitAsync("abc");

        (await RunAsync()).Errors.Should().ContainSingle().Which.Should().Contain("too short");
        _wialon.Verify(w => w.CreateUnitAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task ChildWithoutAGroup_IsReported()
    {
        await _db.SeedAsync(new Customer { Id = 3, ParentId = 1, Name = "NoGroup", Account = "Par.B", UserName = "par.b", BillingPlan = BillingPlan.Advanced, WUserId = 300 });
        await SeedUnitAsync(customerId: 3);

        (await RunAsync()).Errors.Should().ContainSingle().Which.Should().Contain("NoGroup").And.Contain("no Wialon unit group");
        _groups[1000].Should().Contain(WUnit);
    }

    [Test]
    public async Task Replace_RetryAfterAPartialHandOver_FinishesTheReplacementUnit()
    {
        // Unit 1 replaced unit 2: the first run moved the Wialon object to unit 1, then failed.
        await SeedUnitAsync(isOnWialon: true);
        _onWialon = new WialonUnitInfo { Id = WUnit, Name = "old name", UniqueId = "SN-1", HwTypeId = 11, IsActive = true };
        await _db.SeedAsync(new TrackingUnit { Id = 2, SNo = "SN-2", TrackingUnitModelId = 1, CustomerId = 2, UStatus = UStatus.Used });
        await _db.SeedAsync(new ServiceLog
        {
            Id = 2, ServiceNo = "SL-2", CustomerId = 2, SerDate = new DateOnly(2025, 1, 16),
            ServiceTask = ServiceTask.Replace, Description = "replace",
            WialonTasks =
            [
                new WialonTask { Id = 3, TrackingUnitId = 2, WialonAPIAction = WialonAPIAction.UpdateOnWialon, Description = "hand over" },
                new WialonTask { Id = 4, TrackingUnitId = 1, WialonAPIAction = WialonAPIAction.ActivateOnWialon, Description = "activate" }
            ]
        });

        var report = await new WialonTaskExecutor(_db.Factory.Object, _wialon.Object, _access.Object,
            NullLogger<WialonTaskExecutor>.Instance).ExecuteTaskAsync(3);

        report.Errors.Should().BeEmpty();
        _wialon.Verify(w => w.UpdateItemNameAsync(WUnit, "8-772436", It.IsAny<CancellationToken>()), Times.Once);
        _wialon.Verify(w => w.UpdateUnitPhoneNumber(WUnit, "+218921810924", It.IsAny<CancellationToken>()), Times.Once);
        VerifyAccessApplied(Times.Once());
    }
}
