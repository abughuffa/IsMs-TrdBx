

namespace CleanArchitecture.Blazor.Application.Common.Results;

public sealed class SubscriptionResult
{
    public bool IsAllowed => Unit.IsAllowed;
    public UnitRecord Unit { get; init; }
    public string? RejectReason { get; init; }
}

