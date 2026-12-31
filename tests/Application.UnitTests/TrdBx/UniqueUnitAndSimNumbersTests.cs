#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Features.SimCards.Commands.Create;
using CleanArchitecture.Blazor.Application.Features.SimCards.Commands.Import;
using CleanArchitecture.Blazor.Application.Features.SimCards.Commands.Update;
using CleanArchitecture.Blazor.Application.Features.SimCards.DTOs;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.Create;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.Import;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.Update;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.DTOs;
using CleanArchitecture.Blazor.Domain.Entities;
using FluentAssertions;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>A unit's serial number and a SIM card's number belong to one record only.</summary>
public class UniqueUnitAndSimNumbersTests
{
    private static readonly MapsterObjectMapper Mapper = new(new TypeAdapterConfig());
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(new TrackingUnitModel { Id = 1, Name = "Model", WialonName = "Model" }, new SProvider { Id = 1, Name = "Provider" });
        await _db.SeedAsync(new SPackage { Id = 1, Name = "Package", SProviderId = 1 });
        await _db.SeedAsync(
            new TrackingUnit { Id = 1, SNo = "856973", Imei = "856973", TrackingUnitModelId = 1 },
            new TrackingUnit { Id = 2, SNo = "427283", Imei = "427283", TrackingUnitModelId = 1 },
            new SimCard { Id = 1, SimCardNo = "921907126", SPackageId = 1 },
            new SimCard { Id = 2, SimCardNo = "945602519", SPackageId = 1 });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private ValueTask<Result<int>> CreateUnitAsync(string no) => new CreateTrackingUnitCommandHandler(Mapper, _db.Factory.Object)
        .Handle(new CreateTrackingUnitCommand { SNo = no, Imei = no, TrackingUnitModelId = 1 }, CancellationToken.None);

    private ValueTask<Result<int>> UpdateUnitAsync(int id, string no) => new UpdateTrackingUnitCommandHandler(Mapper, _db.Factory.Object)
        .Handle(new UpdateTrackingUnitCommand { Id = id, SNo = no, Imei = no, TrackingUnitModelId = 1 }, CancellationToken.None);

    private ValueTask<Result<int>> CreateSimAsync(string no) => new CreateSimCardCommandHandler(Mapper, _db.Factory.Object)
        .Handle(new CreateSimCardCommand { SimCardNo = no, SPackageId = 1 }, CancellationToken.None);

    private ValueTask<Result<int>> UpdateSimAsync(int id, string no) => new UpdateSimCardCommandHandler(Mapper, _db.Factory.Object)
        .Handle(new UpdateSimCardCommand { Id = id, SimCardNo = no, SPackageId = 1 }, CancellationToken.None);

    private static IExcelService Excel<T>(IEnumerable<T> rows)
    {
        IResult<IEnumerable<T>> read = Result<IEnumerable<T>>.Success(rows);
        var excel = new Mock<IExcelService>();
        excel.Setup(e => e.ImportAsync(It.IsAny<byte[]>(), It.IsAny<Dictionary<string, Func<DataRow, T, object?>>>(), It.IsAny<string>())).ReturnsAsync(read);
        return excel.Object;
    }

    private static IStringLocalizer<T> Localizer<T>()
    {
        var localizer = new Mock<IStringLocalizer<T>>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedString(key, key));
        return localizer.Object;
    }

    private ValueTask<Result<int>> ImportUnitsAsync(params string[] numbers) =>
        new ImportTrackingUnitsCommandHandler(_db.Factory.Object, Mapper,
                Excel(numbers.Select(n => new TrackingUnitDto { SNo = n, Imei = n, TrackingUnitModelId = 1 })), Localizer<ImportTrackingUnitsCommandHandler>())
            .Handle(new ImportTrackingUnitsCommand("file.xlsx", [1]), CancellationToken.None);

    private ValueTask<Result<int>> ImportSimsAsync(params string[] numbers) =>
        new ImportSimCardsCommandHandler(_db.Factory.Object, Mapper,
                Excel(numbers.Select(n => new SimCardDto { SimCardNo = n, SPackageId = 1 })), Localizer<ImportSimCardsCommandHandler>())
            .Handle(new ImportSimCardsCommand("file.xlsx", [1]), CancellationToken.None);

    private async Task<(int Units, int Sims)> CountAsync()
    {
        await using var context = _db.CreateContext();
        return (await context.TrackingUnits.CountAsync(), await context.SimCards.CountAsync());
    }

    [TestCase("856973", false)]
    [TestCase(" 856973 ", false)]
    [TestCase("900001", true)]
    public async Task Creating_a_unit(string no, bool allowed)
    {
        var result = await CreateUnitAsync(no);

        result.Succeeded.Should().Be(allowed);
        if (!allowed) result.ErrorMessage.Should().Contain("856973");
    }

    [TestCase("921907126", false)]
    [TestCase("921907126 ", false)]
    [TestCase("900000001", true)]
    public async Task Creating_a_sim_card(string no, bool allowed)
    {
        var result = await CreateSimAsync(no);

        result.Succeeded.Should().Be(allowed);
        if (!allowed) result.ErrorMessage.Should().Contain("921907126");
    }

    [Test]
    public async Task Editing_keeps_its_own_number_but_cannot_take_another()
    {
        (await UpdateUnitAsync(1, "856973")).Succeeded.Should().BeTrue();
        (await UpdateUnitAsync(1, "427283")).Succeeded.Should().BeFalse();
        (await UpdateSimAsync(1, "921907126")).Succeeded.Should().BeTrue();
        (await UpdateSimAsync(1, "945602519")).Succeeded.Should().BeFalse();
    }

    [Test]
    public async Task Import_adds_new_rows_and_skips_saved_ones()
    {
        (await ImportUnitsAsync("856973 ", "900001")).Succeeded.Should().BeTrue();
        (await ImportSimsAsync("921907126", " 900000001")).Succeeded.Should().BeTrue();

        (await CountAsync()).Should().Be((3, 3));
        await using var context = _db.CreateContext();
        (await context.SimCards.AnyAsync(s => s.SimCardNo == "900000001")).Should().BeTrue();
    }

    [TestCase("900001", "900002", "900001 ")]
    [TestCase("900001", "")]
    public async Task Import_refuses_the_whole_file_for_repeated_or_missing_numbers(params string[] numbers)
    {
        (await ImportUnitsAsync(numbers)).Succeeded.Should().BeFalse();
        (await ImportSimsAsync(numbers)).Succeeded.Should().BeFalse();

        (await CountAsync()).Should().Be((2, 2));
    }

    [Test]
    public async Task The_columns_are_unique_in_the_database()
    {
        await FluentActions.Awaiting(() => _db.SeedAsync(new TrackingUnit { SNo = "856973", TrackingUnitModelId = 1 })).Should().ThrowAsync<DbUpdateException>();
        await FluentActions.Awaiting(() => _db.SeedAsync(new SimCard { SimCardNo = "921907126", SPackageId = 1 })).Should().ThrowAsync<DbUpdateException>();
    }
}
