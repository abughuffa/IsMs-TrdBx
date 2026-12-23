using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.SimCardsExpiry.DTOs;

/// <summary>An installed tracking unit and its SIM card, as loaded for the analyzer.</summary>
public sealed class SimCardExpirySource
{
    public required int UnitId { get; init; }
    public required string SNo { get; init; }
    public string? UnitName { get; init; }
    public required UStatus UnitStatus { get; init; }

    public required int CustomerId { get; init; }
    public required string CustomerName { get; init; }
    /// <summary>The customer's parent, or the customer itself when it has none.</summary>
    public required int ParentId { get; init; }
    public required string ParentName { get; init; }

    /// <summary>Null when the unit has no SIM card.</summary>
    public int? SimCardId { get; init; }
    public string? SimCardNo { get; init; }
    public DateOnly? ExDate { get; init; }
    public bool IsOwned { get; init; } = true;
}
