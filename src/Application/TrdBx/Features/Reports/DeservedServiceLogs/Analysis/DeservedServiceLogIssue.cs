using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;

public enum DeservedServiceLogIssue
{
    NotInvoiced,
    BilledWithoutInvoice,
    InvoicedNotBilled
}

/// <summary>Catalogue of the Deserved Service Logs checks.</summary>
public static class DeservedServiceLogIssues
{
    public static IReadOnlyList<ReportIssueInfo<DeservedServiceLogIssue>> All { get; } =
    [
        new(DeservedServiceLogIssue.NotInvoiced, "NOT-INVOICED", IssueSeverity.Fix,
            "Deserved service log is not on any invoice",
            "Add it to the next invoice, or mark it not deserved.",
            "Review when the amount is 0"),
        new(DeservedServiceLogIssue.BilledWithoutInvoice, "BILLED-NO-INVOICE", IssueSeverity.Fix,
            "IsBilled is set but the service log is not on any invoice",
            "Invoice it, or clear IsBilled."),
        new(DeservedServiceLogIssue.InvoicedNotBilled, "INVOICED-NOT-BILLED", IssueSeverity.Fix,
            "The service log is on an invoice but IsBilled is not set",
            "Set IsBilled."),
    ];

    private static readonly Dictionary<DeservedServiceLogIssue, ReportIssueInfo<DeservedServiceLogIssue>> ByIssue =
        All.ToDictionary(i => i.Issue);

    public static ReportIssueInfo<DeservedServiceLogIssue> Get(DeservedServiceLogIssue issue) => ByIssue[issue];
}
