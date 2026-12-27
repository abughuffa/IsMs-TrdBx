using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.Analysis;

/// <summary>Runs the SIM Cards Expiry checks on one installed unit, as of today. Pure logic: no database access.</summary>
public static class SimCardExpiryAnalyzer
{
    public const int ExpiringWithinDays = 30;

    public static SimCardExpiryRowDto Analyze(SimCardExpirySource s, DateOnly today)
    {
        var issues = new List<SimCardExpiryIssue>();
        var notes = new List<LocalizedText>();
        int? daysLeft = s.ExDate is { } ex ? ex.DayNumber - today.DayNumber : null;

        SimExpiryState state;
        if (s.SimCardId is null)
        {
            state = SimExpiryState.NoSimCard;
            issues.Add(SimCardExpiryIssue.NoSimCard);
        }
        else if (daysLeft is not int days)
        {
            state = SimExpiryState.NoExpiryDate;
            issues.Add(SimCardExpiryIssue.NoExpiryDate);
        }
        else if (days < 0)
        {
            state = SimExpiryState.Expired;
            issues.Add(SimCardExpiryIssue.Expired);
            notes.Add(new LocalizedText("Expired on {0} ({1} days ago).", Fmt(s.ExDate!.Value), -days));
        }
        else if (days <= ExpiringWithinDays)
        {
            state = SimExpiryState.ExpiringSoon;
            issues.Add(SimCardExpiryIssue.ExpiringSoon);
            notes.Add(days == 0 ? new LocalizedText("Expires today.") : new LocalizedText("Expires on {0} (in {1} days).", Fmt(s.ExDate!.Value), days));
        }
        else
        {
            state = SimExpiryState.Valid;
        }

        if (s.SimCardId is not null && !s.IsOwned)
        {
            issues.Add(SimCardExpiryIssue.NotOwned);
            notes.Add(new LocalizedText("Not owned by the company; cannot be recharged here."));
        }

        var infos = issues.Select(SimCardExpiryIssues.Get).ToList();
        var severity = infos.Count == 0 ? IssueSeverity.Note : infos.Max(i => i.Severity);
        // A SIM card the company does not own cannot be recharged, so "Recharge" would be wrong advice.
        var recommendations = infos
            .Where(i => i.Severity > IssueSeverity.Note || i.Issue == SimCardExpiryIssue.NotOwned)
            .Where(i => s.IsOwned || i.Issue != SimCardExpiryIssue.Expired)
            .Select(i => new LocalizedText(i.Recommendation))
            .ToList();

        return new SimCardExpiryRowDto
        {
            Parent = s.ParentName,
            ParentId = s.ParentId,
            Customer = s.CustomerName,
            CustomerId = s.CustomerId,
            UnitId = s.UnitId,
            SNo = s.SNo,
            UnitName = s.UnitName?.Trim() ?? string.Empty,
            UnitStatus = s.UnitStatus,
            SimCardId = s.SimCardId,
            SimCardNo = s.SimCardNo,
            ExDate = s.ExDate,
            IsOwned = s.IsOwned,
            DaysLeft = daysLeft,
            State = state,
            Status = ReportStatuses.FromSeverity(severity),
            Issues = issues,
            NoteItems = notes,
            Recommendations = recommendations
        };
    }

    private static string Fmt(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
