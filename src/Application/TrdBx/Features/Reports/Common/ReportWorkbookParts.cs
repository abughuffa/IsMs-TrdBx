using CleanArchitecture.Blazor.Application.Common.Models.Reports;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>A detail-sheet column: key used in formulas, header, width, value and optional style.</summary>
public sealed record ReportColumn<TRow>(string Key, string Header, double Width, Func<TRow, object?> Value, ReportCellStyle? Style = null);

/// <summary>Sheet parts shared by the report workbooks: detail table, issue table, status legend.</summary>
public static class ReportWorkbookParts
{
    public static readonly IReadOnlyDictionary<ReportStatus, string> StatusFill = new Dictionary<ReportStatus, string>
    {
        [ReportStatus.Fix] = "F8CBAD",
        [ReportStatus.Review] = "FFE699",
        [ReportStatus.OK] = "C6EFCE"
    };

    public static readonly ReportCellStyle DateStyle = ReportCellStyle.Grid with { NumberFormat = "yyyy-mm-dd" };
    public static readonly ReportCellStyle MoneyStyle = ReportCellStyle.Grid with { NumberFormat = "#,##0.000" };
    public static readonly ReportCellStyle TextStyle = ReportCellStyle.Grid with { Text = true };
    public static readonly ReportCellStyle MoneyTotal = ReportCellStyle.Bold10 with { NumberFormat = "#,##0.000" };

    public static string YesNo(bool value) => AppText.Get(value ? "Yes" : "No");

    public static int ColumnIndex<TRow>(IReadOnlyList<ReportColumn<TRow>> columns, string key)
    {
        for (var i = 0; i < columns.Count; i++)
            if (columns[i].Key == key) return i + 1;
        throw new ArgumentOutOfRangeException(nameof(key), key, null);
    }

    /// <summary>Writes the header and one row per item, colours the "status" column, and adds an Excel table.</summary>
    /// <returns>The last row written (1 when there are no items).</returns>
    public static int WriteDetail<TRow>(ReportSheet sheet, IReadOnlyList<ReportColumn<TRow>> columns, IEnumerable<TRow> rows,
        Func<TRow, ReportStatus> status, string tableName, int freezeColumns)
    {
        for (var c = 0; c < columns.Count; c++)
            sheet.Value(1, c + 1, AppText.Get(columns[c].Header), ReportCellStyle.Header).Width(c + 1, columns[c].Width);

        var statusColumn = ColumnIndex(columns, "status");
        var row = 1;
        foreach (var item in rows)
        {
            row++;
            for (var c = 0; c < columns.Count; c++)
            {
                var style = columns[c].Style ?? ReportCellStyle.Grid;
                if (c + 1 == statusColumn) style = style with { Bold = true, Fill = StatusFill[status(item)] };
                sheet.Value(row, c + 1, columns[c].Value(item), style);
            }
        }

        sheet.FreezeRows = 1;
        sheet.FreezeColumns = freezeColumns;
        sheet.Table = new ReportTable(tableName, 1, 1, Math.Max(row, 2), columns.Count);
        return row;
    }

    /// <summary>Writes "Code, Meaning, Rows, Severity, Recommendation" starting at <paramref name="row"/>.</summary>
    /// <returns>The last row written.</returns>
    public static int WriteIssues<TIssue>(ReportSheet sheet, int row, IEnumerable<ReportIssueInfo<TIssue>> issues, string issuesRange)
        where TIssue : struct, Enum
    {
        string[] headers = ["Code", "Meaning", "Rows", "Severity", "Recommendation"];
        for (var c = 0; c < headers.Length; c++) sheet.Value(row, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        foreach (var issue in issues)
        {
            row++;
            sheet.Value(row, 1, issue.Code, ReportCellStyle.Grid);
            sheet.Value(row, 2, AppText.Get(issue.Meaning), ReportCellStyle.Grid);
            sheet.Formula(row, 3, $"COUNTIF({issuesRange},\"*{issue.Code}*\")", ReportCellStyle.Grid);
            var fill = issue.Severity switch
            {
                IssueSeverity.Fix => StatusFill[ReportStatus.Fix],
                IssueSeverity.Review => StatusFill[ReportStatus.Review],
                _ => null
            };
            var severity = issue.SeverityNote is null
                ? AppText.Get(issue.Severity.ToString())
                : $"{AppText.Get(issue.Severity.ToString())} ({AppText.Get(issue.SeverityNote)})";
            sheet.Value(row, 4, severity, ReportCellStyle.Grid with { Fill = fill });
            sheet.Value(row, 5, AppText.Get(issue.Recommendation), ReportCellStyle.Grid);
        }
        return row;
    }

    /// <summary>Writes the Fix / Review / OK legend starting at <paramref name="row"/>; returns the last row written.</summary>
    public static int WriteLegend(ReportSheet sheet, int row)
    {
        sheet.Value(row, 1, AppText.Get("Status legend"), ReportCellStyle.Bold10);
        foreach (var (status, text) in new[]
                 {
                     (ReportStatus.Fix, "Data error or overdue action"),
                     (ReportStatus.Review, "Needs a business decision or check"),
                     (ReportStatus.OK, "No issue found")
                 })
        {
            row++;
            sheet.Value(row, 1, AppText.Get(status.ToString()), ReportCellStyle.Bold10 with { Fill = StatusFill[status] });
            sheet.Value(row, 2, AppText.Get(text));
        }
        return row;
    }
}
