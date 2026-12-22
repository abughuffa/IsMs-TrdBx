namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>
/// Catalogue entry of a report check. <paramref name="SeverityNote"/> explains a severity that depends on the row,
/// for example "Review when the amount is 0".
/// </summary>
public sealed record ReportIssueInfo<TIssue>(
    TIssue Issue,
    string Code,
    IssueSeverity Severity,
    string Meaning,
    string Recommendation,
    string? SeverityNote = null) where TIssue : struct, Enum;
