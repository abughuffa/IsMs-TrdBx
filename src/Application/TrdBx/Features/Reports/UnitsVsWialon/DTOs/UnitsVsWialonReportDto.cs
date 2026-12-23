using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;

/// <summary>The Units vs Wialon report: rows after filtering, read at <see cref="ReadAt"/>.</summary>
public sealed class UnitsVsWialonReportDto
{
    public required DateOnly Today { get; init; }
    /// <summary>Local time the Wialon data was read.</summary>
    public required DateTime ReadAt { get; init; }
    /// <summary>Number of units Wialon returned in total (before filtering).</summary>
    public required int WialonUnitsRead { get; init; }
    public required IReadOnlyList<UnitsVsWialonRowDto> Rows { get; init; }

    public int Units => Rows.Count;
    public int OnBoth => Rows.Count(r => r.UnitId is not null && r.WialonId is not null);
    public int LocalOnly => Rows.Count(r => r.WialonId is null);
    public int WialonOnly => Rows.Count(r => r.UnitId is null);
    public int Fix => Rows.Count(r => r.Status == ReportStatus.Fix);
    public int Review => Rows.Count(r => r.Status == ReportStatus.Review);
    public int Ok => Rows.Count(r => r.Status == ReportStatus.OK);

    /// <summary>Number of rows having each issue, in catalogue order.</summary>
    public IReadOnlyList<(ReportIssueInfo<UnitsVsWialonIssue> Issue, int Rows)> IssueCounts =>
        UnitsVsWialonIssues.All.Select(i => (i, Rows.Count(r => r.Issues.Contains(i.Issue)))).ToList();
}
