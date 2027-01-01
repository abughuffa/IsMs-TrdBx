using CleanArchitecture.Blazor.Application.Features.Customers.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Queries;
using CleanArchitecture.Blazor.Domain;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Commands;

/// <summary>
/// Sets WUserId and WUnitGroupId to null on customers that are only local, so "Sync to Wialon" accepts them again.
/// Wialon is read again first: a customer whose user is found there keeps its ids. Nothing is changed on Wialon.
/// </summary>
public sealed class ClearCustomerWialonIdsCommand : ICacheInvalidatorRequest<Result<ClearCustomerWialonIdsResult>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.SyncCustomers;

    public required IReadOnlyCollection<int> CustomerIds { get; init; }
    public string CacheKey => CustomerCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => CustomerCacheKey.Tags;
}

/// <param name="Cleared">Customers whose ids were removed.</param>
/// <param name="Unchanged">Customers that had no ids stored.</param>
/// <param name="Failures">Customers that kept their ids, with the reason.</param>
public sealed record ClearCustomerWialonIdsResult(int Cleared, int Unchanged, IReadOnlyList<string> Failures);

public sealed class ClearCustomerWialonIdsCommandHandler
    : IRequestHandler<ClearCustomerWialonIdsCommand, Result<ClearCustomerWialonIdsResult>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;

    public ClearCustomerWialonIdsCommandHandler(IApplicationDbContextFactory dbContextFactory, IWialonService wialon)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
    }

    public async ValueTask<Result<ClearCustomerWialonIdsResult>> Handle(ClearCustomerWialonIdsCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var ids = request.CustomerIds.Distinct().ToList();

        IReadOnlyList<CustomersVsWialonSource> sources;
        int usersRead;
        try
        {
            (sources, usersRead) = await CustomersVsWialonReportLoader.MatchAsync(context, _wialon, cancellationToken);
        }
        catch (WialonApiException ex)
        {
            return await Result<ClearCustomerWialonIdsResult>.FailureAsync(AppText.Get("Reading Wialon failed: {0}", ex.Message));
        }

        // A token that cannot see all users makes linked customers look local only (the page warns at the same limit).
        if (usersRead < sources.Count(s => s.Local is not null) / 2)
            return await Result<ClearCustomerWialonIdsResult>.FailureAsync(
                AppText.Get("Wialon returned only {0} users, far fewer than the local customers, so no ids were cleared. Check the Wialon token.", usersRead));

        var onWialon = sources.Where(s => s.Local is not null && s.Wialon is not null).Select(s => s.Local!.CustomerId).ToHashSet();
        var customers = await context.Customers.Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);

        var cleared = 0;
        var unchanged = 0;
        var failures = ids.Except(customers.Select(c => c.Id)).Select(id => AppText.Get("Customer {0} was not found.", id)).ToList();

        foreach (var customer in customers)
        {
            if (onWialon.Contains(customer.Id))
            {
                failures.Add(AppText.Get("{0}: has a user on Wialon, so its ids were kept.", customer.Name));
            }
            else if (customer.WUserId is null && customer.WUnitGroupId is null)
            {
                unchanged++;
            }
            else
            {
                customer.WUserId = null;
                customer.WUnitGroupId = null;
                customer.AddDomainEvent(new CustomerUpdatedEvent(customer));
                cleared++;
            }
        }

        if (cleared > 0) await context.SaveChangesAsync(cancellationToken);
        return await Result<ClearCustomerWialonIdsResult>.SuccessAsync(new ClearCustomerWialonIdsResult(cleared, unchanged, failures));
    }
}
