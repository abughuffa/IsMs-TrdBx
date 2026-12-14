namespace CleanArchitecture.Blazor.Domain;

/// <summary>
/// General properties of a Wialon item (user, resource, unit group...) found by name.
/// Read with data flags 1 (base) + 4 (billing).
/// </summary>
public class WialonItemInfo
{
    /// <summary>Item id ("id")</summary>
    public long Id { get; set; }

    /// <summary>Item name ("nm")</summary>
    public string? Name { get; set; }

    /// <summary>Id of the user who created the item ("crt")</summary>
    public long CreatorId { get; set; }

    /// <summary>Id of the account the item belongs to ("bact")</summary>
    public long AccountId { get; set; }
}
