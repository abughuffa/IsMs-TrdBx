using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.LastSubscriptions.DTOs;

/// <summary>Another subscription of the same unit, used for the overlap and same-day checks.</summary>
public sealed record SubscriptionPeriod(int Id, DateOnly SsDate, DateOnly SeDate);

/// <summary>Everything the analyzer needs about one unit and its last subscription.</summary>
public sealed class LastSubscriptionSource
{
    // Unit and customers
    public required int UnitId { get; init; }
    public required string SNo { get; init; }
    public string? UnitName { get; init; }
    public required UStatus UnitStatus { get; init; }
    public required int CustomerId { get; init; }
    public required string CustomerName { get; init; }
    public bool CustomerIsAvailable { get; init; } = true;
    /// <summary>The customer's parent, or the customer itself when it has none.</summary>
    public required int ParentId { get; init; }
    public required string ParentName { get; init; }

    // Last subscription
    public required int SubscriptionId { get; init; }
    public required string SubscriptionDescription { get; init; }
    public required DateOnly SsDate { get; init; }
    public required DateOnly SeDate { get; init; }
    public decimal DailyFees { get; init; }
    public int CaseCode { get; init; }
    public bool Invoiced { get; init; }

    // Its service log
    public required int ServiceLogId { get; init; }
    public required string ServiceNo { get; init; }
    public required ServiceTask ServiceTask { get; init; }
    public required string ServiceLogDescription { get; init; }
    public required DateOnly SerDate { get; init; }
    public bool IsBilled { get; init; }
    public required int ServiceLogCustomerId { get; init; }
    /// <summary>Parent group of the service log's customer (the customer itself when it has no parent).</summary>
    public required int ServiceLogParentId { get; init; }
    public int SubscriptionsOnServiceLog { get; init; } = 1;

    // Context
    /// <summary>The unit's other subscriptions (excluding the last one).</summary>
    public IReadOnlyList<SubscriptionPeriod> OtherSubscriptions { get; init; } = [];
}
