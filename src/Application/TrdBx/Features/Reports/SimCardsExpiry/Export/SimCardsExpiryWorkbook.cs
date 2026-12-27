using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common.ReportWorkbookParts;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Export;

/// <summary>
/// Lays out the SIM Cards Expiry report as four sheets: Summary, By Date (the timeline), By Parent and SIM Cards
/// (details). Figures are COUNTIF formulas over the detail sheet.
/// </summary>
public static class SimCardsExpiryWorkbook
{
    public const string SummarySheet = "Summary";
    public const string ByDateSheet = "By Date";
    public const string ByParentSheet = "By Parent";
    public const string DetailSheet = "SIM Cards";

    private static readonly ReportCellStyle CountStyle = ReportCellStyle.Grid with { NumberFormat = "0" };

    private static readonly IReadOnlyList<ReportColumn<SimCardExpiryRowDto>> Columns =
    [
        new("parent", "Parent", 26, r => r.Parent),
        new("customer", "Customer", 30, r => r.Customer),
        new("sno", "SNo", 18, r => r.SNo, TextStyle),
        new("uname", "Unit Name", 28, r => r.UnitName),
        new("ustatus", "Unit Status", 20, r => r.UnitStatus.GetLocalizedName()),
        new("sim", "SIM Card No", 13, r => r.SimCardNo, TextStyle),
        new("exdate", "Expiry Date", 12, r => r.ExDate, DateStyle),
        new("days", "Days Left", 10, r => r.DaysLeft, CountStyle),
        new("owned", "Owned", 8, r => r.SimCardId is null ? null : YesNo(r.IsOwned)),
        new("state", "State", 15, r => r.StateText),
        new("status", "Status", 9, r => AppText.Get(r.Status.ToString())),
        new("issues", "Issues", 20, r => r.IssueCodes),
        new("notes", "Notes", 45, r => r.Notes),
        new("recs", "Recommendation", 40, r => r.Recommendation),
    ];

    private static readonly SimExpiryState[] States = Enum.GetValues<SimExpiryState>();

    public static string FileName(SimCardsExpiryReportDto report) => $"SimCardsExpiry-{report.Today:yyyy-MM-dd}.xlsx";

    public static ReportWorkbook Build(SimCardsExpiryReportDto report, DateTime generatedAt)
    {
        var workbook = new ReportWorkbook();
        var summary = workbook.AddSheet(AppText.Get(SummarySheet));
        var byDate = workbook.AddSheet(AppText.Get(ByDateSheet));
        var byParent = workbook.AddSheet(AppText.Get(ByParentSheet));
        var detail = workbook.AddSheet(AppText.Get(DetailSheet));

        var lastRow = WriteDetail(detail, Columns, report.Rows, r => r.Status, "SimCards", 3);
        string Range(string key) => detail.ColumnRange(ColumnIndex(Columns, key), 2, Math.Max(lastRow, 2));

        WriteByDate(byDate, report, Range);
        WriteByParent(byParent, report, Range);
        WriteSummary(summary, report, generatedAt, Range);
        return workbook;
    }

    private static void WriteByDate(ReportSheet sheet, SimCardsExpiryReportDto report, Func<string, string> range)
    {
        string[] headers = ["Expiry Date", "SIM Cards", "Days From Today", "State"];
        for (var c = 0; c < headers.Length; c++) sheet.Value(1, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        sheet.Width(1, 14).Width(2, 12).Width(3, 16).Width(4, 16);

        var row = 1;
        foreach (var day in report.Days)
        {
            row++;
            var days = day.Date.DayNumber - report.Today.DayNumber;
            var state = days < 0 ? SimExpiryState.Expired
                : days <= report.ExpiringWithinDays ? SimExpiryState.ExpiringSoon : SimExpiryState.Valid;
            sheet.Value(row, 1, day.Date, DateStyle);
            sheet.Formula(row, 2, $"COUNTIF({range("exdate")},A{row})", CountStyle);
            sheet.Value(row, 3, days, CountStyle);
            sheet.Value(row, 4, state.GetLocalizedName(), ReportCellStyle.Grid with
            {
                Fill = state switch
                {
                    SimExpiryState.Expired => StatusFill[ReportStatus.Fix],
                    SimExpiryState.ExpiringSoon => StatusFill[ReportStatus.Review],
                    _ => null
                }
            });
        }

        var total = row + 1;
        sheet.Value(total, 1, AppText.Get("Total"), ReportCellStyle.Bold10);
        sheet.Formula(total, 2, row >= 2 ? $"SUM(B2:B{row})" : "0", ReportCellStyle.Bold10);
        sheet.FreezeRows = 1;
    }

    private static void WriteByParent(ReportSheet sheet, SimCardsExpiryReportDto report, Func<string, string> range)
    {
        string[] headers = ["Parent", "Units", .. States.Select(s => s.GetLocalizedName())];
        for (var c = 0; c < headers.Length; c++) sheet.Value(1, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        sheet.Width(1, 44);
        for (var c = 2; c <= headers.Length; c++) sheet.Width(c, 14);

        var row = 1;
        foreach (var parent in report.Rows.Select(r => r.Parent).Distinct().OrderBy(p => p, StringComparer.Ordinal))
        {
            row++;
            var p = $"$A{row}";
            sheet.Value(row, 1, parent);
            sheet.Formula(row, 2, $"COUNTIF({range("parent")},{p})");
            for (var i = 0; i < States.Length; i++)
                sheet.Formula(row, 3 + i, $"COUNTIFS({range("parent")},{p},{range("state")},\"{States[i].GetLocalizedName()}\")");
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

    private static void WriteSummary(ReportSheet sheet, SimCardsExpiryReportDto report, DateTime generatedAt, Func<string, string> range)
    {
        sheet.Width(1, 24).Width(2, 58).Width(3, 12).Width(4, 34).Width(5, 50);
        sheet.Value(1, 1, AppText.Get("SIM cards expiry of installed units"), ReportCellStyle.Title);
        sheet.Value(2, 1,
            AppText.Get("Scope: tracking units Installed & Active (Gprs, Hosting, Active) and their SIM cards. As of {0:yyyy-MM-dd}; expiring soon = within {1} days. Generated {2:yyyy-MM-dd HH:mm}.", report.Today, report.ExpiringWithinDays, generatedAt),
            ReportCellStyle.Small);
        sheet.Value(3, 1, AppText.Get("Expiry date = SimCards.ExDate. Recharging sets it to today + 360 days, for SIM cards owned by the company."), ReportCellStyle.Small);

        var row = 5;
        sheet.Value(row, 1, AppText.Get("Key figures"), ReportCellStyle.Bold10);
        var figures = new List<(string Label, string Formula)> { ("Units", $"COUNTA({range("sno")})") };
        figures.AddRange(States.Select(s => (s.GetLocalizedName(), $"COUNTIF({range("state")},\"{s.GetLocalizedName()}\")")));
        figures.Add(("Not owned", $"COUNTIF({range("owned")},\"{AppText.Get("No")}\")"));
        figures.Add(("Fix", $"COUNTIF({range("status")},\"{AppText.Get("Fix")}\")"));
        figures.Add(("Review", $"COUNTIF({range("status")},\"{AppText.Get("Review")}\")"));
        figures.Add(("OK", $"COUNTIF({range("status")},\"{AppText.Get("OK")}\")"));
        foreach (var (label, formula) in figures)
        {
            row++;
            sheet.Value(row, 1, AppText.Get(label));
            sheet.Formula(row, 3, formula, ReportCellStyle.Bold10);
        }

        row += 2;
        sheet.Value(row, 1, AppText.Get("Issues and recommendations"), ReportCellStyle.Bold10);
        row = WriteIssues(sheet, row + 1, SimCardExpiryIssues.All, range("issues"));
        WriteLegend(sheet, row + 2);
    }
}
