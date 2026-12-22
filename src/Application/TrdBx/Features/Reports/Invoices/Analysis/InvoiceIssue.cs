using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;

public enum InvoiceIssue
{
    Overdue,
    TotalMismatch,
    PaidMismatch,
    NoLogs,
    LogFlags
}

/// <summary>Catalogue of the Invoices checks.</summary>
public static class InvoiceIssues
{
    public static IReadOnlyList<ReportIssueInfo<InvoiceIssue>> All { get; } =
    [
        new(InvoiceIssue.Overdue, "OVERDUE", IssueSeverity.Fix,
            "Not paid or canceled, and the due date has passed",
            "Collect the payment, or bring the draft forward."),
        new(InvoiceIssue.TotalMismatch, "TOTAL-MISMATCH", IssueSeverity.Fix,
            "Total differs from its item groups, or Grand Total differs from Total - Discount + Tax",
            "Recalculate the invoice."),
        new(InvoiceIssue.PaidMismatch, "PAID-MISMATCH", IssueSeverity.Fix,
            "Payment does not fit the status (Paid but not fully paid or no payment date; Partially paid with nothing or everything paid)",
            "Correct the payment."),
        new(InvoiceIssue.NoLogs, "NO-LOGS", IssueSeverity.Review,
            "The invoice has no service logs",
            "Add its service logs, or cancel it."),
        new(InvoiceIssue.LogFlags, "LOG-FLAGS", IssueSeverity.Review,
            "A service log on the invoice is not deserved or not billed",
            "Align the service log flags."),
    ];

    private static readonly Dictionary<InvoiceIssue, ReportIssueInfo<InvoiceIssue>> ByIssue = All.ToDictionary(i => i.Issue);

    public static ReportIssueInfo<InvoiceIssue> Get(InvoiceIssue issue) => ByIssue[issue];
}
