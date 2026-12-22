using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.Analysis;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Invoices.DTOs;

/// <summary>The Invoices report: rows after filtering, with the date range it covers.</summary>
public sealed class InvoicesReportDto
{
    public required DateOnly Today { get; init; }
    /// <summary>Null means all dates.</summary>
    public ReportPeriod? Period { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public required IReadOnlyList<InvoiceRowDto> Rows { get; init; }

    public int Invoices => Rows.Count;
    public decimal GrandTotal => Rows.Sum(r => r.GrandTotal);
    public decimal PaidAmount => Rows.Sum(r => r.PaidAmount);
    public decimal Outstanding => Rows.Sum(r => r.Outstanding);
    public int Overdue => Rows.Count(r => r.DaysOverdue > 0);
    public decimal OverdueAmount => Rows.Where(r => r.DaysOverdue > 0).Sum(r => r.Outstanding);
    public int Fix => Rows.Count(r => r.Status == ReportStatus.Fix);
    public int Review => Rows.Count(r => r.Status == ReportStatus.Review);
    public int Ok => Rows.Count(r => r.Status == ReportStatus.OK);

    /// <summary>Number of rows having each issue, in catalogue order.</summary>
    public IReadOnlyList<(ReportIssueInfo<InvoiceIssue> Issue, int Rows)> IssueCounts =>
        InvoiceIssues.All.Select(i => (i, Rows.Count(r => r.Issues.Contains(i.Issue)))).ToList();
}
