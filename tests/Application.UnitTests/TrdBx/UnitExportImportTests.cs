#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.Import;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Queries.Export;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Services;
using ClosedXML.Excel;
using FluentAssertions;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx;

/// <summary>A file written by Export on the units page can be read back by Import, with rows added by hand.</summary>
public class UnitExportImportTests
{
    private static IStringLocalizer<T> Texts<T>()
    {
        var texts = new Mock<IStringLocalizer<T>>();
        texts.Setup(t => t[It.IsAny<string>()]).Returns((string key) => new LocalizedString(key, key));
        return texts.Object;
    }

    private static async Task<TrdBxTestDb> CreateDbAsync()
    {
        var db = await TrdBxTestDb.CreateAsync();
        await db.SeedAsync(
            new TrackingUnitModel { Id = 1, Name = "M1", WialonName = "M1" },
            new Customer { Id = 1, Name = "C", Account = "C", UserName = "c" });
        return db;
    }

    [Test]
    public async Task ExportedUnits_AndAnAddedRow_CanBeImported()
    {
        await using var source = await CreateDbAsync();
        await source.SeedAsync(
            new TrackingUnit { Id = 5, SNo = "SN-5", TrackingUnitModelId = 1, CustomerId = 1, UStatus = UStatus.InstalledActive, IsOnWialon = true, WStatus = WStatus.Active, WUnitId = 77 },
            new TrackingUnit { Id = 6, SNo = "SN-6", TrackingUnitModelId = 1, UStatus = UStatus.New });
        var config = new TypeAdapterConfig();
        var excel = new ExcelService();
        var export = await new ExportTrackingUnitsQueryHandler(config, source.Factory.Object, excel, Texts<ExportTrackingUnitsQueryHandler>())
            .Handle(new ExportTrackingUnitsQuery { OrderBy = "Id", SortDirection = "Ascending" }, CancellationToken.None);

        using var book = new XLWorkbook(new MemoryStream(export.Data!));
        var sheet = book.Worksheets.First();
        var added = sheet.LastRowUsed()!.RowNumber() + 1;
        foreach (var (column, value) in new[] { ("Id", "0"), ("SNo", "SN-7"), ("UStatus", "New"), ("IsOnWialon", "False") })
            sheet.Cell(added, sheet.Row(1).CellsUsed().Single(c => c.GetString() == column).Address.ColumnNumber).Value = value;
        foreach (var column in new[] { "TrackingUnitModelId", "InsMode" }.Select(name => sheet.Row(1).CellsUsed().FirstOrDefault(c => c.GetString() == name)))
            if (column is not null) sheet.Cell(added, column.Address.ColumnNumber).Value = sheet.Cell(added - 1, column.Address.ColumnNumber).Value;
        TestContext.Out.WriteLine(string.Join(", ", sheet.Row(1).CellsUsed().Select(c => c.GetString())));
        using var file = new MemoryStream();
        book.SaveAs(file);

        await using var target = await CreateDbAsync();
        var result = await new ImportTrackingUnitsCommandHandler(target.Factory.Object, new MapsterObjectMapper(config), excel, Texts<ImportTrackingUnitsCommandHandler>())
            .Handle(new ImportTrackingUnitsCommand("units.xlsx", file.ToArray()), CancellationToken.None);

        result.Succeeded.Should().BeTrue(string.Join("; ", result.Errors));
        await using var context = target.CreateContext();
        var units = await context.TrackingUnits.OrderBy(u => u.SNo).ToListAsync();
        units.Select(u => (u.SNo, u.UStatus, u.WStatus)).Should().Equal(
            ("SN-5", UStatus.InstalledActive, WStatus.Active), ("SN-6", UStatus.New, null), ("SN-7", UStatus.New, null));
    }
}
