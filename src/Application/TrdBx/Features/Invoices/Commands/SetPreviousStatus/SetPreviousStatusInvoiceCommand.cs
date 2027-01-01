using CleanArchitecture.Blazor.Application.Features.Invoices.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.Invoices.Commands.SetPreviousStatus;

public class SetPreviousStatusInvoiceCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Invoices.ChangeStatus;

    [Display(Name = "Id")]
    public int Id { get; }
    public string CacheKey => InvoiceCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => InvoiceCacheKey.Tags;
    public SetPreviousStatusInvoiceCommand(int id)
    {
        Id = id;
    }

}

public class SetPreviousStatusInvoiceCommandHandler : IRequestHandler<SetPreviousStatusInvoiceCommand, Result<int>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;

    public SetPreviousStatusInvoiceCommandHandler(
        IApplicationDbContextFactory dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;

    }
    public async ValueTask<Result<int>> Handle(SetPreviousStatusInvoiceCommand request, CancellationToken cancellationToken)
    {

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var item = await context.Invoices.FindAsync(request.Id, cancellationToken);
        if (item == null) return await Result<int>.FailureAsync(AppText.Get("Invoice not found"));


        if (item.IStatus is not (IStatus.SentToTax or IStatus.Ready or IStatus.Billed))
            {
                return await Result<int>.FailureAsync(
                    AppText.Get("Failed to set Invoice with id: [{0}] to previous status.", request.Id));
            }

        switch (item.IStatus)
        {
            case IStatus.SentToTax:
                {
                    item.IStatus = IStatus.Draft;
                    break;
                }
            case IStatus.Ready:
                {
                    if (item.IsTaxable)
                    {
                        item.IStatus = IStatus.SentToTax;
                    }
                    else
                    {
                        item.IStatus = IStatus.Draft;
                    }
                    break;
                }
            case IStatus.Billed:
                {
                    item.IStatus = IStatus.Ready;
                    break;
                }
        }

        // raise a update domain event
        item.AddDomainEvent(new InvoiceUpdatedEvent(item));
        await context.SaveChangesAsync(cancellationToken);
        return await Result<int>.SuccessAsync(item.Id);

    }
}

