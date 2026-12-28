using CleanArchitecture.Blazor.Application.Features.Customers.Caching;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.Customers.Commands.Update;

public class UpdateCustomerCommand : ICacheInvalidatorRequest<Result<int>>
{
    [Display(Name = "Id")]
    public int Id { get; set; }
    [Display(Name = "ParentId")]
    public int? ParentId { get; set; }

    [Display(Name = "Name")]
    public string? Name { get; set; }

    [Display(Name = "UserName")]
    public string? UserName { get; set; }

    [Display(Name ="Mobile1")]
    public string? Mobile1 { get; set; }
    [Display(Name ="Mobile2")]
    public string? Mobile2 { get; set; }
    [Display(Name ="Email")]
    public string? Email { get; set; }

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
    private readonly IObjectMapper _objectMapper;
    public UpdateCustomerCommandHandler(
        IObjectMapper objectMapper,
        IApplicationDbContextFactory dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
        _objectMapper = objectMapper;
    }
    public async ValueTask<Result<int>> Handle(UpdateCustomerCommand request, CancellationToken cancellationToken)
    {

       await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var item = await context.Customers.Include(p => p.Children).FirstAsync(p => p.Id == request.Id, cancellationToken);
        if (item == null) return await Result<int>.FailureAsync(AppText.Get("Customer not found"));

        item = _objectMapper.Map(request, item);



        if (request.ParentId is not null)
        {
                foreach (var c in item.Children)
                {
                    c.Account = item.Account;
                    c.IsTaxable = item.IsTaxable;
                    c.IsRenewable = item.IsRenewable;
                }
        }


        // raise a update domain event
        item.AddDomainEvent(new CustomerUpdatedEvent(item));
        await context.SaveChangesAsync(cancellationToken);
        return await Result<int>.SuccessAsync(item.Id);

    }
}

