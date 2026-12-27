using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common.ReportWorkbookParts;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Export;

/// <summary>
/// Lays out the Deserved Service Logs report as three sheets: Summary, By Parent and Service Logs (details).
/// Summary and By Parent figures are COUNTIF/SUMIF formulas over the detail sheet.
/// </summary>
public static class DeservedServiceLogsWorkbook
{
    public const string SummarySheet = "Summary";
    public const string ByParentSheet = "By Parent";
    public const string DetailSheet = "Service Logs";

    private static readonly IReadOnlyList<ReportColumn<DeservedServiceLogRowDto>> Columns =
    [
        new("parent", "Parent", 26, r => r.Parent),
        new("customer", "Customer", 30, r => r.Customer),
        new("serviceno", "Service No", 14, r => r.ServiceNo, TextStyle),
        new("task", "Service Task", 24, r => r.ServiceTask.GetLocalizedName()),
        new("serdate", "Service Date", 12, r => r.SerDate, DateStyle),
        new("desc", "Description", 50, r => r.Description),
        new("amount", "Amount", 12, r => r.Amount, MoneyStyle),
        new("billed", "IsBilled", 9, r => YesNo(r.IsBilled)),
        new("invoiceno", "Invoice No", 14, r => r.InvoiceNo, TextStyle),
        new("invoicedate", "Invoice Date", 12, r => r.InvoiceDate, DateStyle),
        new("invoicetype", "Invoice Type", 14, r => r.InvoiceType?.GetLocalizedName()),
        new("invoicestate", "Invoice State", 14, r => r.InvoiceStateText),
        new("invoicecustomer", "Invoice Customer", 30, r => r.InvoiceCustomer),
        new("invoiced", "Invoiced Amount", 14, r => r.InvoicedAmount, MoneyStyle),
        new("status", "Status", 9, r => AppText.Get(r.Status.ToString())),
        new("issues", "Issues", 24, r => r.IssueCodes),
        new("notes", "Notes", 50, r => r.Notes),
        new("recs", "Recommendation", 50, r => r.Recommendation),
    ];

    public static string FileName(DeservedServiceLogsReportDto report) =>
        $"DeservedServiceLogs-{ReportPeriods.FileToken(report.Period)}-{report.Today:yyyy-MM-dd}.xlsx";

    public static ReportWorkbook Build(DeservedServiceLogsReportDto report, DateTime generatedAt)
    {
        var workbook = new ReportWorkbook();
        var summary = workbook.AddSheet(AppText.Get(SummarySheet));
        var byParent = workbook.AddSheet(AppText.Get(ByParentSheet));
        var detail = workbook.AddSheet(AppText.Get(DetailSheet));

        var lastRow = WriteDetail(detail, Columns, report.Rows, r => r.Status, "ServiceLogs", 3);
        string Range(string key) => detail.ColumnRange(ColumnIndex(Columns, key), 2, Math.Max(lastRow, 2));

        WriteByParent(byParent, report, Range);
        WriteSummary(summary, report, generatedAt, Range);
        return workbook;
    }

    private static void WriteByParent(ReportSheet sheet, DeservedServiceLogsReportDto report, Func<string, string> range)
    {
        var notInvoiced = InvoiceState.NotInvoiced.GetLocalizedName();
        var paid = InvoiceState.Paid.GetLocalizedName();
        string[] headers = ["Parent", "Logs", "Amount", "Not invoiced", "Not invoiced amount", "Invoiced amount", "Paid amount", "Fix", "Review", "OK"];
        for (var c = 0; c < headers.Length; c++) sheet.Value(1, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        sheet.Width(1, 44);
        for (var c = 2; c <= headers.Length; c++) sheet.Width(c, 15);

        var money = new HashSet<int> { 3, 5, 6, 7 };
        var row = 1;
        foreach (var parent in report.Rows.Select(r => r.Parent).Distinct().OrderBy(p => p, StringComparer.Ordinal))
        {
            row++;
            var p = $"$A{row}";
            sheet.Value(row, 1, parent);
            sheet.Formula(row, 2, $"COUNTIF({range("parent")},{p})");
            sheet.Formula(row, 3, $"SUMIF({range("parent")},{p},{range("amount")})", MoneyStyle with { Border = false, Wrap = false });
            sheet.Formula(row, 4, $"COUNTIFS({range("parent")},{p},{range("invoicestate")},\"{notInvoiced}\")");
            sheet.Formula(row, 5, $"SUMIFS({range("amount")},{range("parent")},{p},{range("invoicestate")},\"{notInvoiced}\")", MoneyStyle with { Border = false, Wrap = false });
            sheet.Formula(row, 6, $"SUMIF({range("parent")},{p},{range("invoiced")})", MoneyStyle with { Border = false, Wrap = false });
            sheet.Formula(row, 7, $"SUMIFS({range("invoiced")},{range("parent")},{p},{range("invoicestate")},\"{paid}\")", MoneyStyle with { Border = false, Wrap = false });
            string[] statuses = ["Fix", "Review", "OK"];
            for (var i = 0; i < statuses.Length; i++)
                sheet.Formula(row, 8 + i, $"COUNTIFS({range("parent")},{p},{range("status")},\"{AppText.Get(statuses[i])}\")");
        }

        var total = row + 1;
        sheet.Value(total, 1, AppText.Get("Total"), ReportCellStyle.Bold10);
        for (var c = 2; c <= headers.Length; c++)
        {
            var letter = ReportSheet.ColumnLetter(c);
            sheet.Formula(total, c, row >= 2 ? $"SUM({letter}2:{letter}{row})" : "0", money.Contains(c) ? MoneyTotal : ReportCellStyle.Bold10);
        }
        sheet.FreezeRows = 1;
        sheet.FreezeColumns = 1;
    }

    private static void WriteSummary(ReportSheet sheet, DeservedServiceLogsReportDto report, DateTime generatedAt, Func<string, string> range)
    {
        sheet.Width(1, 24).Width(2, 58).Width(3, 14).Width(4, 34).Width(5, 50);
        sheet.Value(1, 1, AppText.Get("Deserved service logs and their invoices"), ReportCellStyle.Title);
        var dates = report.From is { } from ? AppText.Get("service dates {0:yyyy-MM-dd} to {1:yyyy-MM-dd}", from, report.To) : AppText.Get("all service dates");
        sheet.Value(2, 1, AppText.Get("Scope: service logs with IsDeserved = Yes, {0}. Generated {1:yyyy-MM-dd HH:mm}.", dates, generatedAt), ReportCellStyle.Small);
        sheet.Value(3, 1,
            AppText.Get("A service log is invoiced when an invoice item group points to it, whatever the invoice status (a canceled invoice counts). Amount = the service log amount. Invoiced amount = the item group subtotal (service charge plus its subscription items). Paid amount = invoiced amount on Paid invoices."),
            ReportCellStyle.Small);

        var notInvoiced = InvoiceState.NotInvoiced.GetLocalizedName();
        var row = 5;
        sheet.Value(row, 1, AppText.Get("Key figures"), ReportCellStyle.Bold10);
        var figures = new List<(string Label, string Formula, bool Money)>
        {
            ("Service logs", $"COUNTA({range("serviceno")})", false),
            ("Amount", $"SUM({range("amount")})", true),
            ("Invoiced amount", $"SUM({range("invoiced")})", true),
            ("Paid amount", $"SUMIF({range("invoicestate")},\"{InvoiceState.Paid.GetLocalizedName()}\",{range("invoiced")})", true),
            ("Not invoiced", $"COUNTIF({range("invoicestate")},\"{notInvoiced}\")", false),
            ("Not invoiced amount", $"SUMIF({range("invoicestate")},\"{notInvoiced}\",{range("amount")})", true),
            ("Fix", $"COUNTIF({range("status")},\"{AppText.Get("Fix")}\")", false),
            ("Review", $"COUNTIF({range("status")},\"{AppText.Get("Review")}\")", false),
            ("OK", $"COUNTIF({range("status")},\"{AppText.Get("OK")}\")", false),
        };
        figures.AddRange(Enum.GetValues<InvoiceState>().Where(s => s != InvoiceState.NotInvoiced)
            .Select(s => (AppText.Get("Invoice state: {0}", s.GetLocalizedName()), $"COUNTIF({range("invoicestate")},\"{s.GetLocalizedName()}\")", false)));
        foreach (var (label, formula, money) in figures)
        {
            row++;
            sheet.Value(row, 1, AppText.Get(label));
            sheet.Formula(row, 3, formula, money ? MoneyTotal : ReportCellStyle.Bold10);
        }

        row += 2;
        sheet.Value(row, 1, AppText.Get("Issues and recommendations"), ReportCellStyle.Bold10);
        row = WriteIssues(sheet, row + 1, DeservedServiceLogIssues.All, range("issues"));
        WriteLegend(sheet, row + 2);
    }
}
