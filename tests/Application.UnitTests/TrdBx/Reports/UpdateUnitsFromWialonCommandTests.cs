#nullable enable
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Commands;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

public class UpdateUnitsFromWialonCommandTests
{
    private TrdBxTestDb _db = null!;
    private Mock<IWialonService> _wialon = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        _wialon = new Mock<IWialonService>(MockBehavior.Strict);
        await _db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" },
            new Customer { Id = 1, Name = "Customer", Account = "Cus", UserName = "cus" },
            // stored Wialon id, name differs
            new TrackingUnit { Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 1, UStatus = UStatus.InstalledActive, UnitName = "Local name", WUnitId = 9001, IsOnWialon = true, WStatus = WStatus.Active },
            // no Wialon id stored: found by serial
            new TrackingUnit { Id = 2, SNo = "SN-2", TrackingUnitModelId = 1, CustomerId = 1, UStatus = UStatus.InstalledActive, UnitName = "Truck 2" },
            // already equal
            new TrackingUnit { Id = 3, SNo = "SN-3", TrackingUnitModelId = 1, CustomerId = 1, UStatus = UStatus.InstalledActive, UnitName = "Truck 3", WUnitId = 9003, IsOnWialon = true, WStatus = WStatus.Active },
            // not on Wialon
            new TrackingUnit { Id = 4, SNo = "SN-4", TrackingUnitModelId = 1, CustomerId = 1, UStatus = UStatus.InstalledActive, UnitName = "Truck 4" });

        _wialon.Setup(w => w.GetUnitByIdAsync(9001, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonUnitInfo { Id = 9001, Name = " Wialon name ", UniqueId = "SN-1", IsActive = false });
        _wialon.Setup(w => w.FindUnitByUniqueIdAsync("SN-2", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonUnitInfo { Id = 9002, Name = "Truck 2", UniqueId = "SN-2", IsActive = true });
        _wialon.Setup(w => w.GetUnitByIdAsync(9003, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WialonUnitInfo { Id = 9003, Name = "Truck 3", UniqueId = "SN-3", IsActive = true });
        _wialon.Setup(w => w.FindUnitByUniqueIdAsync("SN-4", It.IsAny<CancellationToken>()))
            .ReturnsAsync((WialonUnitInfo?)null);
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    [Test]
    public async Task CopiesNameIdAndStatusFromWialon_AndChangesNothingOnWialon()
    {
        var handler = new UpdateUnitsFromWialonCommandHandler(_db.Factory.Object, _wialon.Object);

        var result = await handler.Handle(new UpdateUnitsFromWialonCommand { TrackingUnitIds = [1, 2, 3, 4, 99] }, default);

        result.Succeeded.Should().BeTrue();
        result.Data!.Updated.Should().Be(2);
        result.Data.Unchanged.Should().Be(1);
        result.Data.Failures.Should().BeEquivalentTo(["SN-4: not found on Wialon.", "Tracking unit 99 not found."]);

        await using var context = _db.CreateContext();
        var one = await context.TrackingUnits.AsNoTracking().SingleAsync(u => u.Id == 1);
        one.UnitName.Should().Be("Wialon name");
        one.WStatus.Should().Be(WStatus.Inactive);
        var two = await context.TrackingUnits.AsNoTracking().SingleAsync(u => u.Id == 2);
        (two.WUnitId, two.IsOnWialon, two.WStatus).Should().Be((9002, true, WStatus.Active));
        var four = await context.TrackingUnits.AsNoTracking().SingleAsync(u => u.Id == 4);
        (four.WUnitId, four.IsOnWialon).Should().Be(((int?)null, false));

        // Strict mock: only the reads set up above were called (no rename, phone, account or group writes).
        _wialon.VerifyAll();
    }

    [Test]
    public void EmptyWialonName_KeepsTheLocalName()
    {
        var unit = new TrackingUnit { SNo = "X", UnitName = "Local" };
        UpdateUnitsFromWialonCommandHandler.Apply(unit, new WialonUnitInfo { Id = 5, Name = " ", IsActive = true }).Should().BeTrue();
        unit.UnitName.Should().Be("Local");
        unit.WUnitId.Should().Be(5);
    }
}
