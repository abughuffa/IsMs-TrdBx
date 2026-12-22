namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>Severity of a single issue found in a report row.</summary>
public enum IssueSeverity
{
    Note = 0,
    Review = 1,
    Fix = 2
}

/// <summary>Overall status of a report row: the highest severity among its issues.</summary>
public enum ReportStatus
{
    OK = 0,
    Review = 1,
    Fix = 2
}

public static class ReportStatuses
{
    public static ReportStatus FromSeverity(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Fix => ReportStatus.Fix,
        IssueSeverity.Review => ReportStatus.Review,
        _ => ReportStatus.OK
    };
}
