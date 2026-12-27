using System.Text.RegularExpressions;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;

/// <summary>Compares one local unit with its Wialon unit. Pure logic: no database or Wialon access.</summary>
public static partial class UnitsVsWialonAnalyzer
{
    public static UnitsVsWialonRowDto Analyze(UnitsVsWialonSource s)
    {
        var issues = new List<UnitsVsWialonIssue>();
        var notes = new List<LocalizedText>();
        var local = s.Local;
        var wialon = s.Wialon;

        if (local is not null && wialon is null)
        {
            issues.Add(UnitsVsWialonIssue.NotOnWialon);
            notes.Add(local.WUnitId is long id
                ? new LocalizedText("Wialon id {0} stored locally was not found, nor serial {1}.", id, local.SNo)
                : new LocalizedText("No Wialon id stored locally and serial {0} not found.", local.SNo));
        }
        else if (local is null && wialon is not null)
        {
            issues.Add(UnitsVsWialonIssue.NotLocal);
            notes.Add(wialon.IsActive
                ? new LocalizedText("Wialon unit {0} '{1}' (unique id {2}) has no local tracking unit; active on Wialon.", wialon.Id, wialon.Name, wialon.UniqueId)
                : new LocalizedText("Wialon unit {0} '{1}' (unique id {2}) has no local tracking unit; inactive on Wialon.", wialon.Id, wialon.Name, wialon.UniqueId));
        }
        else if (local is not null && wialon is not null)
        {
            Compare(local, wialon, s.Match, issues, notes);
        }

        var infos = issues.Select(UnitsVsWialonIssues.Get).ToList();
        var severity = infos.Count == 0 ? IssueSeverity.Note : infos.Max(i => i.Severity);

        return new UnitsVsWialonRowDto
        {
            Parent = local?.ParentName ?? s.WialonOnlyParent?.Name ?? "(unknown account)",
            ParentId = local?.ParentId ?? s.WialonOnlyParent?.Id ?? 0,
            Customer = local?.CustomerName,
            UnitId = local?.UnitId,
            SNo = local?.SNo,
            LocalName = local?.UnitName?.Trim(),
            ExpectedName = local?.ExpectedName,
            UnitStatus = local?.Status,
            LocalPhone = local?.SimCardNo,
            LocalWialonId = local?.WUnitId,
            WialonId = wialon?.Id,
            WialonUniqueId = wialon?.UniqueId,
            WialonName = wialon?.Name,
            WialonPhone = wialon?.Phone,
            WialonActive = wialon?.IsActive,
            WialonAccountId = wialon?.AccountId,
            ExpectedAccountId = local?.ExpectedAccountId,
            Match = s.Match,
            Status = ReportStatuses.FromSeverity(severity),
            Issues = issues,
            NoteItems = notes,
            Recommendations = infos.Select(i => i.Recommendation).Distinct().Select(r => new LocalizedText(r)).ToList()
        };
    }

    private static void Compare(LocalUnitSide local, WialonUnitSide wialon, UnitMatch match,
        List<UnitsVsWialonIssue> issues, List<LocalizedText> notes)
    {
        // Active state
        if (local.IsActive && !wialon.IsActive)
        {
            issues.Add(UnitsVsWialonIssue.WialonInactive);
            notes.Add(new LocalizedText("Deactivated on Wialon."));
        }
        else if (!local.IsActive && wialon.IsActive)
        {
            issues.Add(UnitsVsWialonIssue.LocalInactive);
            notes.Add(new LocalizedText("Local status {0}, active on Wialon.", new LocalizedText(local.Status.GetDisplayName())));
        }

        // Serial number
        if (!string.Equals(local.SNo.Trim(), wialon.UniqueId?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(UnitsVsWialonIssue.SerialNumber);
            notes.Add(new LocalizedText("Unique id on Wialon '{0}', serial locally '{1}'.", wialon.UniqueId, local.SNo));
        }

        // Stored Wialon id
        if (match == UnitMatch.SerialNumber)
        {
            issues.Add(UnitsVsWialonIssue.WialonIdLink);
            notes.Add(local.WUnitId is long stored
                ? new LocalizedText("Stored Wialon id {0} not found; found as unit {1} by serial.", stored, wialon.Id)
                : new LocalizedText("No Wialon id stored; found as unit {0} by serial.", wialon.Id));
        }

        // Name
        if (local.ExpectedName is { } expectedName && NormalizeName(expectedName) != NormalizeName(wialon.Name))
        {
            issues.Add(UnitsVsWialonIssue.Name);
            notes.Add(new LocalizedText("Name on Wialon '{0}', locally '{1}'.", wialon.Name, expectedName));
        }

        // Phone: "+218" + the 9-digit local SIM number
        var expectedPhone = WialonPhone.Expected(local.SimCardNo);
        var wialonPhone = WialonPhone.Normalize(wialon.Phone);
        if (expectedPhone != wialonPhone)
        {
            issues.Add(UnitsVsWialonIssue.Phone);
            notes.Add((expectedPhone, wialonPhone) switch
            {
                (null, _) => new LocalizedText("Phone on Wialon {0}, but no SIM card locally.", wialonPhone),
                (_, null) => new LocalizedText("No phone on Wialon; expected {0}.", expectedPhone),
                _ when !wialonPhone.StartsWith(WialonPhone.CountryPrefix, StringComparison.Ordinal) =>
                    new LocalizedText("Phone on Wialon {0} does not start with {1}; expected {2}.", wialonPhone, WialonPhone.CountryPrefix, expectedPhone),
                _ => new LocalizedText("Phone on Wialon {0}, expected {1}.", wialonPhone, expectedPhone)
            });
        }

        // Owner: billing account
        if (local.ExpectedAccountId is not long expectedAccount)
        {
            issues.Add(UnitsVsWialonIssue.OwnerAccount);
            notes.Add(local.RootWUserId is null
                ? new LocalizedText("{0} has no Wialon user, so its account is unknown.", local.ParentName)
                : new LocalizedText("The Wialon user of {0} ({1}) has no account.", local.ParentName, local.RootWUserId));
        }
        else if (wialon.AccountId != expectedAccount)
        {
            issues.Add(UnitsVsWialonIssue.OwnerAccount);
            notes.Add(new LocalizedText("Billed to account {0}; {1}'s account is {2}.", wialon.AccountId, local.ParentName, expectedAccount));
        }

        // Owner: unit groups
        var missing = local.WantedGroups.Where(g => !wialon.GroupIds.Contains(g.Id)).ToList();
        var extra = local.ForbiddenGroups.Where(g => wialon.GroupIds.Contains(g.Id)).ToList();
        if (missing.Count > 0 || extra.Count > 0)
        {
            issues.Add(UnitsVsWialonIssue.OwnerGroup);
            if (missing.Count > 0) notes.Add(new LocalizedText("Not in the group of {0}.", string.Join(", ", missing.Select(g => g.CustomerName))));
            if (extra.Count > 0) notes.Add(new LocalizedText("In the group of {0}.", string.Join(", ", extra.Select(g => g.CustomerName))));
        }
    }

    /// <summary>Trims and collapses whitespace, so spacing alone is not a mismatch.</summary>
    public static string NormalizeName(string? name) => Spaces().Replace(name?.Trim() ?? string.Empty, " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
