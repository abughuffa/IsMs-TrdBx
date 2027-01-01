using CleanArchitecture.Blazor.Application.Features.Customers.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.Customers.Commands.Create;

public class CreateCustomerCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Customers.Create;

    [Display(Name = "Id")]
    public int Id { get; set; }

    /// <summary>The parent of a child customer; null creates a parent customer.</summary>
    [Display(Name = "ParentId")]
    public int? ParentId { get; set; }

    [Display(Name = "Name")]
    public string? Name { get; set; }
    [Display(Name ="Mobile1")]
    public string? Mobile1 { get; set; } = string.Empty;
    [Display(Name ="Mobile2")]
    public string? Mobile2 { get; set; } = string.Empty;
    [Display(Name ="Email")]
    public string? Email { get; set; } = string.Empty;

    [Display(Name = "Account")]
    public string? Account { get; set; }
    [Display(Name = "UserName")]
    public string? UserName { get; set; }
    [Display(Name = "BillingPlan")]
    public BillingPlan BillingPlan { get; set; } = BillingPlan.Advanced;
    [Display(Name = "IsTaxable")]
    public bool IsTaxable { get; set; } = false;
    [Display(Name = "IsRenewable")]
    public bool IsRenewable { get; set; } = false;

    public string CacheKey => CustomerCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => CustomerCacheKey.Tags;

}

public class CreateCustomerCommandHandler : IRequestHandler<CreateCustomerCommand, Result<int>>
{
        private readonly IObjectMapper _objectMapper;
        private readonly IApplicationDbContextFactory _dbContextFactory;
        private readonly IWialonCustomerProvisioner _wialonProvisioner;
        public CreateCustomerCommandHandler(
            IObjectMapper objectMapper,
            IApplicationDbContextFactory dbContextFactory,
            IWialonCustomerProvisioner wialonProvisioner)
        {
            _objectMapper = objectMapper;
            _dbContextFactory = dbContextFactory;
            _wialonProvisioner = wialonProvisioner;
        }
    public async ValueTask<Result<int>> Handle(CreateCustomerCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var item = _objectMapper.Map<Customer>(request);

        if (request.ParentId is not null)
        {
            var parent = await context.Customers.Where(p => p.Id == request.ParentId).FirstOrDefaultAsync(cancellationToken);
            if (parent is null)
                return await Result<int>.FailureAsync(AppText.Get("Parent customer {0} was not found.", request.ParentId));

            // BLogic (CustomersVsAccounts): only a parent on the Advanced billing plan has children;
            // a Basic parent owns its units directly and has no unit groups.
            if (parent.BillingPlan != BillingPlan.Advanced)
                return await Result<int>.FailureAsync(AppText.Get("Customer {0} is on the {1} billing plan; only Advanced customers can have child customers.", parent.Name, parent.BillingPlan));


            item.Account = parent.Account;
            item.BillingPlan = parent.BillingPlan;

            if (parent.BillingPlan == BillingPlan.Advanced)
            {
                item.IsTaxable = parent.IsTaxable;
                item.IsRenewable = parent.IsRenewable;
            }
        }

        // raise a create domain event
        item.AddDomainEvent(new CustomerCreatedEvent(item));
        context.Customers.Add(item);
        await context.SaveChangesAsync(cancellationToken);

        // Create the customer's user / account / unit group on Wialon and store their ids.
        // The customer is kept even when this fails: "Sync to Wialon" on the Customers page
        // retries it (the provisioner logs the error).
        var wialon = await _wialonProvisioner.ProvisionAsync(item.Id, cancellationToken);

        return wialon.Succeeded
            ? Result<int>.Success(item.Id)
            : Result<int>.SuccessWithWarnings(item.Id, [AppText.Get("Customer saved, but not set up on Wialon: {0}", wialon.ErrorMessage)]);

    }
}

