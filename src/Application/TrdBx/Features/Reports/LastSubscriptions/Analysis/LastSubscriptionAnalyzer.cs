using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.Analysis;

/// <summary>
/// Runs the Last Subscriptions checks on one unit. Pure logic: no database access, so every rule can be unit-tested.
/// </summary>
public static class LastSubscriptionAnalyzer
{
    public static LastSubscriptionRowDto Analyze(LastSubscriptionSource s, DateOnly today, ReportPeriod period)
    {
        var issues = new List<LastSubscriptionIssue>();
        var notes = new List<LocalizedText>();
        var periodEnd = ReportPeriods.EndOf(period, today);

        // Expired
        if (s.SeDate < today)
        {
            issues.Add(LastSubscriptionIssue.Expired);
            notes.Add(new LocalizedText("Expired on {0} ({1} days ago).", Fmt(s.SeDate), Days(s.SeDate, today)));
        }

        // Overlap and same-day start. Gaps are not reported: units can stay inactive for a while and be activated later.
        var previousEnd = s.OtherSubscriptions
            .Where(o => o.SsDate <= s.SsDate)
            .Select(o => (DateOnly?)o.SeDate)
            .DefaultIfEmpty(null)
            .Max();
        var overlapDays = s.OtherSubscriptions
            .Where(o => o.SsDate < s.SeDate && s.SsDate < o.SeDate)
            .Select(o => Days(Max(o.SsDate, s.SsDate), Min(o.SeDate, s.SeDate)))
            .DefaultIfEmpty(0)
            .Max();
        if (overlapDays > 0)
        {
            issues.Add(LastSubscriptionIssue.Overlap);
            notes.Add(previousEnd is { } pe && pe > s.SsDate
                ? new LocalizedText("Overlaps another subscription by {0} days (previous ends {1}).", overlapDays, Fmt(pe))
                : new LocalizedText("Overlaps another subscription by {0} days.", overlapDays));
        }
        else if (previousEnd == s.SsDate)
        {
            issues.Add(LastSubscriptionIssue.SameDay);
        }

        // Description dates
        var (descStart, descEnd) = DescriptionDates.Parse(s.SubscriptionDescription);
        var wrong = new List<LocalizedText>();
        if (descStart is { } ds && ds != s.SsDate) wrong.Add(new LocalizedText("start {0} vs SsDate {1}", Fmt(ds), Fmt(s.SsDate)));
        if (descEnd is { } de && de != s.SeDate) wrong.Add(new LocalizedText("end {0} vs SeDate {1}", Fmt(de), Fmt(s.SeDate)));
        if (wrong.Count > 0)
        {
            issues.Add(LastSubscriptionIssue.DescriptionDate);
            notes.Add(wrong.Count == 1
                ? new LocalizedText("Description {0}.", wrong[0])
                : new LocalizedText("Description {0}, {1}.", wrong[0], wrong[1]));
        }

        // Service log under a customer of another group. Another child of the same group is not reported:
        // service logs are created under the current customer, and the unit may later move within the group.
        if (s.ServiceLogParentId != s.ParentId)
        {
            issues.Add(LastSubscriptionIssue.CustomerOtherGroup);
            notes.Add(new LocalizedText("Service log under customer {0}, unit under {1}.", s.ServiceLogCustomerId, s.CustomerId));
        }

        // Not checked, because some service logs are created without a subscription: whether the subscription's
        // service log has the data-upload task, and whether later service logs of the unit have a subscription.

        // Billing
        if (s.DailyFees > 0 && !s.IsBilled && !s.Invoiced)
        {
            issues.Add(LastSubscriptionIssue.NotBilled);
            notes.Add(new LocalizedText("{0}/day, not billed.", s.DailyFees.ToString("0.000", CultureInfo.InvariantCulture)));
        }

        if (s.SubscriptionsOnServiceLog > 1)
            notes.Add(new LocalizedText("Service log {0} carries {1} subscriptions.", s.ServiceNo, s.SubscriptionsOnServiceLog));

        if (!s.CustomerIsAvailable)
        {
            issues.Add(LastSubscriptionIssue.CustomerUnavailable);
            notes.Add(new LocalizedText("Customer not available."));
        }
        if (string.IsNullOrWhiteSpace(s.UnitName))
            issues.Add(LastSubscriptionIssue.NoUnitName);

        // State, status, recommendation
        var phrase = new LocalizedText(ReportPeriods.Phrase(period));
        var (state, stateText) = s.SeDate < today ? (SubState.Expired, new LocalizedText("Expired"))
            : s.SeDate <= periodEnd ? (SubState.Due, new LocalizedText("Due {0}", phrase))
            : (SubState.ActiveBeyond, new LocalizedText("Active beyond {0}", phrase));

        var infos = issues.Select(LastSubscriptionIssues.Get).ToList();
        var severity = infos.Count == 0 ? IssueSeverity.Note : infos.Max(i => i.Severity);
        var recommendations = infos.Where(i => i.Severity > IssueSeverity.Note).Select(i => new LocalizedText(i.Recommendation)).ToList();
        if (state == SubState.Due) recommendations.Add(new LocalizedText("Renew from {0}.", Fmt(s.SeDate.AddDays(1))));
        else if (state == SubState.ActiveBeyond) recommendations.Add(new LocalizedText("Next renewal due {0}.", Fmt(s.SeDate)));

        if (notes.Count == 0 && s.DailyFees == 0 && s.IsBilled)
            notes.Add(new LocalizedText("Data upload with zero fees; nothing to invoice for this period."));

        return new LastSubscriptionRowDto
        {
            Parent = s.ParentName,
            ParentId = s.ParentId,
            Child = s.CustomerName,
            ChildId = s.CustomerId,
            UnitId = s.UnitId,
            SNo = s.SNo,
            UnitName = s.UnitName?.Trim() ?? string.Empty,
            UnitStatus = s.UnitStatus,
            ServiceLogId = s.ServiceLogId,
            ServiceLogDescription = s.ServiceLogDescription,
            ServiceNo = s.ServiceNo,
            ServiceTask = s.ServiceTask,
            IsBilled = s.IsBilled,
            SubscriptionId = s.SubscriptionId,
            SubscriptionDescription = s.SubscriptionDescription,
            SsDate = s.SsDate,
            SeDate = s.SeDate,
            DailyFees = s.DailyFees,
            Invoiced = s.Invoiced,
            SubState = state,
            SubStateLabel = stateText,
            CanRenew = s.SeDate < BillingCalendar.LastDayOfYear(today),
            CanRenewAnnually = BillingCalendar.AnnualRenewalApplies(s.SeDate, today),
            Status = ReportStatuses.FromSeverity(severity),
            Issues = issues,
            NoteItems = notes,
            Recommendations = recommendations
        };
    }

    private static int Days(DateOnly from, DateOnly to) => to.DayNumber - from.DayNumber;
    private static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    private static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
    private static string Fmt(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
