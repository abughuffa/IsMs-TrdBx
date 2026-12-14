using CleanArchitecture.Blazor.Application.Features.Customers.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.Customers.Commands.Create;

public class CreateChildCommand : ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")]
    public int Id { get; set; }
    [Display(Name = "ParentId")]
    public int ParentId { get; set; }
    [Display(Name = "Name")]
    public string? Name { get; set; }

    [Display(Name = "UserName")]
    public string? UserName { get; set; }

    [Display(Name ="Mobile1")]
    public string? Mobile1 { get; set; } = string.Empty;
    [Display(Name ="Mobile2")]
    public string? Mobile2 { get; set; } = string.Empty;
    [Display(Name ="Email")]
    public string? Email { get; set; } = string.Empty;

    [Display(Name = "IsTaxable")]
    public bool IsTaxable { get; set; } = false;
    [Display(Name = "IsRenewable")]
    public bool IsRenewable { get; set; } = false;

    public string CacheKey => CustomerCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => CustomerCacheKey.Tags;

    //private class Mapping : Profile
    //{
    //    public Mapping()
    //    {
    //        CreateMap<CreateChildCommand, Customer>(MemberList.None)
    //            .ForMember(dest => dest.Account, opt => opt.Ignore())
    //            .ForMember(dest => dest.BillingPlan, opt => opt.Ignore());

    //    }
    //}
}

public class CreateChildCommandHandler : IRequestHandler<CreateChildCommand, Result<int>>
{

          private readonly IObjectMapper _objectMapper;
        private readonly IApplicationDbContextFactory _dbContextFactory;
        private readonly IWialonCustomerProvisioner _wialonProvisioner;
        public CreateChildCommandHandler(
            IObjectMapper objectMapper,
            IApplicationDbContextFactory dbContextFactory,
            IWialonCustomerProvisioner wialonProvisioner)
        {
            _objectMapper = objectMapper;
            _dbContextFactory = dbContextFactory;
            _wialonProvisioner = wialonProvisioner;
        }

    public async ValueTask<Result<int>> Handle(CreateChildCommand request, CancellationToken cancellationToken)
    {

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var parent = await context.Customers.Where(p => p.Id == request.ParentId).FirstAsync();
        //var item = _mapper.Map<Customer>(request);

        var item = _objectMapper.Map<Customer>(request);

        item.Account = parent.Account;
        item.BillingPlan = parent.BillingPlan;

        if (parent.BillingPlan == BillingPlan.Advanced)
        {
            item.IsTaxable = parent.IsTaxable;
            item.IsRenewable = parent.IsRenewable;
        }

        // raise a create domain event
        item.AddDomainEvent(new CustomerCreatedEvent(item));
        context.Customers.Add(item);
        await context.SaveChangesAsync(cancellationToken);

        // Create the customer's user / account / unit group on Wialon and store their ids.
        // The customer is kept even when this fails: "Sync to Wialon" on the Customers page
        // retries it (the provisioner logs the error).
        await _wialonProvisioner.ProvisionAsync(item.Id, cancellationToken);

        return await Result<int>.SuccessAsync(item.Id);
    
    }
}

