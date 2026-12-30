using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common.ReportWorkbookParts;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Export;

/// <summary>
/// Lays out the Customers vs Wialon report as three sheets: Summary, By Parent and Customers (details).
/// Summary and By Parent figures are COUNTIF formulas over the detail sheet.
/// </summary>
public static class CustomersVsWialonWorkbook
{
    public const string SummarySheet = "Summary";
    public const string ByParentSheet = "By Parent";
    public const string DetailSheet = "Customers";

    private static readonly ReportCellStyle IdStyle = ReportCellStyle.Grid with { NumberFormat = "0" };

    private static readonly IReadOnlyList<ReportColumn<CustomersVsWialonRowDto>> Columns =
    [
        new("parent", "Parent", 26, r => r.Parent),
        new("customer", "Customer", 28, r => r.Customer),
        new("presence", "Presence", 12, r => AppText.Get(r.Presence)),
        new("plan", "Billing Plan", 12, r => r.BillingPlan?.GetLocalizedName()),
        new("available", "Available", 10, r => r.IsAvailable is bool a ? YesNo(a) : null),
        new("luser", "Local User Name", 20, r => r.LocalUserName, TextStyle),
        new("wuser", "Wialon User Name", 20, r => r.WialonUserName, TextStyle),
        new("laccount", "Local Account", 20, r => r.LocalAccount, TextStyle),
        new("waccount", "Wialon Account Name", 20, r => r.WialonAccount, TextStyle),
        new("egroup", "Expected Unit Group", 22, r => r.ExpectedGroupName, TextStyle),
        new("wgroup", "Wialon Unit Group", 22, r => r.WialonGroupName, TextStyle),
        new("luid", "Local User Id", 12, r => r.LocalUserId, IdStyle),
        new("wuid", "Wialon User Id", 12, r => r.WialonUserId, IdStyle),
        new("lgid", "Local Group Id", 12, r => r.LocalGroupId, IdStyle),
        new("wgid", "Wialon Group Id", 12, r => r.WialonGroupId, IdStyle),
        new("eaid", "Expected Account", 12, r => r.ExpectedAccountId, IdStyle),
        new("waid", "Wialon Account", 12, r => r.WialonAccountId, IdStyle),
        new("status", "Status", 9, r => AppText.Get(r.Status.ToString())),
        new("issues", "Issues", 28, r => r.IssueCodes),
        new("notes", "Notes", 60, r => r.Notes),
        new("recs", "Recommendation", 50, r => r.Recommendation),
    ];

    public static string FileName(CustomersVsWialonReportDto report) => $"CustomersVsWialon-{report.ReadAt:yyyy-MM-dd-HHmm}.xlsx";

    public static ReportWorkbook Build(CustomersVsWialonReportDto report)
    {
        var workbook = new ReportWorkbook();
        var summary = workbook.AddSheet(AppText.Get(SummarySheet));
        var byParent = workbook.AddSheet(AppText.Get(ByParentSheet));
        var detail = workbook.AddSheet(AppText.Get(DetailSheet));

        var lastRow = WriteDetail(detail, Columns, report.Rows, r => r.Status, "CustomersVsWialon", 2);
        string Range(string key) => detail.ColumnRange(ColumnIndex(Columns, key), 2, Math.Max(lastRow, 2));

        WriteByParent(byParent, report, Range);
        WriteSummary(summary, report, Range);
        return workbook;
    }

    private static void WriteByParent(ReportSheet sheet, CustomersVsWialonReportDto report, Func<string, string> range)
    {
        string[] presence = ["Both", "Local only", "Wialon only"];
        string[] statuses = ["Fix", "Review", "OK"];
        string[] headers = ["Parent", "Customers", .. presence, .. statuses];
        for (var c = 0; c < headers.Length; c++) sheet.Value(1, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        sheet.Width(1, 44);
        for (var c = 2; c <= headers.Length; c++) sheet.Width(c, 13);

        var row = 1;
        foreach (var parent in report.Rows.Select(r => r.Parent).Distinct().OrderBy(p => p, StringComparer.Ordinal))
        {
            row++;
            var p = $"$A{row}";
            sheet.Value(row, 1, parent);
            sheet.Formula(row, 2, $"COUNTIF({range("parent")},{p})");
            for (var i = 0; i < presence.Length; i++)
                sheet.Formula(row, 3 + i, $"COUNTIFS({range("parent")},{p},{range("presence")},\"{AppText.Get(presence[i])}\")");
            for (var i = 0; i < statuses.Length; i++)
                sheet.Formula(row, 6 + i, $"COUNTIFS({range("parent")},{p},{range("status")},\"{AppText.Get(statuses[i])}\")");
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

    private static void WriteSummary(ReportSheet sheet, CustomersVsWialonReportDto report, Func<string, string> range)
    {
        sheet.Width(1, 24).Width(2, 58).Width(3, 12).Width(4, 34).Width(5, 50);
        sheet.Value(1, 1, AppText.Get("Customers vs Wialon"), ReportCellStyle.Title);
        sheet.Value(2, 1,
            AppText.Get("Scope: available customers, customers not available that still have a Wialon user, and Wialon users with no local customer. Wialon read live at {0:yyyy-MM-dd HH:mm} ({1} Wialon users).", report.ReadAt, report.WialonUsersRead),
            ReportCellStyle.Small);
        sheet.Value(3, 1,
            AppText.Get("A customer is matched by its stored Wialon user id, else by user name. A child's user and unit group belong to its parent's account. Unit groups (child customers and Advanced parents) are named account + Gr for a parent and user name + Gr for a child."),
            ReportCellStyle.Small);

        var row = 5;
        sheet.Value(row, 1, AppText.Get("Key figures"), ReportCellStyle.Bold10);
        var figures = new (string Label, string Formula)[]
        {
            ("Customers", $"COUNTA({range("presence")})"),
            ("On both", $"COUNTIF({range("presence")},\"{AppText.Get("Both")}\")"),
            ("Local only", $"COUNTIF({range("presence")},\"{AppText.Get("Local only")}\")"),
            ("Wialon only", $"COUNTIF({range("presence")},\"{AppText.Get("Wialon only")}\")"),
            ("Fix", $"COUNTIF({range("status")},\"{AppText.Get("Fix")}\")"),
            ("Review", $"COUNTIF({range("status")},\"{AppText.Get("Review")}\")"),
            ("OK", $"COUNTIF({range("status")},\"{AppText.Get("OK")}\")"),
        };
        foreach (var (label, formula) in figures)
        {
            row++;
            sheet.Value(row, 1, AppText.Get(label));
            sheet.Formula(row, 3, formula, ReportCellStyle.Bold10);
        }

        row += 2;
        sheet.Value(row, 1, AppText.Get("Issues and recommendations"), ReportCellStyle.Bold10);
        row = WriteIssues(sheet, row + 1, CustomersVsWialonIssues.All, range("issues"));
        WriteLegend(sheet, row + 2);
    }
}
