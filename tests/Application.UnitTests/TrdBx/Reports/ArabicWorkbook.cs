#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Reports;

/// <summary>
/// The formulas count cells by their text ("Fix", "Expired"), so a workbook in Arabic only calculates
/// correctly when its criteria and its cells use the same translation.
/// </summary>
internal static class ArabicWorkbook
{
    public static async Task ShouldCalculateLikeEnglish(Func<ReportWorkbook> build)
    {
        using var english = await Render(build, "en-US");
        using var arabic = await Render(build, "ar-LY");

        arabic.Worksheets.Count.Should().Be(english.Worksheets.Count);
        var formulas = 0;
        foreach (var (en, ar) in english.Worksheets.Zip(arabic.Worksheets))
        {
            ar.Name.Should().MatchRegex(@"\p{IsArabic}");
            foreach (var cell in en.CellsUsed(c => c.HasFormula))
            {
                formulas++;
                ar.Cell(cell.Address.RowNumber, cell.Address.ColumnNumber).Value.ToString(CultureInfo.InvariantCulture)
                    .Should().Be(cell.Value.ToString(CultureInfo.InvariantCulture), $"{en.Name}!{cell.Address} is {cell.FormulaA1}");
            }
        }
        formulas.Should().BePositive();

        var headers = arabic.Worksheets.Last().Row(1).CellsUsed().Select(c => c.GetString()).ToList();
        headers.Should().OnlyHaveUniqueItems();
    }

    private static async Task<XLWorkbook> Render(Func<ReportWorkbook> build, string culture)
    {
        var (ui, current) = (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var bytes = await new ReportExcelService(NullLogger<ReportExcelService>.Instance).RenderAsync(build());
            return new XLWorkbook(new MemoryStream(bytes));
        }
        finally
        {
            (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture) = (ui, current);
        }
    }
}
