using CleanArchitecture.Blazor.Application.Features.Customers.Caching;
using System.ComponentModel.DataAnnotations;

namespace CleanArchitecture.Blazor.Application.Features.Customers.Commands.SyncToWialon;

/// <summary>
/// Links an available customer that has no Wialon user yet to Wialon: finds its user (by user
/// name) and unit group, creating whatever is missing, and stores WUserId / WUnitGroupId.
/// </summary>
public class SyncCustomerToWialonCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Customers.Edit;

    [Display(Name = "Id")]
    public int Id { get; set; }

    public string CacheKey => CustomerCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => CustomerCacheKey.Tags;
}

public class SyncCustomerToWialonCommandHandler : IRequestHandler<SyncCustomerToWialonCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonCustomerProvisioner _wialonProvisioner;

    public SyncCustomerToWialonCommandHandler(
        IApplicationDbContextFactory dbContextFactory,
        IWialonCustomerProvisioner wialonProvisioner)
    {
        _dbContextFactory = dbContextFactory;
        _wialonProvisioner = wialonProvisioner;
    }

    public async ValueTask<Result<int>> Handle(SyncCustomerToWialonCommand request, CancellationToken cancellationToken)
    {
        await using (var context = await _dbContextFactory.CreateAsync(cancellationToken))
        {
            var customer = await context.Customers.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

            if (customer is null)
                return await Result<int>.FailureAsync(AppText.Get("Customer with id: [{0}] not found.", request.Id));
            if (!customer.IsAvailable)
                return await Result<int>.FailureAsync(AppText.Get("Only an available customer can be synced to Wialon."));
            if (customer.WUserId is not null)
                return await Result<int>.FailureAsync(AppText.Get("This customer is already linked to a Wialon user."));
        }

        var result = await _wialonProvisioner.ProvisionAsync(request.Id, cancellationToken);

        return result.Succeeded
            ? await Result<int>.SuccessAsync(request.Id)
            : await Result<int>.FailureAsync(result.Errors);
    }
}
