using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Services;

/// <summary>
/// Resolves what a customer actually pays for a tracking unit model: the customer's own
/// price list when there is one, otherwise the model defaults. Never guesses.
/// </summary>
public partial class SubscriptionServices
{
    public async Task<decimal>  ServicPriceeResolverAsync(IApplicationDbContext cnx, ServiceTask serviceTask)
    {
        // Get the Ccs record
        var sp = await cnx.ServicePrices.SingleOrDefaultAsync(c => c.ServiceTask == serviceTask);
        //return sp == null ? 0.0m : sp.Price;
        return sp?.Price ?? 0.0m;
        
    }

    public async Task<CPrice> PriceResolverForCustomerAsync(IApplicationDbContext _cnx, int customerId, int modelId, CancellationToken cancellationToken = default)
    {
        var customer = await _cnx.Customers
            .AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken)
            ?? throw new KeyNotFoundException(AppText.Get("Customer {0} was not found.", customerId));

        var model = await _cnx.TrackingUnitModels
            .AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == modelId, cancellationToken)
            ?? throw new KeyNotFoundException(AppText.Get("Tracking unit model {0} was not found.", modelId));

        var priceOwnerId = PriceOwner(customer);

        var custom = await _cnx.CusPrices
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.CustomerId == priceOwnerId && p.TrackingUnitModelId == modelId, cancellationToken);

        return custom is null
            ? new CPrice
            {
                TrackingUnitModelId = model.Id,
                Price = model.DefaultPrice,
                Host = model.DefaultHost,
                Gprs = model.DefaultGprs
            }
            : new CPrice
            {
                TrackingUnitModelId = custom.TrackingUnitModelId,
                Price = custom.Price,
                Host = custom.Host,
                Gprs = custom.Gprs
            };
    }

    /// <summary>
    /// An advanced customer is billed on its parent's price list. A missing parent is a data
    /// error, not a reason to fall back to the model defaults and quietly charge the wrong price.
    /// </summary>
    private static int PriceOwner(Customer customer) => customer.BillingPlan switch
    {
        BillingPlan.Advanced => customer.ParentId
            ?? throw new InvalidOperationException(
                AppText.Get("Customer {0} is on the advanced plan but has no parent to inherit prices from.", customer.Id)),
        _ => customer.Id
    };

}