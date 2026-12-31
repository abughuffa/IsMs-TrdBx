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
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackedAssets.Commands.Create;
using CleanArchitecture.Blazor.Application.Features.TrackedAssets.Commands.Import;
using CleanArchitecture.Blazor.Application.Features.TrackedAssets.Commands.Update;
using CleanArchitecture.Blazor.Application.Features.TrackedAssets.DTOs;
using CleanArchitecture.Blazor.Domain.Entities;
using FluentAssertions;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.TrackedAssets;

/// <summary>Code, plate and serial number: blank ones are saved as null, and the others must be unique.</summary>
public class TrackedAssetIdentifiersTests
{
    private static readonly MapsterObjectMapper Mapper = new(new TypeAdapterConfig());
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await TrdBxTestDb.CreateAsync();
        await _db.SeedAsync(
            new TrackedAsset { Id = 1, TrackedAssetNo = "2025-1118", TrackedAssetCode = "102-25", TrackedAssetDesc = "One" },
            new TrackedAsset { Id = 2, TrackedAssetNo = "2025-1800", TrackedAssetCode = "401-35", PlateNo = "48-5-21998", VinSerNo = "VIN1", TrackedAssetDesc = "Two" });
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private ValueTask<Result<int>> CreateAsync(string? code, string? plate = null, string? vin = null) =>
        new CreateTrackedAssetCommandHandler(_db.Factory.Object, Mapper, new SubscriptionServices())
            .Handle(new CreateTrackedAssetCommand { TrackedAssetCode = code, PlateNo = plate, VinSerNo = vin, TrackedAssetDesc = "New" }, CancellationToken.None);

    private ValueTask<Result<int>> UpdateAsync(int id, string? code, string? plate = null, string? vin = null) =>
        new UpdateTrackedAssetCommandHandler(Mapper, _db.Factory.Object)
            .Handle(new UpdateTrackedAssetCommand { Id = id, TrackedAssetCode = code, PlateNo = plate, VinSerNo = vin, TrackedAssetDesc = "Edited" }, CancellationToken.None);

    private ValueTask<Result<int>> ImportAsync(params TrackedAssetDto[] rows)
    {
        var excel = new Mock<IExcelService>();
        IResult<IEnumerable<TrackedAssetDto>> read = Result<IEnumerable<TrackedAssetDto>>.Success(rows);
        excel.Setup(e => e.ImportAsync(It.IsAny<byte[]>(), It.IsAny<Dictionary<string, Func<DataRow, TrackedAssetDto, object?>>>(), It.IsAny<string>()))
            .ReturnsAsync(read);
        var localizer = new Mock<IStringLocalizer<ImportTrackedAssetsCommandHandler>>();
        localizer.Setup(l => l[It.IsAny<string>()]).Returns((string key) => new LocalizedString(key, key));
        return new ImportTrackedAssetsCommandHandler(_db.Factory.Object, Mapper, excel.Object, localizer.Object)
            .Handle(new ImportTrackedAssetsCommand("file.xlsx", [1]), CancellationToken.None);
    }

    private static TrackedAssetDto Row(string no, string code, string plate = "") =>
        new() { TrackedAssetNo = no, TrackedAssetCode = code, PlateNo = plate, VinSerNo = "", TrackedAssetDesc = "Imported" };

    private async Task<TrackedAsset> GetAsync(int id)
    {
        await using var context = _db.CreateContext();
        return await context.TrackedAssets.SingleAsync(a => a.Id == id);
    }

    [Test]
    public async Task Several_assets_can_have_blank_values()
    {
        var first = await CreateAsync("900-01", "", " ");
        var second = await CreateAsync(" 900-02 ", "", "");

        (first.Succeeded, second.Succeeded).Should().Be((true, true));
        var asset = await GetAsync(second.Data);
        (asset.TrackedAssetCode, asset.PlateNo, asset.VinSerNo).Should().Be(("900-02", null, null));
    }

    [Test]
    public async Task Several_assets_can_have_no_value_at_all()
    {
        var first = await CreateAsync("");
        var second = await CreateAsync(null);

        (first.Succeeded, second.Succeeded).Should().Be((true, true));
        (await GetAsync(second.Data)).TrackedAssetCode.Should().BeNull();
    }

    [Test]
    public async Task A_blank_code_becomes_the_plate() =>
        (await GetAsync((await CreateAsync("", "5-9999999")).Data)).TrackedAssetCode.Should().Be("5-9999999");

    [TestCase("102-25", null, null, "2025-1118")]
    [TestCase("102-25 ", null, null, "2025-1118")]
    [TestCase("900-03", "48-5-21998", null, "2025-1800")]
    [TestCase("900-03", null, "VIN1", "2025-1800")]
    public async Task Creating_with_a_used_value_is_refused(string code, string? plate, string? vin, string owner)
    {
        var result = await CreateAsync(code, plate, vin);

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.Should().Contain(owner);
    }

    [Test]
    public async Task An_asset_does_not_clash_with_itself() =>
        (await UpdateAsync(2, "401-35", "48-5-21998", "VIN1")).Succeeded.Should().BeTrue();

    [Test]
    public async Task A_cleared_plate_can_be_used_by_another_asset()
    {
        (await UpdateAsync(2, "401-35", "", "VIN1")).Succeeded.Should().BeTrue();

        (await GetAsync(2)).PlateNo.Should().BeNull();
        (await UpdateAsync(1, "102-25", "48-5-21998")).Succeeded.Should().BeTrue();
    }

    [Test]
    public async Task Changing_to_a_used_code_is_refused()
    {
        (await UpdateAsync(2, "102-25")).Succeeded.Should().BeFalse();
        (await GetAsync(2)).TrackedAssetCode.Should().Be("401-35");
    }

    [Test]
    public async Task Import_saves_blank_values_as_null()
    {
        (await ImportAsync(Row("N-1", "A"), Row("N-2", "B"), Row("N-3", ""), Row("N-4", ""))).Succeeded.Should().BeTrue();

        await using var context = _db.CreateContext();
        (await context.TrackedAssets.CountAsync(a => a.PlateNo == null && a.TrackedAssetDesc == "Imported")).Should().Be(4);
    }

    [Test]
    public async Task Import_refuses_the_whole_file_when_a_value_is_used()
    {
        // 102-25 is in the database, P1 twice in the file.
        var result = await ImportAsync(Row("N-1", "A", "P1"), Row("N-2", "102-25"), Row("N-3", "C", "P1"));

        result.Succeeded.Should().BeFalse();
        result.Errors.Should().HaveCount(3);
        result.Errors.Should().Contain(e => e.Contains("2025-1118")).And.Contain(e => e.Contains("N-1"));
        await using var context = _db.CreateContext();
        (await context.TrackedAssets.CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task The_columns_are_unique_in_the_database()
    {
        await using var context = _db.CreateContext();
        context.TrackedAssets.Add(new TrackedAsset { TrackedAssetNo = "N-1", PlateNo = "48-5-21998", TrackedAssetDesc = "Same plate" });

        await FluentActions.Awaiting(() => context.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>();
    }
}
