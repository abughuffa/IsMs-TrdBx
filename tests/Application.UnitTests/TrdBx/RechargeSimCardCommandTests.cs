#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.ImpulseCharts.Commands.Recharge;
using CleanArchitecture.Blazor.Domain.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>Recharging several SIM cards: the owned ones get a new date, the others are named.</summary>
public class RechargeSimCardCommandTests
{
    private static readonly DateOnly Old = new(2025, 1, 1);
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(new SProvider { Id = 1, Name = "Provider" });
        await _db.SeedAsync(new SPackage { Id = 1, Name = "Package", SProviderId = 1 });
        await _db.SeedAsync(
            new SimCard { Id = 1, SimCardNo = "091", SPackageId = 1, ExDate = Old },
            new SimCard { Id = 2, SimCardNo = "092", SPackageId = 1, ExDate = Old, IsOwned = false },
            new SimCard { Id = 3, SimCardNo = "093", SPackageId = 1, ExDate = Old });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private ValueTask<Result<RechargeSimCardResult>> RechargeAsync(params int[] ids) =>
        new RechargeSimCardCommandHandler(_db.Factory.Object).Handle(new RechargeSimCardCommand { Ids = ids }, CancellationToken.None);

    [Test]
    public async Task Recharges_the_owned_ones_and_names_the_others()
    {
        var result = await RechargeAsync(1, 2, 99);

        result.Succeeded.Should().BeTrue();
        result.Data!.Recharged.Should().Be(1);
        result.Data.Failures.Select(f => f.Split(':')[0]).Should().BeEquivalentTo("092", "#99");
        await using var context = _db.CreateContext();
        var dates = await context.SimCards.ToDictionaryAsync(s => s.Id, s => s.ExDate);
        dates[1].Should().BeAfter(DateOnly.FromDateTime(DateTime.Now).AddDays(358));
        (dates[2], dates[3]).Should().Be((Old, Old)); // not owned, and not requested
    }

    [Test]
    public async Task Fails_when_none_can_be_recharged() => (await RechargeAsync(2)).Succeeded.Should().BeFalse();
}
