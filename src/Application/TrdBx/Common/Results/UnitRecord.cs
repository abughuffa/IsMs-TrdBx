using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Results;

public enum TakenActionType { None, Delete, CreateNew, Credit, UpdateCurrent }

public sealed class UnitRecord
{
    public bool IsAllowed { get; init; }
    public UStatus NewStatus { get; init; }
    public List<SubscriptionAction> SubscriptionActions { get; init; } = new();
    public List<WialonTaskAction> WialonTaskActions { get; set; } = new();
}

public sealed class SubscriptionAction
{
    public TakenActionType Type { get; init; }
    public int? SubscriptionId { get; init; }
    public SubPackageFees? LastPaidFees { get; init; }
    public decimal? DailyFee { get; init; }
    public DateOnly? SsDate { get; init; }
    public DateOnly? SeDate { get; init; }
    /// <summary>Key of a <see cref="Shared.SubscriptionDescriptions"/> template; the applier fills in the dates.</summary>
    public string? DescriptionKey { get; init; }
    public bool ServiceLogIsBilled { get; init; }
    public int? TargetSubscriptionId { get; init; }
}
public sealed class WialonTaskAction
{
    public TakenActionType Type { get; init; }
    public WialonAPIAction WialonAPIAction { get; init; }
    public string Description { get; init; } = string.Empty;
}
