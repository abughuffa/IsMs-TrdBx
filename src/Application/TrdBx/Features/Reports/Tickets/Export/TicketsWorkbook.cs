using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common.ReportWorkbookParts;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Export;

/// <summary>
/// Lays out the Tickets report as three sheets: Summary, By Parent and Tickets (details).
/// Summary and By Parent figures are COUNTIF formulas over the detail sheet.
/// </summary>
public static class TicketsWorkbook
{
    public const string SummarySheet = "Summary";
    public const string ByParentSheet = "By Parent";
    public const string DetailSheet = "Tickets";

    private static readonly ReportCellStyle CountStyle = ReportCellStyle.Grid with { NumberFormat = "0" };

    private static readonly IReadOnlyList<ReportColumn<TicketRowDto>> Columns =
    [
        new("ticketno", "Ticket No", 14, r => r.TicketNo, TextStyle),
        new("task", "Service Task", 26, r => r.ServiceTask.GetLocalizedName()),
        new("ticketstatus", "Ticket Status", 12, r => r.TicketStatus.GetLocalizedName()),
        new("created", "Created Date", 12, r => r.CreatedDate, DateStyle),
        new("accepted", "Accepted Date", 12, r => r.AcceptedDate, DateStyle),
        new("closed", "Closed Date", 12, r => r.ClosedDate, DateStyle),
        new("waiting", "Days Waiting", 10, r => r.DaysWaiting, CountStyle),
        new("toclose", "Days To Close", 10, r => r.DaysToClose, CountStyle),
        new("parent", "Parent", 26, r => r.Parent),
        new("customer", "Customer", 30, r => r.Customer),
        new("sno", "SNo", 18, r => r.SNo, TextStyle),
        new("ustatus", "Unit Status", 20, r => r.UnitStatus.GetLocalizedName()),
        new("serviceno", "Service No", 14, r => r.ServiceNo, TextStyle),
        new("servicedate", "Service Date", 12, r => r.ServiceDate, DateStyle),
        new("description", "Description", 40, r => r.Description),
        new("ticketnote", "Ticket Note", 30, r => r.TicketNote),
        new("status", "Status", 9, r => AppText.Get(r.Status.ToString())),
        new("issues", "Issues", 18, r => r.IssueCodes),
        new("notes", "Notes", 50, r => r.Notes),
        new("recs", "Recommendation", 45, r => r.Recommendation),
    ];

    public static string FileName(TicketsReportDto report) =>
        $"Tickets-{ReportPeriods.FileToken(report.Period)}-{report.Today:yyyy-MM-dd}.xlsx";

    public static ReportWorkbook Build(TicketsReportDto report, DateTime generatedAt)
    {
        var workbook = new ReportWorkbook();
        var summary = workbook.AddSheet(AppText.Get(SummarySheet));
        var byParent = workbook.AddSheet(AppText.Get(ByParentSheet));
        var detail = workbook.AddSheet(AppText.Get(DetailSheet));

        var lastRow = WriteDetail(detail, Columns, report.Rows, r => r.Status, "Tickets", 1);
        string Range(string key) => detail.ColumnRange(ColumnIndex(Columns, key), 2, Math.Max(lastRow, 2));

        WriteByParent(byParent, report, Range);
        WriteSummary(summary, report, generatedAt, Range);
        return workbook;
    }

    private static void WriteByParent(ReportSheet sheet, TicketsReportDto report, Func<string, string> range)
    {
        var ticketStatuses = Enum.GetValues<TicketStatus>().Select(s => s.GetLocalizedName()).ToList();
        var statuses = new[] { "Fix", "Review", "OK" }.Select(s => AppText.Get(s)).ToList();
        List<string> headers = [AppText.Get("Parent"), AppText.Get("Tickets"), .. ticketStatuses, .. statuses];
        for (var c = 0; c < headers.Count; c++) sheet.Value(1, c + 1, headers[c], ReportCellStyle.Header);
        sheet.Width(1, 44);
        for (var c = 2; c <= headers.Count; c++) sheet.Width(c, 13);

        var row = 1;
        foreach (var parent in report.Rows.Select(r => r.Parent).Distinct().OrderBy(p => p, StringComparer.Ordinal))
        {
            row++;
            var p = $"$A{row}";
            sheet.Value(row, 1, parent);
            sheet.Formula(row, 2, $"COUNTIF({range("parent")},{p})");
            for (var i = 0; i < ticketStatuses.Count; i++)
                sheet.Formula(row, 3 + i, $"COUNTIFS({range("parent")},{p},{range("ticketstatus")},\"{ticketStatuses[i]}\")");
            for (var i = 0; i < statuses.Count; i++)
                sheet.Formula(row, 3 + ticketStatuses.Count + i, $"COUNTIFS({range("parent")},{p},{range("status")},\"{statuses[i]}\")");
        }

        var total = row + 1;
        sheet.Value(total, 1, AppText.Get("Total"), ReportCellStyle.Bold10);
        for (var c = 2; c <= headers.Count; c++)
        {
            var letter = ReportSheet.ColumnLetter(c);
            sheet.Formula(total, c, row >= 2 ? $"SUM({letter}2:{letter}{row})" : "0", ReportCellStyle.Bold10);
        }
        sheet.FreezeRows = 1;
        sheet.FreezeColumns = 1;
    }

    private static void WriteSummary(ReportSheet sheet, TicketsReportDto report, DateTime generatedAt, Func<string, string> range)
    {
        sheet.Width(1, 34).Width(2, 58).Width(3, 14).Width(4, 34).Width(5, 50);
        sheet.Value(1, 1, AppText.Get("Tickets: progress and checks"), ReportCellStyle.Title);
        var dates = report.From is { } from ? AppText.Get("created {0:yyyy-MM-dd} to {1:yyyy-MM-dd}", from, report.To) : AppText.Get("all dates");
        sheet.Value(2, 1, AppText.Get("Scope: all tickets, {0}. Checks as of {1:yyyy-MM-dd}. Generated {2:yyyy-MM-dd HH:mm}.", dates, report.Today, generatedAt), ReportCellStyle.Small);
        sheet.Value(3, 1,
            AppText.Get("The customer is the one on the ticket's service log, else the unit's current customer. A service log is matched by unit and task, from 7 days before the ticket was created to 60 days after it was closed."),
            ReportCellStyle.Small);

        var row = 5;
        sheet.Value(row, 1, AppText.Get("Key figures"), ReportCellStyle.Bold10);
        var figures = new List<(string Label, string Formula)> { (AppText.Get("Tickets"), $"COUNTA({range("ticketno")})") };
        figures.AddRange(Enum.GetValues<TicketStatus>().Select(s => (s.GetLocalizedName(), $"COUNTIF({range("ticketstatus")},\"{s.GetLocalizedName()}\")")));
        figures.AddRange(new[] { "Fix", "Review", "OK" }.Select(s => (AppText.Get(s), $"COUNTIF({range("status")},\"{AppText.Get(s)}\")")));
        foreach (var (label, formula) in figures) Figure(label, formula);

        row += 2;
        sheet.Value(row, 1, AppText.Get("Tickets by service task"), ReportCellStyle.Bold10);
        foreach (var name in report.Rows.Select(r => r.ServiceTask).Distinct().Order().Select(t => t.GetLocalizedName()))
            Figure(name, $"COUNTIF({range("task")},\"{name}\")");

        row += 2;
        sheet.Value(row, 1, AppText.Get("Issues and recommendations"), ReportCellStyle.Bold10);
        row = WriteIssues(sheet, row + 1, TicketIssues.All, range("issues"));
        WriteLegend(sheet, row + 2);

        void Figure(string label, string formula)
        {
            row++;
            sheet.Value(row, 1, label);
            sheet.Formula(row, 3, formula, ReportCellStyle.Bold10);
        }
    }
}
