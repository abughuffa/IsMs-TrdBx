using CleanArchitecture.Blazor.Application.Common.Models.Reports;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using static CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common.ReportWorkbookParts;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Export;

/// <summary>
/// Lays out the Invoices report as three sheets: Summary, By Parent and Invoices (details).
/// Summary and By Parent figures are COUNTIF/SUMIF formulas over the detail sheet.
/// </summary>
public static class InvoicesWorkbook
{
    public const string SummarySheet = "Summary";
    public const string ByParentSheet = "By Parent";
    public const string DetailSheet = "Invoices";

    private static readonly ReportCellStyle CountStyle = ReportCellStyle.Grid with { NumberFormat = "0" };

    private static readonly IReadOnlyList<ReportColumn<InvoiceRowDto>> Columns =
    [
        new("invoiceno", "Invoice No", 14, r => r.InvoiceNo, TextStyle),
        new("invoicedate", "Invoice Date", 12, r => r.InvoiceDate, DateStyle),
        new("duedate", "Due Date", 12, r => r.DueDate, DateStyle),
        new("type", "Type", 13, r => r.Type.GetLocalizedName()),
        new("invoicestatus", "Invoice Status", 15, r => r.InvoiceStatusText),
        new("parent", "Parent", 26, r => r.Parent),
        new("customer", "Customer", 30, r => r.Customer),
        new("logs", "Service Logs", 10, r => r.ServiceLogs, CountStyle),
        new("total", "Total", 13, r => r.Total, MoneyStyle),
        new("discount", "Discount", 12, r => r.DiscountAmount, MoneyStyle),
        new("tax", "Tax", 12, r => r.TaxAmount, MoneyStyle),
        new("grand", "Grand Total", 13, r => r.GrandTotal, MoneyStyle),
        new("paid", "Paid Amount", 13, r => r.PaidAmount, MoneyStyle),
        new("outstanding", "Outstanding", 13, r => r.Outstanding, MoneyStyle),
        new("paymentdate", "Payment Date", 12, r => r.PaymentDate, DateStyle),
        new("overdue", "Days Overdue", 10, r => r.DaysOverdue, CountStyle),
        new("status", "Status", 9, r => AppText.Get(r.Status.ToString())),
        new("issues", "Issues", 22, r => r.IssueCodes),
        new("notes", "Notes", 50, r => r.Notes),
        new("recs", "Recommendation", 45, r => r.Recommendation),
    ];

    public static string FileName(InvoicesReportDto report) =>
        $"Invoices-{ReportPeriods.FileToken(report.Period)}-{report.Today:yyyy-MM-dd}.xlsx";

    public static ReportWorkbook Build(InvoicesReportDto report, DateTime generatedAt)
    {
        var workbook = new ReportWorkbook();
        var summary = workbook.AddSheet(AppText.Get(SummarySheet));
        var byParent = workbook.AddSheet(AppText.Get(ByParentSheet));
        var detail = workbook.AddSheet(AppText.Get(DetailSheet));

        var lastRow = WriteDetail(detail, Columns, report.Rows, r => r.Status, "Invoices", 1);
        string Range(string key) => detail.ColumnRange(ColumnIndex(Columns, key), 2, Math.Max(lastRow, 2));

        WriteByParent(byParent, report, Range);
        WriteSummary(summary, report, generatedAt, Range);
        return workbook;
    }

    private static void WriteByParent(ReportSheet sheet, InvoicesReportDto report, Func<string, string> range)
    {
        string[] headers = ["Parent", "Invoices", "Grand Total", "Paid", "Outstanding", "Overdue", "Overdue amount", "Fix", "Review", "OK"];
        for (var c = 0; c < headers.Length; c++) sheet.Value(1, c + 1, AppText.Get(headers[c]), ReportCellStyle.Header);
        sheet.Width(1, 44);
        for (var c = 2; c <= headers.Length; c++) sheet.Width(c, 15);

        var plainMoney = MoneyStyle with { Border = false, Wrap = false };
        var money = new HashSet<int> { 3, 4, 5, 7 };
        var row = 1;
        foreach (var parent in report.Rows.Select(r => r.Parent).Distinct().OrderBy(p => p, StringComparer.Ordinal))
        {
            row++;
            var p = $"$A{row}";
            sheet.Value(row, 1, parent);
            sheet.Formula(row, 2, $"COUNTIF({range("parent")},{p})");
            sheet.Formula(row, 3, $"SUMIF({range("parent")},{p},{range("grand")})", plainMoney);
            sheet.Formula(row, 4, $"SUMIF({range("parent")},{p},{range("paid")})", plainMoney);
            sheet.Formula(row, 5, $"SUMIF({range("parent")},{p},{range("outstanding")})", plainMoney);
            sheet.Formula(row, 6, $"COUNTIFS({range("parent")},{p},{range("overdue")},\">0\")");
            sheet.Formula(row, 7, $"SUMIFS({range("outstanding")},{range("parent")},{p},{range("overdue")},\">0\")", plainMoney);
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

    private static void WriteSummary(ReportSheet sheet, InvoicesReportDto report, DateTime generatedAt, Func<string, string> range)
    {
        sheet.Width(1, 24).Width(2, 58).Width(3, 14).Width(4, 34).Width(5, 50);
        sheet.Value(1, 1, AppText.Get("Invoices: amounts, payments and checks"), ReportCellStyle.Title);
        var dates = report.From is { } from ? AppText.Get("invoice dates {0:yyyy-MM-dd} to {1:yyyy-MM-dd}", from, report.To) : AppText.Get("all invoice dates");
        sheet.Value(2, 1, AppText.Get("Scope: all invoices, {0}. Checks as of {1:yyyy-MM-dd}. Generated {2:yyyy-MM-dd HH:mm}.", dates, report.Today, generatedAt), ReportCellStyle.Small);
        sheet.Value(3, 1,
            AppText.Get("Outstanding = Grand Total - Paid Amount (0 for canceled invoices). Days Overdue counts from the due date for invoices that are not Paid or Canceled."),
            ReportCellStyle.Small);

        var row = 5;
        sheet.Value(row, 1, AppText.Get("Key figures"), ReportCellStyle.Bold10);
        var figures = new List<(string Label, string Formula, bool Money)>
        {
            ("Invoices", $"COUNTA({range("invoiceno")})", false),
            ("Grand total", $"SUM({range("grand")})", true),
            ("Paid", $"SUM({range("paid")})", true),
            ("Outstanding", $"SUM({range("outstanding")})", true),
            ("Overdue", $"COUNTIF({range("overdue")},\">0\")", false),
            ("Overdue amount", $"SUMIF({range("overdue")},\">0\",{range("outstanding")})", true),
            ("Fix", $"COUNTIF({range("status")},\"{AppText.Get("Fix")}\")", false),
            ("Review", $"COUNTIF({range("status")},\"{AppText.Get("Review")}\")", false),
            ("OK", $"COUNTIF({range("status")},\"{AppText.Get("OK")}\")", false),
        };
        figures.AddRange(Enum.GetValues<IStatus>()
            .Select(s => (AppText.Get("Invoice status: {0}", InvoiceStates.From(s).GetLocalizedName()), $"COUNTIF({range("invoicestatus")},\"{InvoiceStates.From(s).GetLocalizedName()}\")", false)));
        foreach (var (label, formula, money) in figures)
        {
            row++;
            sheet.Value(row, 1, AppText.Get(label));
            sheet.Formula(row, 3, formula, money ? MoneyTotal : ReportCellStyle.Bold10);
        }

        row += 2;
        sheet.Value(row, 1, AppText.Get("Issues and recommendations"), ReportCellStyle.Bold10);
        row = WriteIssues(sheet, row + 1, InvoiceIssues.All, range("issues"));
        WriteLegend(sheet, row + 2);
    }
}
