using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;

/// <summary>The local side of a comparison row: the customer and what Wialon should show for it.</summary>
public sealed class LocalCustomerSide
{
    /// <summary>Added to the account or user name to name a unit group (WialonCustomerProvisioner).</summary>
    private const string GroupSuffix = "Gr";

    public required int CustomerId { get; init; }
    public required string Name { get; init; }
    /// <summary>The parent customer, or the customer itself when it has no parent.</summary>
    public required int ParentId { get; init; }
    public required string ParentName { get; init; }
    public required string UserName { get; init; }
    public required string Account { get; init; }
    public required BillingPlan BillingPlan { get; init; }
    public required bool IsAvailable { get; init; }
    /// <summary>The Wialon user id stored on the customer.</summary>
    public long? WUserId { get; init; }
    /// <summary>The Wialon unit group id stored on the customer.</summary>
    public long? WUnitGroupId { get; init; }

    public bool IsParent => ParentId == CustomerId;

    /// <summary>A child customer and an Advanced parent have a unit group; a Basic parent has none.</summary>
    public bool NeedsGroup => !IsParent || BillingPlan == BillingPlan.Advanced;

    /// <summary>The name the Wialon sync gives the unit group: account + "Gr" for a parent, user name + "Gr" for a child.</summary>
    public string? ExpectedGroupName
    {
        get
        {
            var name = (IsParent ? Account : UserName).Trim();
            return NeedsGroup && name.Length > 0 ? name + GroupSuffix : null;
        }
    }

    /// <summary>
    /// True for the expected name and for the older convention, which drops the "Co" or "Ac" ending first:
    /// the group of "AramexCo" is "AramexCoGr" or "AramexGr".
    /// </summary>
    public bool IsGroupName(string? groupName)
    {
        if (ExpectedGroupName is not { } expected || groupName is null) return false;
        var name = expected[..^GroupSuffix.Length];
        var isLongName = name.EndsWith("Co", StringComparison.OrdinalIgnoreCase) || name.EndsWith("Ac", StringComparison.OrdinalIgnoreCase);
        var actual = groupName.Trim();
        return actual.Equals(expected, StringComparison.OrdinalIgnoreCase)
            || isLongName && name.Length > 2 && actual.Equals(name[..^2] + GroupSuffix, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>The Wialon side of a comparison row: a user, with its account and the customer's unit group.</summary>
public sealed class WialonCustomerSide
{
    public required WialonItemInfo User { get; init; }
    /// <summary>Name of the account the user belongs to; null when the token's user cannot see the account.</summary>
    public string? AccountName { get; init; }
    public WialonItemInfo? Group { get; init; }
}

/// <summary>How an item on Wialon was found.</summary>
public enum CustomerMatch
{
    /// <summary>Found by the Wialon id stored on the customer.</summary>
    WialonId,
    /// <summary>Found by name, because the stored id was empty or not found.</summary>
    Name,
    /// <summary>Not found, or only on Wialon.</summary>
    None
}

/// <summary>One customer to compare: a local customer, a Wialon user, or both.</summary>
public sealed class CustomersVsWialonSource
{
    public LocalCustomerSide? Local { get; init; }
    public WialonCustomerSide? Wialon { get; init; }
    public CustomerMatch UserMatch { get; init; }
    public CustomerMatch GroupMatch { get; init; }
    /// <summary>Account of the parent customer's Wialon user, which a child's user must belong to. Null when unknown.</summary>
    public long? ExpectedAccountId { get; init; }
    /// <summary>For a Wialon-only user: the parent customer whose account the user belongs to, if any.</summary>
    public (int Id, string Name)? WialonOnlyParent { get; init; }
}
