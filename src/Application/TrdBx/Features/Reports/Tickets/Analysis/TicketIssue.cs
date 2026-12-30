using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Analysis;

public enum TicketIssue
{
    Late,
    Rejected,
    NoServiceLog
}

/// <summary>Catalogue of the Tickets checks.</summary>
public static class TicketIssues
{
    public static IReadOnlyList<ReportIssueInfo<TicketIssue>> All { get; } =
    [
        new(TicketIssue.Late, "LATE", IssueSeverity.Fix,
            "Opened or accepted, and still not executed more than 7 days after it was created",
            "Carry out the work and close the ticket, or reject it."),
        new(TicketIssue.Rejected, "REJECTED", IssueSeverity.Review,
            "Rejected and not reopened or deleted; the unit cannot get a new ticket meanwhile",
            "Reopen the ticket (UnReject), or delete it."),
        new(TicketIssue.NoServiceLog, "NO-SERVICE-LOG", IssueSeverity.Review,
            "Closed, but the unit has no service log of the same task around the ticket's dates",
            "Record the work as a service log, or check why the ticket was closed."),
    ];

    private static readonly Dictionary<TicketIssue, ReportIssueInfo<TicketIssue>> ByIssue = All.ToDictionary(i => i.Issue);

    public static ReportIssueInfo<TicketIssue> Get(TicketIssue issue) => ByIssue[issue];
}
