

namespace CleanArchitecture.Blazor.Application.Common.Results;

public sealed class SubscriptionResult
{
    public bool IsAllowed => Unit.IsAllowed;
    public UnitRecord? Unit { get; init; } = default;
    public string? RejectReason { get; init; }
}

