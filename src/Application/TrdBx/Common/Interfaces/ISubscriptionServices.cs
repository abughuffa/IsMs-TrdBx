

using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

public interface ISubscriptionServices
{

 Task<decimal>  ServicPriceeResolverAsync(IApplicationDbContext cnx, ServiceTask serviceTask);
Task<CPrice> PriceResolverForCustomerAsync(IApplicationDbContext _cnx, int customerId, int modelId, CancellationToken cancellationToken = default);
    
Task<string> GetSerialNumberAsync( IApplicationDbContext cnx, SerialFor kind, DateOnly? date = null, CancellationToken cancellationToken = default);    // =====================================================================
    //  Single-unit public entry points
    // =====================================================================

     Task<SubscriptionResult> ActivateAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct);

    Task<SubscriptionResult> ActivateGprsAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct);

    Task<SubscriptionResult> ActivateHostingAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct);
    Task<SubscriptionResult> DeactivateAsync(
        TrackingUnit unit, DateOnly taskDate,
        CPrice cprice, CancellationToken ct);

    /// <summary>
    /// Transfer of an active unit to the same package: no subscription change,
    /// only the Wialon tasks that bring the unit in line with its new asset and customer.
    /// </summary>
    Task<SubscriptionResult> KeepPackageAsync(TrackingUnit unit, CancellationToken ct);

    // =====================================================================
    //  Merge Subscriptions public entry points
    // =====================================================================
    Task<ReplacementResult> MergeSubscriptionsAsync(
    TrackingUnit ru, TrackingUnit su, DateOnly taskDate,
    List<CPrice> cprices, SubPackage targetPackage, CancellationToken ct);

     Task<ApplyOutcome> ApplyAsync(IApplicationDbContext cnx,
        TrackingUnit unit, ServiceLog log, SubscriptionResult result, CancellationToken cancellationToken = default);
   

    Task<ApplyOutcome> ApplyMergeAsync(IApplicationDbContext cnx,
        TrackingUnit replaced, TrackingUnit selected, ServiceLog log, ReplacementResult result,
        CancellationToken cancellationToken = default);
    }
