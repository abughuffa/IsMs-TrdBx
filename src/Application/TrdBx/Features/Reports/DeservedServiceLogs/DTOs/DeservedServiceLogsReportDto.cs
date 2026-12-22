using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.Analysis;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.DeservedServiceLogs.DTOs;

/// <summary>The Deserved Service Logs report: rows after filtering, with the date range it covers.</summary>
public sealed class DeservedServiceLogsReportDto
{
    public required DateOnly Today { get; init; }
    /// <summary>Null means all dates.</summary>
    public ReportPeriod? Period { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public required IReadOnlyList<DeservedServiceLogRowDto> Rows { get; init; }

    public int Logs => Rows.Count;
    public decimal Amount => Rows.Sum(r => r.Amount);
    public decimal InvoicedAmount => Rows.Sum(r => r.InvoicedAmount);
    public decimal PaidAmount => Rows.Where(r => r.InvoiceState == InvoiceState.Paid).Sum(r => r.InvoicedAmount);
    public int NotInvoiced => Rows.Count(r => r.InvoiceState == InvoiceState.NotInvoiced);
    public decimal NotInvoicedAmount => Rows.Where(r => r.InvoiceState == InvoiceState.NotInvoiced).Sum(r => r.Amount);
    public int Fix => Rows.Count(r => r.Status == ReportStatus.Fix);
    public int Review => Rows.Count(r => r.Status == ReportStatus.Review);
    public int Ok => Rows.Count(r => r.Status == ReportStatus.OK);

    /// <summary>Number of rows having each issue, in catalogue order.</summary>
    public IReadOnlyList<(ReportIssueInfo<DeservedServiceLogIssue> Issue, int Rows)> IssueCounts =>
        DeservedServiceLogIssues.All.Select(i => (i, Rows.Count(r => r.Issues.Contains(i.Issue)))).ToList();
}
