#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.Common.Constants;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.Common;

public class DateFormatsTests
{
    private CultureInfo _culture = null!;

    [SetUp]
    public void Remember() => _culture = CultureInfo.CurrentCulture;

    [TearDown]
    public void Restore() => CultureInfo.CurrentCulture = _culture;

    [Test]
    public void EverySupportedLanguage_WritesDatesTheSameWay()
    {
        foreach (var culture in DateFormats.SupportedCultures())
        {
            new DateOnly(2026, 3, 5).ToString(culture).Should().Be("2026-03-05", culture.Name);
            new DateTime(2026, 3, 5, 14, 0, 0).ToString(culture).Should().StartWith("2026-03-05 ", culture.Name);
        }
    }

    [TestCase("ar-LY", "2026-03-05")]
    [TestCase("en-US", "2026-03-05")]
    [TestCase("ar-LY", "2026-03-05 00:00:00")]
    // Text in another format keeps the order of the language it was always read in.
    [TestCase("ar-LY", "5/3/2026")]
    [TestCase("en-US", "3/5/2026")]
    public void ParseCell_ReadsTheFifthOfMarch(string language, string text)
    {
        CultureInfo.CurrentCulture = DateFormats.Culture(language);
        DateFormats.ParseCell(text).Should().Be(new DateTime(2026, 3, 5));
        DateFormats.ParseCell(new DateTime(2026, 3, 5)).Should().Be(new DateTime(2026, 3, 5));
    }

    [Test]
    public void ParseCell_RejectsOtherText()
    {
        DateFormats.TryParseCell("soon", out _).Should().BeFalse();
        DateFormats.TryParseCell(DBNull.Value, out _).Should().BeFalse();
        FluentActions.Invoking(() => DateFormats.ParseCell("soon")).Should().Throw<FormatException>();
    }

    [Test]
    public async Task Export_WritesRealDatesInTheFormat_AndImportReadsThemBack()
    {
        var bytes = await new ExcelService().ExportAsync([1], new Dictionary<string, Func<int, object?>>
        {
            { "Day", _ => new DateOnly(2026, 3, 5) },
            { "Time", _ => new DateTime(2026, 3, 5, 14, 30, 0) }
        });

        using (var workbook = new XLWorkbook(new MemoryStream(bytes)))
        {
            var sheet = workbook.Worksheets.First();
            sheet.Cell(2, 1).DataType.Should().Be(XLDataType.DateTime);
            sheet.Cell(2, 1).GetFormattedString(CultureInfo.InvariantCulture).Should().Be("2026-03-05");
            sheet.Cell(2, 2).GetFormattedString(CultureInfo.InvariantCulture).Should().Be("2026-03-05 14:30:00");
        }

        CultureInfo.CurrentCulture = DateFormats.Culture("ar-LY");
        var result = await new ExcelService().ImportAsync<List<DateTime>>(bytes, new()
        {
            { "Day", (row, list) => { list.Add(DateFormats.ParseCell(row["Day"])); return null; } }
        });
        result.Data!.Single().Should().Equal(new DateTime(2026, 3, 5));
    }
}
