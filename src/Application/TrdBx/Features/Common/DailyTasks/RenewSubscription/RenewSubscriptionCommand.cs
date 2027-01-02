using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;


namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.RenewSubscription;

/// <summary>Renews the last subscription of each unit, with one service log per unit.</summary>
public class RenewSubscriptionCommand : ICacheInvalidatorRequest<Result<RenewSubscriptionResult>>
{
    public required IReadOnlyCollection<int> Ids { get; init; }
    public IEnumerable<string> Tags => TrackingUnitCacheKey.DailyTaskTags;
    [Display(Name = "TsDate")] public DateOnly TsDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "CreateAnnualSub")] public bool CreateAnnualSub { get; set; } = false;
    /// <summary>
    /// The last subscriptions shown by the Last Subscriptions report; null for the other callers. When set, only units
    /// whose last subscription is still one of these and ends before the last day of the current year are renewed: the
    /// report's rows are cached, so a unit may already have been renewed. A subscription that has not expired yet,
    /// or that one more year would leave expired, is then renewed up to the last day of the current year, whatever
    /// <see cref="CreateAnnualSub"/> says.
    /// </summary>
    public IReadOnlyCollection<int>? ShownSubscriptionIds { get; init; }
    /// <summary>Overrides "today" (tests). Null means the server's local date.</summary>
    public DateOnly? Today { get; init; }
}

/// <param name="Renewed">Units that got a new subscription.</param>
/// <param name="Failures">Units that were not renewed, with the reason.</param>
public sealed record RenewSubscriptionResult(int Renewed, IReadOnlyList<string> Failures);

/// <summary>Fails only when no unit at all could be renewed.</summary>
public class RenewSubscriptionCommandHandler : IRequestHandler<RenewSubscriptionCommand, Result<RenewSubscriptionResult>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISubscriptionServices _subscriptionServices;

    public RenewSubscriptionCommandHandler(
       IApplicationDbContextFactory dbContextFactory, ISubscriptionServices subscriptionServices)
    {
        _dbContextFactory = dbContextFactory;
        _subscriptionServices = subscriptionServices;
    }

    public async ValueTask<Result<RenewSubscriptionResult>> Handle(RenewSubscriptionCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var ids = request.Ids.Distinct().ToList();
        var units = await context.TrackingUnits.Where(x => ids.Contains(x.Id))
            .Include(u => u.Subscriptions)
            .OrderBy(u => u.Id)
            .ToListAsync(cancellationToken);

        var renewed = 0;
        var failures = ids.Except(units.Select(u => u.Id)).Select(id => $"#{id}: {AppText.Get("Unit not found")}").ToList();
        var prices = new Dictionary<(int CustomerId, int ModelId), CPrice>();
        string? serviceNo = null;

        foreach (var unit in units)
        {
            if (WhyNotRenewable(unit, request) is { } reason)
            {
                failures.Add($"{unit.SNo}: {reason}");
                continue;
            }

            var customerId = unit.CustomerId!.Value;
            if (!prices.TryGetValue((customerId, unit.TrackingUnitModelId), out var price))
            {
                try
                {
                    price = await _subscriptionServices.PriceResolverForCustomerAsync(context, customerId, unit.TrackingUnitModelId, cancellationToken);
                }
                catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException)
                {
                    // No price for this customer: the other units can still be renewed.
                    failures.Add($"{unit.SNo}: {ex.Message}");
                    continue;
                }
                prices[(customerId, unit.TrackingUnitModelId)] = price;
            }

            // The logs are saved together, so only the first number is read from the database.
            serviceNo = serviceNo is null
                ? await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.ServiceLog, request.TsDate, cancellationToken)
                : SerialNumbers.After(serviceNo);

            var serviceLog = CreateServiceLog(unit, customerId, price, serviceNo, request);
            serviceLog.AddDomainEvent(new ServiceLogCreatedEvent(serviceLog));
            context.ServiceLogs.Add(serviceLog);
            renewed++;
        }

        if (renewed == 0) return await Result<RenewSubscriptionResult>.FailureAsync(failures);

        await context.SaveChangesAsync(cancellationToken);
        return await Result<RenewSubscriptionResult>.SuccessAsync(new RenewSubscriptionResult(renewed, failures));
    }

    /// <summary>The unit's last subscription. For the report it is the one the report shows: the latest end date.</summary>
    private static Subscription? LastSubscription(TrackingUnit unit, RenewSubscriptionCommand request) =>
        request.ShownSubscriptionIds is null
            ? unit.Subscriptions?.OrderBy(x => x.Id).LastOrDefault()
            : unit.Subscriptions?.OrderBy(x => x.SeDate).ThenBy(x => x.SsDate).ThenBy(x => x.Id).LastOrDefault();

    private static DateOnly TodayOf(RenewSubscriptionCommand request) => request.Today ?? DateOnly.FromDateTime(DateTime.Now);

    /// <summary>The reason the unit cannot be renewed, or null when it can.</summary>
    private static string? WhyNotRenewable(TrackingUnit unit, RenewSubscriptionCommand request)
    {
        if (!Packages.IsActive(unit.UStatus))
            return AppText.Get("StatusControlException");

        if (unit.CustomerId is null)
            return AppText.Get("Renew Subscription Faild");

        var last = LastSubscription(unit, request);
        if (request.ShownSubscriptionIds is { } shown)
        {
            if (last is null || !shown.Contains(last.Id))
                return AppText.Get("The last subscription has changed since the report was generated; it may already have been renewed.");

            if (last.SeDate >= BillingCalendar.LastDayOfYear(TodayOf(request)))
                return AppText.Get("The subscription already covers the current year.");
        }

        if (!(last?.SeDate < BillingCalendar.LastDayOfYear(request.TsDate)))
            return AppText.Get("Selected unit Subscription greater than current period end date");

        return null;
    }

    private static ServiceLog CreateServiceLog(TrackingUnit unit, int customerId, CPrice price, string serviceNo, RenewSubscriptionCommand request)
    {
        var lastEnd = LastSubscription(unit, request)!.SeDate;
        var startDate = lastEnd.AddDays(1);
        // From the report, before it expires or when an annual renewal would already be over: up to the end of the current year.
        var today = TodayOf(request);
        var restOfYear = request.ShownSubscriptionIds is not null
            && (lastEnd >= today || (request.CreateAnnualSub && !BillingCalendar.AnnualRenewalApplies(lastEnd, today)));
        var annual = request.CreateAnnualSub && !restOfYear;
        var endDate = BillingCalendar.RenewalEnd(lastEnd, restOfYear ? today : request.TsDate, annual);

        var serviceLog = new ServiceLog()
        {
            Description = $"تجديد اشتراك الوحدة ({unit.SNo}) بالمركبة ({unit.UnitName}).",
            ServiceNo = serviceNo,
            ServiceTask = ServiceTask.RenewUnitSub,
            CustomerId = customerId,
            SerDate = request.TsDate,
            Amount = 0.0m,
            IsDeserved = true,
            IsBilled = false,
        };

        switch (unit.UStatus)
        {
            case UStatus.InstalledActiveGprs:
                {
                    serviceLog.Subscriptions = [ new() {
                            LastPaidFees = SubPackageFees.GprsFees,
                            DescriptionKey = SubscriptionDescriptions.Renewal(SubPackage.ActiveGprs),
                            Description = SubscriptionDescriptions.Render(SubscriptionDescriptions.Renewal(SubPackage.ActiveGprs), startDate, endDate),
                            TrackingUnitId = unit.Id,
                            SsDate = startDate,
                            SeDate = endDate,
                            EndDateIncluded = true,
                            DailyFees = BillingCalendar.RenewalRate(price.Gprs, startDate, endDate, annual)
                        }];
                    serviceLog.WialonTasks = [];
                    break;
                }
            case UStatus.InstalledActiveHosting:
                {
                    serviceLog.Subscriptions = [ new() {
                            LastPaidFees = SubPackageFees.HostFees,
                            DescriptionKey = SubscriptionDescriptions.Renewal(SubPackage.ActiveHosting),
                            Description = SubscriptionDescriptions.Render(SubscriptionDescriptions.Renewal(SubPackage.ActiveHosting), startDate, endDate),
                            TrackingUnitId = unit.Id,
                            SsDate = startDate,
                            SeDate = endDate,
                            EndDateIncluded = true,
                            DailyFees = BillingCalendar.RenewalRate(price.Host, startDate, endDate, annual)
                        }];
                    serviceLog.WialonTasks = [];
                    break;
                }
            case UStatus.InstalledActive:
                {
                    serviceLog.Subscriptions = [ new() {
                            LastPaidFees = SubPackageFees.FullFees,
                            DescriptionKey = SubscriptionDescriptions.Renewal(SubPackage.Active),
                            Description = SubscriptionDescriptions.Render(SubscriptionDescriptions.Renewal(SubPackage.Active), startDate, endDate),
                            TrackingUnitId = unit.Id,
                            SsDate = startDate,
                            SeDate = endDate,
                            EndDateIncluded = true,
                            DailyFees = BillingCalendar.RenewalRate(price.Gprs + price.Host, startDate, endDate, annual)
                        }];
                    serviceLog.WialonTasks = [];
                    break;
                }
        }

        return serviceLog;
    }
}
