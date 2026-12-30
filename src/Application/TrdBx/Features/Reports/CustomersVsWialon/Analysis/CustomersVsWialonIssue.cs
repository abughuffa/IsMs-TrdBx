using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis;

public enum CustomersVsWialonIssue
{
    NotOnWialon,
    NotLocal,
    LocalUnavailable,
    UserName,
    OwnerAccount,
    AccountName,
    GroupMissing,
    GroupAccount,
    GroupName,
    WialonIdLink
}

/// <summary>
/// Catalogue of the Customers vs Wialon checks. The workbook counts rows by searching for the code in the issue
/// list, so no code may contain another one.
/// </summary>
public static class CustomersVsWialonIssues
{
    public static IReadOnlyList<ReportIssueInfo<CustomersVsWialonIssue>> All { get; } =
    [
        new(CustomersVsWialonIssue.NotOnWialon, "NOT-ON-WIALON", IssueSeverity.Fix,
            "Available customer has no user on Wialon (by its Wialon user id or its user name)",
            "Clear the stored Wialon ids if there are any, then sync the customer to Wialon from the Customers page; or make it unavailable."),
        new(CustomersVsWialonIssue.NotLocal, "NOT-LOCAL", IssueSeverity.Review,
            "Wialon user with no local customer",
            "Add the customer locally, or remove the user from Wialon if it is not a staff user."),
        new(CustomersVsWialonIssue.LocalUnavailable, "LOCAL-UNAVAILABLE", IssueSeverity.Review,
            "Customer is not available locally but still has a user on Wialon",
            "Disable or remove the user on Wialon, or make the customer available."),
        new(CustomersVsWialonIssue.UserName, "USER-NAME", IssueSeverity.Review,
            "Wialon user name differs from the local user name",
            "Correct the user name on Wialon, or update it from Wialon."),
        new(CustomersVsWialonIssue.OwnerAccount, "OWNER-ACCOUNT", IssueSeverity.Fix,
            "Wialon user has no account, or is not in its parent customer's account",
            "Move the user to the parent customer's account."),
        new(CustomersVsWialonIssue.AccountName, "ACCOUNT-NAME", IssueSeverity.Review,
            "Wialon account name differs from the parent customer's local account name",
            "Correct the account name on Wialon or locally."),
        new(CustomersVsWialonIssue.GroupMissing, "NO-GROUP", IssueSeverity.Fix,
            "Child customer or Advanced parent has no unit group on Wialon",
            "Create the unit group on Wialon, then update the customer from Wialon."),
        new(CustomersVsWialonIssue.GroupAccount, "GROUP-ACCOUNT", IssueSeverity.Fix,
            "Unit group is not in the parent customer's Wialon account",
            "Move the unit group to the parent customer's account."),
        new(CustomersVsWialonIssue.GroupName, "GROUP-NAME", IssueSeverity.Review,
            "Unit group is not named after the customer (account + Gr for a parent, user name + Gr for a child)",
            "Correct the unit group name on Wialon."),
        new(CustomersVsWialonIssue.WialonIdLink, "WIALON-ID", IssueSeverity.Review,
            "User or unit group matched by name; the Wialon id stored locally is empty or different",
            "Update the customer from Wialon to store the ids."),
    ];

    private static readonly Dictionary<CustomersVsWialonIssue, ReportIssueInfo<CustomersVsWialonIssue>> ByIssue =
        All.ToDictionary(i => i.Issue);

    public static ReportIssueInfo<CustomersVsWialonIssue> Get(CustomersVsWialonIssue issue) => ByIssue[issue];
}
