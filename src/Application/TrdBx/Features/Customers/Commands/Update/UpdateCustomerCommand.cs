using CleanArchitecture.Blazor.Application.Features.Customers.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.Customers.Commands.Update;

public class UpdateCustomerCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Customers.Edit;

    [Display(Name = "Id")]
    public int Id { get; set; }

    /// <summary>The parent of a child customer; null for a parent customer.</summary>
    [Display(Name = "ParentId")]
    public int? ParentId { get; set; }

    [Display(Name = "Name")]
    public string? Name { get; set; }
    [Display(Name = "Mobile1")]
    public string? Mobile1 { get; set; }
    [Display(Name = "Mobile2")]
    public string? Mobile2 { get; set; }
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [Display(Name = "Account")]
    public string? Account { get; set; }
    [Display(Name = "UserName")]
    public string? UserName { get; set; }

    /// <summary>Shown only: an update never changes the billing plan.</summary>
    [Display(Name = "BillingPlan")]
    public BillingPlan BillingPlan { get; set; }
    [Display(Name = "IsTaxable")]
    public bool IsTaxable { get; set; }
    [Display(Name = "IsRenewable")]
    public bool IsRenewable { get; set; }

    public string CacheKey => CustomerCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => CustomerCacheKey.Tags;
}

public class UpdateCustomerCommandHandler : IRequestHandler<UpdateCustomerCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;

    public UpdateCustomerCommandHandler(IApplicationDbContextFactory dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async ValueTask<Result<int>> Handle(UpdateCustomerCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var item = await context.Customers.Include(c => c.Children)
            .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (item is null)
            return await Result<int>.FailureAsync(AppText.Get("Customer not found"));

        // The two kinds are set up differently on Wialon (only a parent has an account).
        if (item.ParentId is null != request.ParentId is null)
            return await Result<int>.FailureAsync(AppText.Get("A parent customer cannot become a child customer, or a child a parent."));

        item.Name = request.Name ?? string.Empty;
        item.UserName = request.UserName ?? string.Empty;
        item.Mobile1 = request.Mobile1;
        item.Mobile2 = request.Mobile2;
        item.Email = request.Email;

        if (request.ParentId is not null)
        {
            var parent = await context.Customers
                .FirstOrDefaultAsync(p => p.Id == request.ParentId && p.ParentId == null, cancellationToken);
            if (parent is null)
                return await Result<int>.FailureAsync(AppText.Get("Parent customer {0} was not found.", request.ParentId));

            // BLogic (CustomersVsAccounts): only a parent on the Advanced billing plan has children.
            if (parent.BillingPlan != BillingPlan.Advanced)
                return await Result<int>.FailureAsync(AppText.Get("Customer {0} is on the {1} billing plan; only Advanced customers can have child customers.", parent.Name, parent.BillingPlan));

            item.ParentId = parent.Id;
            item.BillingPlan = parent.BillingPlan;
            CopyAccountSettings(parent, item);
        }
        else
        {
            item.Account = request.Account ?? string.Empty;
            item.IsTaxable = request.IsTaxable;
            item.IsRenewable = request.IsRenewable;

            foreach (var child in item.Children)
                CopyAccountSettings(item, child);
        }

        // raise a update domain event
        item.AddDomainEvent(new CustomerUpdatedEvent(item));
        await context.SaveChangesAsync(cancellationToken);
        return await Result<int>.SuccessAsync(item.Id);
    }

    /// <summary>A child always has its parent's account, taxable and renewable values.</summary>
    private static void CopyAccountSettings(Customer parent, Customer child)
    {
        child.Account = parent.Account;
        child.IsTaxable = parent.IsTaxable;
        child.IsRenewable = parent.IsRenewable;
    }
}
