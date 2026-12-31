using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Tickets.Analysis;

/// <summary>Runs the Tickets checks on one ticket, as of today. Pure logic: no database access.</summary>
public static class TicketAnalyzer
{
    /// <summary>An opened or accepted ticket older than this is late (the LATE text names the same number).</summary>
    public const int LateAfterDays = 7;

    public static TicketRowDto Analyze(TicketSource s, DateOnly today)
    {
        var issues = new List<TicketIssue>();
        var notes = new List<LocalizedText>();
        int? daysWaiting = null;

        switch (s.TicketStatus)
        {
            case TicketStatus.Opened or TicketStatus.Accepted:
                daysWaiting = Math.Max(0, today.DayNumber - s.CreatedDate.DayNumber);
                if (daysWaiting > LateAfterDays)
                {
                    issues.Add(TicketIssue.Late);
                    notes.Add(s.AcceptedDate is { } accepted
                        ? new LocalizedText("Created {0}, accepted {1}, waiting {2} days.", Fmt(s.CreatedDate), Fmt(accepted), daysWaiting)
                        : new LocalizedText("Created {0}, not accepted yet, waiting {1} days.", Fmt(s.CreatedDate), daysWaiting));
                }
                break;
            case TicketStatus.Rejected:
                issues.Add(TicketIssue.Rejected);
                if (!string.IsNullOrWhiteSpace(s.Note)) notes.Add(new LocalizedText("Reason: {0}", s.Note.Trim()));
                break;
            case TicketStatus.Closed when s.ServiceLog is null:
                issues.Add(TicketIssue.NoServiceLog);
                notes.Add(s.OtherServiceLog is { } other
                    ? new LocalizedText("The closest service log of this task is {0} on {1}.", other.ServiceNo, Fmt(other.Date))
                    : new LocalizedText("The unit has no service log of this task."));
                break;
        }

        var infos = issues.Select(TicketIssues.Get).ToList();
        var severity = infos.Count == 0 ? IssueSeverity.Note : infos.Max(i => i.Severity);

        return new TicketRowDto
        {
            TicketId = s.TicketId,
            TicketNo = s.TicketNo,
            ServiceTask = s.ServiceTask,
            TicketStatus = s.TicketStatus,
            Description = s.Description,
            TicketNote = s.Note,
            CreatedDate = s.CreatedDate,
            AcceptedDate = s.AcceptedDate,
            ClosedDate = s.ClosedDate,
            DaysWaiting = daysWaiting,
            DaysToClose = s.ClosedDate is { } closed ? closed.DayNumber - s.CreatedDate.DayNumber : null,
            UnitId = s.UnitId,
            SNo = s.SNo,
            UnitStatus = s.UnitStatus,
            Parent = s.ParentName,
            ParentId = s.ParentId,
            Customer = s.CustomerName,
            CustomerId = s.CustomerId,
            ServiceNo = s.ServiceLog?.ServiceNo,
            ServiceDate = s.ServiceLog?.Date,
            Status = ReportStatuses.FromSeverity(severity),
            Issues = issues,
            NoteItems = notes,
            Recommendations = infos.Select(i => new LocalizedText(i.Recommendation)).ToList()
        };
    }

    private static string Fmt(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
