using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis;

/// <summary>Compares one local customer with its Wialon user. Pure logic: no database or Wialon access.</summary>
public static class CustomersVsWialonAnalyzer
{
    public static CustomersVsWialonRowDto Analyze(CustomersVsWialonSource s)
    {
        var issues = new List<CustomersVsWialonIssue>();
        var notes = new List<LocalizedText>();
        var local = s.Local;
        var wialon = s.Wialon;

        if (local is not null && wialon is null)
        {
            issues.Add(CustomersVsWialonIssue.NotOnWialon);
            notes.Add(local.WUserId is long id
                ? new LocalizedText("Wialon user id {0} stored locally was not found, nor user name '{1}'.", id, local.UserName)
                : new LocalizedText("No Wialon user id stored locally and user name '{0}' not found.", local.UserName));
        }
        else if (local is null && wialon is not null)
        {
            issues.Add(CustomersVsWialonIssue.NotLocal);
            notes.Add(new LocalizedText("Wialon user {0} '{1}' (account '{2}') has no local customer.", wialon.User.Id, wialon.User.Name, wialon.AccountName));
        }
        else if (local is { IsAvailable: false } && wialon is not null)
        {
            // How the user is set up no longer matters, only that it still exists.
            issues.Add(CustomersVsWialonIssue.LocalUnavailable);
            notes.Add(new LocalizedText("Not available locally, but user {0} '{1}' exists on Wialon.", wialon.User.Id, wialon.User.Name));
        }
        else if (local is not null && wialon is not null)
        {
            Compare(local, wialon, s, issues, notes);
        }

        var infos = issues.Select(CustomersVsWialonIssues.Get).ToList();
        var severity = infos.Count == 0 ? IssueSeverity.Note : infos.Max(i => i.Severity);

        return new CustomersVsWialonRowDto
        {
            Parent = local?.ParentName ?? s.WialonOnlyParent?.Name ?? "(unknown account)",
            ParentId = local?.ParentId ?? s.WialonOnlyParent?.Id ?? 0,
            CustomerId = local?.CustomerId,
            Customer = local?.Name,
            BillingPlan = local?.BillingPlan,
            IsAvailable = local?.IsAvailable,
            LocalUserName = local?.UserName,
            LocalAccount = local?.Account,
            ExpectedGroupName = local?.ExpectedGroupName,
            LocalUserId = local?.WUserId,
            LocalGroupId = local?.WUnitGroupId,
            ExpectedAccountId = s.ExpectedAccountId,
            WialonUserId = wialon?.User.Id,
            WialonUserName = wialon?.User.Name,
            WialonAccountId = wialon?.User.AccountId,
            WialonAccount = wialon?.AccountName,
            WialonGroupId = wialon?.Group?.Id,
            WialonGroupName = wialon?.Group?.Name,
            UserMatch = s.UserMatch,
            GroupMatch = s.GroupMatch,
            Status = ReportStatuses.FromSeverity(severity),
            Issues = issues,
            NoteItems = notes,
            Recommendations = infos.Select(i => i.Recommendation).Distinct().Select(r => new LocalizedText(r)).ToList()
        };
    }

    private static void Compare(LocalCustomerSide local, WialonCustomerSide wialon, CustomersVsWialonSource s,
        List<CustomersVsWialonIssue> issues, List<LocalizedText> notes)
    {
        // User name
        if (!SameName(local.UserName, wialon.User.Name))
        {
            issues.Add(CustomersVsWialonIssue.UserName);
            notes.Add(new LocalizedText("User name on Wialon '{0}', locally '{1}'.", wialon.User.Name, local.UserName));
        }

        // Account: a parent's user has the customer's account, a child's user is in its parent's account
        if (wialon.User.AccountId <= 0)
        {
            issues.Add(CustomersVsWialonIssue.OwnerAccount);
            notes.Add(new LocalizedText("The Wialon user of {0} ({1}) has no account.", local.Name, wialon.User.Id));
        }
        else if (s.ExpectedAccountId is not long expectedAccount)
        {
            issues.Add(CustomersVsWialonIssue.OwnerAccount);
            notes.Add(new LocalizedText("{0} has no Wialon user, so its account is unknown.", local.ParentName));
        }
        else if (wialon.User.AccountId != expectedAccount)
        {
            issues.Add(CustomersVsWialonIssue.OwnerAccount);
            notes.Add(new LocalizedText("User is in account {0}; {1}'s account is {2}.", wialon.User.AccountId, local.ParentName, expectedAccount));
        }
        else if (local.IsParent && wialon.AccountName is not null && !SameName(local.Account, wialon.AccountName))
        {
            // Checked on the parent only: its children share the account.
            issues.Add(CustomersVsWialonIssue.AccountName);
            notes.Add(new LocalizedText("Account on Wialon '{0}', locally '{1}'.", wialon.AccountName, local.Account));
        }

        // Unit group
        if (local.NeedsGroup)
        {
            if (wialon.Group is not { } group)
            {
                issues.Add(CustomersVsWialonIssue.GroupMissing);
                notes.Add(local.WUnitGroupId is long stored
                    ? new LocalizedText("Unit group id {0} stored locally was not found, nor group '{1}'.", stored, local.ExpectedGroupName)
                    : new LocalizedText("No unit group id stored locally and group '{0}' not found.", local.ExpectedGroupName));
            }
            else
            {
                if (s.ExpectedAccountId is long account && group.AccountId != account)
                {
                    issues.Add(CustomersVsWialonIssue.GroupAccount);
                    notes.Add(new LocalizedText("Unit group is in account {0}; {1}'s account is {2}.", group.AccountId, local.ParentName, account));
                }
                if (!local.IsGroupName(group.Name))
                {
                    issues.Add(CustomersVsWialonIssue.GroupName);
                    notes.Add(new LocalizedText("Unit group on Wialon '{0}', expected '{1}'.", group.Name, local.ExpectedGroupName));
                }
            }
        }

        // Stored Wialon ids
        if (s.UserMatch == CustomerMatch.Name || s.GroupMatch == CustomerMatch.Name)
        {
            issues.Add(CustomersVsWialonIssue.WialonIdLink);
            if (s.UserMatch == CustomerMatch.Name)
                notes.Add(local.WUserId is long storedUser
                    ? new LocalizedText("Stored Wialon user id {0} not found; found as user {1} by name.", storedUser, wialon.User.Id)
                    : new LocalizedText("No Wialon user id stored; found as user {0} by name.", wialon.User.Id));
            if (s.GroupMatch == CustomerMatch.Name)
                notes.Add(local.WUnitGroupId is long storedGroup
                    ? new LocalizedText("Stored unit group id {0} not found; found as group {1} by name.", storedGroup, wialon.Group?.Id)
                    : new LocalizedText("No unit group id stored; found as group {0} by name.", wialon.Group?.Id));
        }
    }

    /// <summary>Compared as the Wialon sync finds items: outer spaces and letter case do not matter.</summary>
    public static bool SameName(string? a, string? b) =>
        string.Equals(a?.Trim() ?? string.Empty, b?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
}
