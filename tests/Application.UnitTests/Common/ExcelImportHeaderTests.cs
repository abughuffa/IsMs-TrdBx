#nullable enable
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.Common;

public class ExcelImportHeaderTests
{
    private sealed class Sim
    {
        public string? No { get; set; }
        public string? Iccid { get; set; }
    }

    private static byte[] File(params string[] headers)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Sims");
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
            sheet.Cell(2, i + 1).Value = $"v{i}";
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static Task<CleanArchitecture.Blazor.Application.Common.Interfaces.IResult<IEnumerable<Sim>>> Import(byte[] data) =>
        ExcelServiceFactory().ImportAsync(data, new Dictionary<string, Func<DataRow, Sim, object?>>
        {
            { "SimCardNo", (row, item) => item.No = row["SimCardNo"].ToString() },
            { "ICCID", (row, item) => item.Iccid = row["ICCID"].ToString() }
        }, "Sims");

    private static ExcelService ExcelServiceFactory() => new();

    [TestCase("SimCardNo", "ICCID")]
    [TestCase("رقم الشريحة", "رقم ICCID")]
    public async Task Import_AcceptsEnglishAndArabicHeaders(string no, string iccid)
    {
        var result = await Import(File(no, iccid));

        result.Succeeded.Should().BeTrue();
        result.Data!.Single().Should().BeEquivalentTo(new Sim { No = "v0", Iccid = "v1" });
    }

    [Test]
    public async Task Import_StillRejectsAnUnknownHeader() =>
        (await Import(File("SimCardNo", "Something"))).Succeeded.Should().BeFalse();
}
