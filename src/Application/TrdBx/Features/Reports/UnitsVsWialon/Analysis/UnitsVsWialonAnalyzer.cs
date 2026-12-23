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
        var notes = new List<string>();
        var local = s.Local;
        var wialon = s.Wialon;

        if (local is not null && wialon is null)
        {
            issues.Add(UnitsVsWialonIssue.NotOnWialon);
            notes.Add(local.WUnitId is long id
                ? $"Wialon id {id} stored locally was not found, nor serial {local.SNo}."
                : $"No Wialon id stored locally and serial {local.SNo} not found.");
        }
        else if (local is null && wialon is not null)
        {
            issues.Add(UnitsVsWialonIssue.NotLocal);
            notes.Add($"Wialon unit {wialon.Id} '{wialon.Name}' (unique id {wialon.UniqueId}) has no local tracking unit" +
                      (wialon.IsActive ? "; active on Wialon." : "; inactive on Wialon."));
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
            Notes = string.Join(" ", notes),
            Recommendation = string.Join(" ", infos.Select(i => i.Recommendation).Distinct())
        };
    }

    private static void Compare(LocalUnitSide local, WialonUnitSide wialon, UnitMatch match,
        List<UnitsVsWialonIssue> issues, List<string> notes)
    {
        // Active state
        if (local.IsActive && !wialon.IsActive)
        {
            issues.Add(UnitsVsWialonIssue.WialonInactive);
            notes.Add("Deactivated on Wialon.");
        }
        else if (!local.IsActive && wialon.IsActive)
        {
            issues.Add(UnitsVsWialonIssue.LocalInactive);
            notes.Add($"Local status {local.Status.GetDisplayName()}, active on Wialon.");
        }

        // Serial number
        if (!string.Equals(local.SNo.Trim(), wialon.UniqueId?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(UnitsVsWialonIssue.SerialNumber);
            notes.Add($"Unique id on Wialon '{wialon.UniqueId}', serial locally '{local.SNo}'.");
        }

        // Stored Wialon id
        if (match == UnitMatch.SerialNumber)
        {
            issues.Add(UnitsVsWialonIssue.WialonIdLink);
            notes.Add(local.WUnitId is long stored
                ? $"Stored Wialon id {stored} not found; found as unit {wialon.Id} by serial."
                : $"No Wialon id stored; found as unit {wialon.Id} by serial.");
        }

        // Name
        if (local.ExpectedName is { } expectedName && NormalizeName(expectedName) != NormalizeName(wialon.Name))
        {
            issues.Add(UnitsVsWialonIssue.Name);
            notes.Add($"Name on Wialon '{wialon.Name}', locally '{expectedName}'.");
        }

        // Phone: "+218" + the 9-digit local SIM number
        var expectedPhone = WialonPhone.Expected(local.SimCardNo);
        var wialonPhone = WialonPhone.Normalize(wialon.Phone);
        if (expectedPhone != wialonPhone)
        {
            issues.Add(UnitsVsWialonIssue.Phone);
            notes.Add((expectedPhone, wialonPhone) switch
            {
                (null, _) => $"Phone on Wialon {wialonPhone}, but no SIM card locally.",
                (_, null) => $"No phone on Wialon; expected {expectedPhone}.",
                _ when !wialonPhone.StartsWith(WialonPhone.CountryPrefix, StringComparison.Ordinal) =>
                    $"Phone on Wialon {wialonPhone} does not start with {WialonPhone.CountryPrefix}; expected {expectedPhone}.",
                _ => $"Phone on Wialon {wialonPhone}, expected {expectedPhone}."
            });
        }

        // Owner: billing account
        if (local.ExpectedAccountId is not long expectedAccount)
        {
            issues.Add(UnitsVsWialonIssue.OwnerAccount);
            notes.Add(local.RootWUserId is null
                ? $"{local.ParentName} has no Wialon user, so its account is unknown."
                : $"The Wialon user of {local.ParentName} ({local.RootWUserId}) has no account.");
        }
        else if (wialon.AccountId != expectedAccount)
        {
            issues.Add(UnitsVsWialonIssue.OwnerAccount);
            notes.Add($"Billed to account {wialon.AccountId}; {local.ParentName}'s account is {expectedAccount}.");
        }

        // Owner: unit groups
        var missing = local.WantedGroups.Where(g => !wialon.GroupIds.Contains(g.Id)).ToList();
        var extra = local.ForbiddenGroups.Where(g => wialon.GroupIds.Contains(g.Id)).ToList();
        if (missing.Count > 0 || extra.Count > 0)
        {
            issues.Add(UnitsVsWialonIssue.OwnerGroup);
            if (missing.Count > 0) notes.Add($"Not in the group of {string.Join(", ", missing.Select(g => g.CustomerName))}.");
            if (extra.Count > 0) notes.Add($"In the group of {string.Join(", ", extra.Select(g => g.CustomerName))}.");
        }
    }

    /// <summary>Trims and collapses whitespace, so spacing alone is not a mismatch.</summary>
    public static string NormalizeName(string? name) => Spaces().Replace(name?.Trim() ?? string.Empty, " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
