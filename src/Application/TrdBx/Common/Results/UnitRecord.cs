

using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Results;

public sealed class UnitRecord

{
     public bool IsAllowed { get; init; }
    public UStatus NewStatus { get; init; }
    public List<TakenAction> TakenActions { get; init; } = new();
}

public enum TakenActionType { None, Delete, CreateNew, Credit, UpdateCurrent }

public sealed class TakenAction
{
    public TakenActionType Type { get; init; }
    public int? SubscriptionId { get; init; }
    public SubPackageFees? LastPaidFees { get; init; }
    public decimal? DailyFee { get; init; }
    public DateOnly? SsDate { get; init; }
    public DateOnly? SeDate { get; init; }
    public string? Description { get; init; }
    public bool ServiceLogIsBilled { get; init; }
    public int? TargetSubscriptionId { get; init; }
}

public sealed class SubscriptionAction
{
    public TakenActionType Type { get; init; }
    public int? SubscriptionId { get; init; }
    public SubPackageFees? LastPaidFees { get; init; }
    public decimal? DailyFee { get; init; }
    public DateOnly? SsDate { get; init; }
    public DateOnly? SeDate { get; init; }
    public string? Description { get; init; }
    public bool ServiceLogIsBilled { get; init; }
    public int? TargetSubscriptionId { get; init; }
}
public sealed class WialonTaskAction
{
    public TakenActionType Type { get; init; }
    public WialonAPIAction WialonAPIAction { get; set; }
    public string Description { get; set; } = string.Empty;
}
