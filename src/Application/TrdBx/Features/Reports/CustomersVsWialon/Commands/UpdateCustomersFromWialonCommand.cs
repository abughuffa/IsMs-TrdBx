using CleanArchitecture.Blazor.Application.Features.Customers.Caching;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Queries;
using CleanArchitecture.Blazor.Domain;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Commands;

/// <summary>
/// Updates local customers from Wialon: UserName, WUserId and WUnitGroupId. Nothing is changed on Wialon. The user and
/// unit group are matched exactly as the report matches them. The account name is not copied: a user that was never
/// given its own account is in somebody else's.
/// </summary>
public sealed class UpdateCustomersFromWialonCommand : ICacheInvalidatorRequest<Result<UpdateCustomersFromWialonResult>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.SyncCustomers;

    public required IReadOnlyCollection<int> CustomerIds { get; init; }
    public string CacheKey => CustomerCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => CustomerCacheKey.Tags;
}

/// <param name="Updated">Customers that were changed.</param>
/// <param name="Unchanged">Customers already equal to Wialon.</param>
/// <param name="Failures">Customers that could not be updated, with the reason.</param>
public sealed record UpdateCustomersFromWialonResult(int Updated, int Unchanged, IReadOnlyList<string> Failures);

public sealed class UpdateCustomersFromWialonCommandHandler
    : IRequestHandler<UpdateCustomersFromWialonCommand, Result<UpdateCustomersFromWialonResult>>
{
    /// <summary>Length of the UserName column.</summary>
    private const int MaxUserNameLength = 50;

    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;

    public UpdateCustomersFromWialonCommandHandler(IApplicationDbContextFactory dbContextFactory, IWialonService wialon)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
    }

    public async ValueTask<Result<UpdateCustomersFromWialonResult>> Handle(UpdateCustomersFromWialonCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var ids = request.CustomerIds.Distinct().ToList();

        IReadOnlyList<CustomersVsWialonSource> sources;
        try
        {
            (sources, _) = await CustomersVsWialonReportLoader.MatchAsync(context, _wialon, cancellationToken);
        }
        catch (WialonApiException ex)
        {
            return await Result<UpdateCustomersFromWialonResult>.FailureAsync(AppText.Get("Reading Wialon failed: {0}", ex.Message));
        }

        var wialonOf = sources.Where(s => s.Local is not null && s.Wialon is not null)
            .ToDictionary(s => s.Local!.CustomerId, s => s.Wialon!);
        var customers = await context.Customers.Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);

        var updated = 0;
        var unchanged = 0;
        var failures = ids.Except(customers.Select(c => c.Id)).Select(id => AppText.Get("Customer {0} was not found.", id)).ToList();

        foreach (var customer in customers)
        {
            if (!wialonOf.TryGetValue(customer.Id, out var wialon))
            {
                failures.Add(AppText.Get("{0}: not found on Wialon.", customer.Name));
                continue;
            }
            if (wialon.User.Name?.Trim().Length > MaxUserNameLength)
            {
                failures.Add(AppText.Get("{0}: the Wialon user name is longer than {1} characters.", customer.Name, MaxUserNameLength));
                continue;
            }

            if (Apply(customer, wialon))
            {
                customer.AddDomainEvent(new CustomerUpdatedEvent(customer));
                updated++;
            }
            else
            {
                unchanged++;
            }
        }

        if (updated > 0) await context.SaveChangesAsync(cancellationToken);
        return await Result<UpdateCustomersFromWialonResult>.SuccessAsync(new UpdateCustomersFromWialonResult(updated, unchanged, failures));
    }

    /// <summary>Copies the user name and the ids onto the customer; true when something changed. An id is never cleared.</summary>
    public static bool Apply(Customer customer, WialonCustomerSide wialon)
    {
        var userName = string.IsNullOrWhiteSpace(wialon.User.Name) ? customer.UserName : wialon.User.Name.Trim();
        var userId = checked((int)wialon.User.Id);
        var groupId = wialon.Group is { } group ? checked((int)group.Id) : customer.WUnitGroupId;

        if (customer.UserName == userName && customer.WUserId == userId && customer.WUnitGroupId == groupId)
            return false;

        customer.UserName = userName;
        customer.WUserId = userId;
        customer.WUnitGroupId = groupId;
        return true;
    }
}
