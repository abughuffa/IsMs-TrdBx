using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;

public enum UnitsVsWialonIssue
{
    NotOnWialon,
    NotLocal,
    WialonInactive,
    LocalInactive,
    SerialNumber,
    Name,
    Phone,
    OwnerAccount,
    OwnerGroup,
    WialonIdLink
}

/// <summary>Catalogue of the Units vs Wialon checks.</summary>
public static class UnitsVsWialonIssues
{
    public static IReadOnlyList<ReportIssueInfo<UnitsVsWialonIssue>> All { get; } =
    [
        new(UnitsVsWialonIssue.NotOnWialon, "NOT-ON-WIALON", IssueSeverity.Fix,
            "Active local unit not found on Wialon (by its Wialon id or its serial number)",
            "Create or sync the unit on Wialon."),
        new(UnitsVsWialonIssue.NotLocal, "NOT-LOCAL", IssueSeverity.Review,
            "Wialon unit with no local tracking unit",
            "Add the unit locally, or remove it from Wialon."),
        new(UnitsVsWialonIssue.WialonInactive, "WIALON-INACTIVE", IssueSeverity.Fix,
            "Active local unit is deactivated on Wialon",
            "Activate the unit on Wialon, or correct the local status."),
        new(UnitsVsWialonIssue.LocalInactive, "LOCAL-INACTIVE", IssueSeverity.Review,
            "Unit is not active locally but active on Wialon",
            "Deactivate the unit on Wialon, or correct the local status."),
        new(UnitsVsWialonIssue.SerialNumber, "SNO", IssueSeverity.Fix,
            "Wialon unique id differs from the local serial number",
            "Correct the unique id on Wialon or the serial number locally."),
        new(UnitsVsWialonIssue.Name, "NAME", IssueSeverity.Review,
            "Wialon unit name differs from the local unit name",
            "Sync the unit name."),
        new(UnitsVsWialonIssue.Phone, "PHONE", IssueSeverity.Fix,
            "Wialon phone is not +218 followed by the local SIM card number",
            "Set the Wialon phone to +218 and the 9-digit SIM card number."),
        new(UnitsVsWialonIssue.OwnerAccount, "OWNER-ACCOUNT", IssueSeverity.Fix,
            "Unit is billed to another Wialon account than its parent customer's",
            "Move the unit to the parent customer's account."),
        new(UnitsVsWialonIssue.OwnerGroup, "OWNER-GROUP", IssueSeverity.Fix,
            "Unit is missing from its customer's unit groups, or is in another child customer's group",
            "Correct the unit's group membership."),
        new(UnitsVsWialonIssue.WialonIdLink, "WIALON-ID", IssueSeverity.Review,
            "Matched by serial number; the Wialon id stored locally is empty or different",
            "Store the Wialon unit id on the tracking unit."),
    ];

    private static readonly Dictionary<UnitsVsWialonIssue, ReportIssueInfo<UnitsVsWialonIssue>> ByIssue =
        All.ToDictionary(i => i.Issue);

    public static ReportIssueInfo<UnitsVsWialonIssue> Get(UnitsVsWialonIssue issue) => ByIssue[issue];
}
