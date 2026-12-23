using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;

/// <summary>A Wialon unit group, named after the customer it belongs to.</summary>
public sealed record WialonGroupRef(long Id, string CustomerName);

/// <summary>The local side of a comparison row: the tracking unit and what Wialon should show for it.</summary>
public sealed class LocalUnitSide
{
    public required int UnitId { get; init; }
    public required string SNo { get; init; }
    public string? UnitName { get; init; }
    /// <summary>The name Wialon should show: unit name, else asset code, else asset number (as the Wialon sync names units).</summary>
    public string? ExpectedName { get; init; }
    public required UStatus Status { get; init; }
    /// <summary>The Wialon unit id stored on the tracking unit.</summary>
    public long? WUnitId { get; init; }
    /// <summary>The SIM card number stored locally: 9 digits without the country code.</summary>
    public string? SimCardNo { get; init; }

    public required int CustomerId { get; init; }
    public required string CustomerName { get; init; }
    public required int ParentId { get; init; }
    public required string ParentName { get; init; }
    /// <summary>Wialon user of the parent customer (or of the customer when it has no parent).</summary>
    public long? RootWUserId { get; init; }
    /// <summary>Account of that user: the account the unit must be billed to. Null when unknown.</summary>
    public long? ExpectedAccountId { get; init; }
    /// <summary>Groups the unit must be in: the parent's main group and, for a child owner, its sub group.</summary>
    public IReadOnlyList<WialonGroupRef> WantedGroups { get; init; } = [];
    /// <summary>Sub groups of the parent's other children: the unit must not be in them.</summary>
    public IReadOnlyList<WialonGroupRef> ForbiddenGroups { get; init; } = [];

    public bool IsActive => Status is UStatus.InstalledActiveGprs or UStatus.InstalledActiveHosting or UStatus.InstalledActive;
}

/// <summary>The Wialon side of a comparison row.</summary>
public sealed class WialonUnitSide
{
    public required long Id { get; init; }
    public string? Name { get; init; }
    public string? UniqueId { get; init; }
    public string? Phone { get; init; }
    public bool IsActive { get; init; }
    public long AccountId { get; init; }
    public IReadOnlySet<long> GroupIds { get; init; } = new HashSet<long>();
}

public enum UnitMatch
{
    /// <summary>Found by the Wialon unit id stored on the tracking unit.</summary>
    WialonId,
    /// <summary>Found by serial number (Wialon unique id), because the stored id was empty or not found.</summary>
    SerialNumber,
    /// <summary>Only one side exists.</summary>
    None
}

/// <summary>One unit to compare: a local unit, a Wialon unit, or both.</summary>
public sealed class UnitsVsWialonSource
{
    public LocalUnitSide? Local { get; init; }
    public WialonUnitSide? Wialon { get; init; }
    public UnitMatch Match { get; init; }
    /// <summary>For a Wialon-only unit: the parent customer whose account the unit is billed to, if any.</summary>
    public (int Id, string Name)? WialonOnlyParent { get; init; }
}
