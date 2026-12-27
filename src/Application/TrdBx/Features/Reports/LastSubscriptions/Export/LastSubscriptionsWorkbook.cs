using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Export;

/// <summary>
/// Lays out the Last Subscriptions report as three sheets: Summary, By Parent and Last Subscriptions (details).
/// Summary and By Parent counts are COUNTIF/COUNTIFS formulas over the detail sheet.
/// </summary>
public static class LastSubscriptionsWorkbook
{
    public const string SummarySheet = "Summary";
    public const string ByParentSheet = "By Parent";
    public const string DetailSheet = "Last Subscriptions";

    private static readonly Dictionary<ReportStatus, string> StatusFill = new()
    {
        [ReportStatus.Fix] = "F8CBAD",
        [ReportStatus.Review] = "FFE699",
        [ReportStatus.OK] = "C6EFCE"
    };

    private sealed record Column(string Key, string Header, double Width, Func<LastSubscriptionRowDto, object?> Value, ReportCellStyle? Style = null);

    private static readonly ReportCellStyle DateStyle = ReportCellStyle.Grid with { NumberFormat = "yyyy-mm-dd" };
    private static readonly ReportCellStyle FeesStyle = ReportCellStyle.Grid with { NumberFormat = "0.000" };
    private static readonly ReportCellStyle TextStyle = ReportCellStyle.Grid with { Text = true };

    private static readonly IReadOnlyList<Column> Columns =
    [
        new("parent", "Parent", 26, r => r.Parent),
        new("child", "Child", 30, r => r.Child),
        new("sno", "SNo", 18, r => r.SNo, TextStyle),
        new("uname", "UnitName", 32, r => r.UnitName),
        new("ustatus", "Unit Status", 20, r => r.UnitStatus.GetLocalizedName()),
        new("slid", "ServiceLog Id", 10, r => r.ServiceLogId),
        new("sldesc", "ServiceLog Description", 44, r => r.ServiceLogDescription),
        new("subid", "Sub Id", 9, r => r.SubscriptionId),
        new("subdesc", "Subscription Description", 44, r => r.SubscriptionDescription),
        new("ss", "Sub SsDate", 12, r => r.SsDate, DateStyle),
        new("se", "Sub SeDate", 12, r => r.SeDate, DateStyle),
        new("billed", "IsBilled", 9, r => YesNo(r.IsBilled)),
        new("serviceno", "Service No", 14, r => r.ServiceNo),
        new("task", "Service Task", 22, r => r.ServiceTask.GetLocalizedName()),
        new("fees", "Daily Fees", 10, r => r.DailyFees, FeesStyle),
        new("invoiced", "Invoiced", 9, r => YesNo(r.Invoiced)),
        new("state", "Sub State", 22, r => r.SubStateText),
        new("status", "Status", 9, r => AppText.Get(r.Status.ToString())),
        new("issues", "Issues", 24, r => r.IssueCodes),
        new("notes", "Notes", 60, r => r.Notes),
        new("recs", "Recommendation", 55, r => r.Recommendation),
    ];

    public static string FileName(LastSubscriptionsReportDto report) =>
        $"LastSubscriptions-{ReportPeriods.FileToken(report.Period)}-{report.Today:yyyy-MM-dd}.xlsx";

    public static ReportWorkbook Build(LastSubscriptionsReportDto report, DateTime generatedAt)
    {
        var workbook = new ReportWorkbook();
        var summary = workbook.AddSheet(AppText.Get(SummarySheet));
        var byParent = workbook.AddSheet(AppText.Get(ByParentSheet));
        var detail = workbook.AddSheet(AppText.Get(DetailSheet));

        var lastRow = WriteDetail(detail, report);
        string Range(string key) => detail.ColumnRange(ColumnIndex(key), 2, Math.Max(lastRow, 2));

        var phrase = AppText.Get(ReportPeriods.Phrase(report.Period));
        string[] states = [AppText.Get("Expired"), AppText.Get("Due {0}", phrase), AppText.Get("Active beyond {0}", phrase)];

        WriteByParent(byParent, report, states, Range);
        WriteSummary(summary, report, states, generatedAt, Range);
        return workbook;
    }

    private static int WriteDetail(ReportSheet sheet, LastSubscriptionsReportDto report)
    {
        for (var c = 0; c < Columns.Count; c++)
        {
            sheet.Value(1, c + 1, AppText.Get(Columns[c].Header), ReportCellStyle.Header).Width(c + 1, Columns[c].Width);
        }

        var statusColumn = ColumnIndex("status");
        var row = 1;
        foreach (var item in report.Rows)
        {
            row++;
            for (var c = 0; c < Columns.Count; c++)
            {
                var style = Columns[c].Style ?? ReportCellStyle.Grid;
                if (c + 1 == statusColumn) style = style with { Bold = true, Fill = StatusFill[item.Status] };
                sheet.Value(row, c + 1, Columns[c].Value(item), style);
            }
        }

        sheet.FreezeRows = 1;
        sheet.FreezeColumns = 4;
        sheet.Table = new ReportTable("LastSubscriptions", 1, 1, Math.Max(row, 2), Columns.Count);
        return row;
    }

    private static void WriteByParent(ReportSheet sheet, LastSubscriptionsReportDto report, string[] states, Func<string, string> range)
    {
        string[] headers = ["Parent", "Units", "Fix", "Review", "OK", .. states];
        for (var c = 0; c < headers.Length; c++) sheet.Value(1, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        sheet.Width(1, 44);
        for (var c = 2; c <= headers.Length; c++) sheet.Width(c, 13);

        var parents = report.Rows.Select(r => r.Parent).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
        var row = 1;
        foreach (var parent in parents)
        {
            row++;
            sheet.Value(row, 1, parent);
            sheet.Formula(row, 2, $"COUNTIF({range("parent")},$A{row})");
            string[] statuses = ["Fix", "Review", "OK"];
            for (var i = 0; i < statuses.Length; i++)
                sheet.Formula(row, 3 + i, $"COUNTIFS({range("parent")},$A{row},{range("status")},\"{AppText.Get(statuses[i])}\")");
            for (var i = 0; i < states.Length; i++)
                sheet.Formula(row, 6 + i, $"COUNTIFS({range("parent")},$A{row},{range("state")},\"{states[i]}\")");
        }

        var total = row + 1;
        sheet.Value(total, 1, AppText.Get("Total"), ReportCellStyle.Bold10);
        for (var c = 2; c <= headers.Length; c++)
        {
            var letter = ReportSheet.ColumnLetter(c);
            sheet.Formula(total, c, row >= 2 ? $"SUM({letter}2:{letter}{row})" : "0", ReportCellStyle.Bold10);
        }
        sheet.FreezeRows = 1;
        sheet.FreezeColumns = 1;
    }

    private static void WriteSummary(ReportSheet sheet, LastSubscriptionsReportDto report, string[] states,
        DateTime generatedAt, Func<string, string> range)
    {
        sheet.Width(1, 22).Width(2, 62).Width(3, 10).Width(4, 10).Width(5, 58);
        sheet.Value(1, 1, AppText.Get("Active units: last subscription"), ReportCellStyle.Title);
        sheet.Value(2, 1,
            AppText.Get("Scope: tracking units with an active installed status. Period: {0}, from {1:yyyy-MM-dd} to {2:yyyy-MM-dd}. Generated {3:yyyy-MM-dd HH:mm}.", AppText.Get(ReportPeriods.Phrase(report.Period)), report.Today, report.PeriodEnd, generatedAt),
            ReportCellStyle.Small);
        sheet.Value(3, 1,
            AppText.Get("Last subscription = latest SeDate, then SsDate, then id. IsBilled = service log's IsBilled flag; Invoiced = subscription is on an invoice item. Checks are evaluated as of today."),
            ReportCellStyle.Small);

        var row = 5;
        sheet.Value(row, 1, AppText.Get("Key figures"), ReportCellStyle.Bold10);
        var figures = new List<(string Label, string Formula)>
        {
            ("Units", $"COUNTA({range("sno")})"),
            ("Fix", $"COUNTIF({range("status")},\"{AppText.Get("Fix")}\")"),
            ("Review", $"COUNTIF({range("status")},\"{AppText.Get("Review")}\")"),
            ("OK", $"COUNTIF({range("status")},\"{AppText.Get("OK")}\")"),
        };
        figures.AddRange(states.Select(s => (s, $"COUNTIF({range("state")},\"{s}\")")));
        figures.AddRange(report.Rows.Select(r => r.UnitStatus).Distinct().OrderBy(s => s)
            .Select(s => (AppText.Get("Unit status: {0}", s.GetLocalizedName()), $"COUNTIF({range("ustatus")},\"{s.GetLocalizedName()}\")")));
        figures.Add(("IsBilled = Yes", $"COUNTIF({range("billed")},\"{AppText.Get("Yes")}\")"));
        figures.Add(("IsBilled = No", $"COUNTIF({range("billed")},\"{AppText.Get("No")}\")"));
        figures.Add(("On an invoice", $"COUNTIF({range("invoiced")},\"{AppText.Get("Yes")}\")"));
        figures.Add(("Zero daily fees", $"COUNTIF({range("fees")},0)"));
        foreach (var (label, formula) in figures)
        {
            row++;
            sheet.Value(row, 1, AppText.Get(label));
            sheet.Formula(row, 3, formula, ReportCellStyle.Bold10);
        }
        if (report.UnitsWithoutSubscription.Count > 0)
        {
            row++;
            sheet.Value(row, 1, AppText.Get("Units without any subscription"));
            sheet.Value(row, 3, report.UnitsWithoutSubscription.Count, ReportCellStyle.Bold10);
            sheet.Value(row, 5, string.Join(", ", report.UnitsWithoutSubscription), ReportCellStyle.Grid);
        }

        row += 2;
        sheet.Value(row, 1, AppText.Get("Issues and recommendations"), ReportCellStyle.Bold10);
        row++;
        string[] headers = ["Code", "Meaning", "Units", "Severity", "Recommendation"];
        for (var c = 0; c < headers.Length; c++) sheet.Value(row, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        foreach (var issue in LastSubscriptionIssues.All)
        {
            row++;
            sheet.Value(row, 1, issue.Code, ReportCellStyle.Grid);
            sheet.Value(row, 2, AppText.Get(issue.Meaning), ReportCellStyle.Grid);
            sheet.Formula(row, 3, $"COUNTIF({range("issues")},\"*{issue.Code}*\")", ReportCellStyle.Grid);
            var fill = issue.Severity switch
            {
                IssueSeverity.Fix => StatusFill[ReportStatus.Fix],
                IssueSeverity.Review => StatusFill[ReportStatus.Review],
                _ => null
            };
            sheet.Value(row, 4, AppText.Get(issue.Severity.ToString()), ReportCellStyle.Grid with { Fill = fill });
            sheet.Value(row, 5, AppText.Get(issue.Recommendation), ReportCellStyle.Grid);
        }

        row += 2;
        sheet.Value(row, 1, AppText.Get("Status legend"), ReportCellStyle.Bold10);
        foreach (var (status, text) in new[]
                 {
                     (ReportStatus.Fix, "Data error or overdue action"),
                     (ReportStatus.Review, "Needs a business decision or check"),
                     (ReportStatus.OK, "No issue found; notes only")
                 })
        {
            row++;
            sheet.Value(row, 1, AppText.Get(status.ToString()), ReportCellStyle.Bold10 with { Fill = StatusFill[status] });
            sheet.Value(row, 2, AppText.Get(text));
        }

        row += 2;
        sheet.Value(row, 1, AppText.Get("Limits"), ReportCellStyle.Bold10);
        sheet.Value(++row, 1,
            AppText.Get("Not checked: gaps between subscriptions (units can stay inactive and be activated later), the service log task of data-upload subscriptions and later service logs without a subscription (some service logs have none), and service logs under another customer of the same group."),
            ReportCellStyle.Small);
        sheet.Value(++row, 1,
            AppText.Get("DESC-DATE reads dates written as (dd-mm-yyyy) or m/d/yyyy; other description formats are not checked."),
            ReportCellStyle.Small);
    }

    private static int ColumnIndex(string key)
    {
        for (var i = 0; i < Columns.Count; i++)
            if (Columns[i].Key == key) return i + 1;
        throw new ArgumentOutOfRangeException(nameof(key), key, null);
    }

    private static string YesNo(bool value) => AppText.Get(value ? "Yes" : "No");
}
