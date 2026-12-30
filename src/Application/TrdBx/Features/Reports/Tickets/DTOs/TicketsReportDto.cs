using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Analysis;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;

/// <summary>The Tickets report: rows after filtering, with the date range it covers.</summary>
public sealed class TicketsReportDto
{
    public required DateOnly Today { get; init; }
    /// <summary>Null means all dates.</summary>
    public ReportPeriod? Period { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public required IReadOnlyList<TicketRowDto> Rows { get; init; }

    public int Tickets => Rows.Count;
    public int Count(TicketStatus status) => Rows.Count(r => r.TicketStatus == status);
    public int Fix => Rows.Count(r => r.Status == ReportStatus.Fix);
    public int Review => Rows.Count(r => r.Status == ReportStatus.Review);
    public int Ok => Rows.Count(r => r.Status == ReportStatus.OK);

    /// <summary>Number of rows having each issue, in catalogue order.</summary>
    public IReadOnlyList<(ReportIssueInfo<TicketIssue> Issue, int Rows)> IssueCounts =>
        TicketIssues.All.Select(i => (i, Rows.Count(r => r.Issues.Contains(i.Issue)))).ToList();
}
