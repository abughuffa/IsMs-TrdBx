using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;

/// <summary>The Customers vs Wialon report: rows after filtering, read at <see cref="ReadAt"/>.</summary>
public sealed class CustomersVsWialonReportDto
{
    /// <summary>Local time the Wialon data was read.</summary>
    public required DateTime ReadAt { get; init; }
    /// <summary>Number of users Wialon returned in total (before filtering).</summary>
    public required int WialonUsersRead { get; init; }
    public required IReadOnlyList<CustomersVsWialonRowDto> Rows { get; init; }

    public int Customers => Rows.Count;
    public int OnBoth => Rows.Count(r => r.CustomerId is not null && r.WialonUserId is not null);
    public int LocalOnly => Rows.Count(r => r.WialonUserId is null);
    public int WialonOnly => Rows.Count(r => r.CustomerId is null);
    public int Fix => Rows.Count(r => r.Status == ReportStatus.Fix);
    public int Review => Rows.Count(r => r.Status == ReportStatus.Review);
    public int Ok => Rows.Count(r => r.Status == ReportStatus.OK);

    /// <summary>Number of rows having each issue, in catalogue order.</summary>
    public IReadOnlyList<(ReportIssueInfo<CustomersVsWialonIssue> Issue, int Rows)> IssueCounts =>
        CustomersVsWialonIssues.All.Select(i => (i, Rows.Count(r => r.Issues.Contains(i.Issue)))).ToList();
}
