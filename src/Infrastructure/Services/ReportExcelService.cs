using ClosedXML.Excel;
using CleanArchitecture.Blazor.Application.Common.Models.Reports;

namespace CleanArchitecture.Blazor.Infrastructure.Services;

/// <summary>Renders a <see cref="ReportWorkbook"/> with ClosedXML.</summary>
public class ReportExcelService : IReportExcelService
{
    private readonly ILogger<ReportExcelService> _logger;

    public ReportExcelService(ILogger<ReportExcelService> logger) => _logger = logger;

    public Task<byte[]> RenderAsync(ReportWorkbook workbook, CancellationToken cancellationToken = default)
    {
        using var xl = new XLWorkbook();
        xl.Style.Font.FontName = workbook.FontName;
        xl.Style.Font.FontSize = workbook.FontSize;

        foreach (var sheet in workbook.Sheets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ws = xl.Worksheets.Add(sheet.Name);
            ws.Style.Font.FontName = workbook.FontName;
            ws.Style.Font.FontSize = workbook.FontSize;

            foreach (var (column, width) in sheet.ColumnWidths) ws.Column(column).Width = width;
            foreach (var (row, height) in sheet.RowHeights) ws.Row(row).Height = height;

            foreach (var cell in sheet.Cells)
            {
                var xc = ws.Cell(cell.Row, cell.Column);
                if (cell.Formula is not null)
                    xc.FormulaA1 = cell.Formula;
                else if (cell.Style.Text)
                    xc.SetValue(cell.Value?.ToString() ?? string.Empty);
                else
                    xc.Value = ToCellValue(cell.Value);
                ApplyStyle(xc.Style, cell.Style, workbook);
            }

            foreach (var merge in sheet.Merges)
                ws.Range(merge.Row, merge.FirstColumn, merge.Row, merge.LastColumn).Merge();

            if (sheet.Table is { } table)
            {
                var xt = ws.Range(table.HeaderRow, table.FirstColumn, table.LastRow, table.LastColumn).CreateTable(table.Name);
                xt.Theme = XLTableTheme.TableStyleLight1;
                xt.ShowRowStripes = false;
                xt.ShowAutoFilter = true;
            }

            if (sheet.FreezeRows > 0 || sheet.FreezeColumns > 0)
                ws.SheetView.Freeze(sheet.FreezeRows, sheet.FreezeColumns);
        }

        // Store calculated values so previewers that do not recalculate still show the counts.
        // Excel recalculates on open either way.
        try
        {
            xl.RecalculateAllFormulas();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not pre-calculate report formulas; Excel will calculate them on open");
        }

        using var stream = new MemoryStream();
        xl.SaveAs(stream);
        return Task.FromResult(stream.ToArray());
    }

    private static XLCellValue ToCellValue(object? value) => value switch
    {
        null => Blank.Value,
        string s => s,
        bool b => b,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        DateTime dt => dt,
        int n => n,
        long n => n,
        decimal n => (double)n,
        double n => n,
        float n => n,
        _ => value.ToString() ?? string.Empty
    };

    private static void ApplyStyle(IXLStyle style, ReportCellStyle s, ReportWorkbook workbook)
    {
        if (s.Bold) style.Font.Bold = true;
        if (s.Italic) style.Font.Italic = true;
        style.Font.FontSize = s.FontSize ?? workbook.FontSize;
        if (s.FontColor is not null) style.Font.FontColor = XLColor.FromHtml("#" + s.FontColor);
        if (s.Fill is not null)
        {
            style.Fill.PatternType = XLFillPatternValues.Solid;
            style.Fill.BackgroundColor = XLColor.FromHtml("#" + s.Fill);
        }
        if (s.NumberFormat is not null) style.NumberFormat.Format = s.NumberFormat;
        else if (s.Text) style.NumberFormat.Format = "@";
        if (s.Wrap) style.Alignment.WrapText = true;
        style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        if (s.Center) style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        if (s.Border)
        {
            var color = XLColor.FromHtml("#BFBFBF");
            style.Border.TopBorder = style.Border.BottomBorder = XLBorderStyleValues.Thin;
            style.Border.LeftBorder = style.Border.RightBorder = XLBorderStyleValues.Thin;
            style.Border.TopBorderColor = style.Border.BottomBorderColor = color;
            style.Border.LeftBorderColor = style.Border.RightBorderColor = color;
        }
    }
}
