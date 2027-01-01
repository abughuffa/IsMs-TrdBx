using CleanArchitecture.Blazor.Application.Features.Invoices.Caching;
using CleanArchitecture.Blazor.Domain.Enums;
using System.ComponentModel.DataAnnotations;
namespace CleanArchitecture.Blazor.Application.Features.Invoices.Commands.SetAsCanceled;

public class SetAsCanceledInvoiceCommand : ICacheInvalidatorRequest<Result<int>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Invoices.ChangeStatus;

    [Display(Name = "Id")]
    public int Id { get; }
    public string CacheKey => InvoiceCacheKey.GetAllCacheKey;
     public IEnumerable<string> Tags => InvoiceCacheKey.Tags;
    public SetAsCanceledInvoiceCommand(int id)
    {
        Id = id;
    }

}

public class SetAsCanceledInvoiceCommandHandler : IRequestHandler<SetAsCanceledInvoiceCommand, Result<int>>
{
            private readonly IApplicationDbContextFactory _dbContextFactory;

    public SetAsCanceledInvoiceCommandHandler(
        IApplicationDbContextFactory dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;

    }
    public async ValueTask<Result<int>> Handle(SetAsCanceledInvoiceCommand request, CancellationToken cancellationToken)
    {

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var item = await context.Invoices.FindAsync(request.Id, cancellationToken);
        if (item == null) return await Result<int>.FailureAsync(AppText.Get("Invoice not found"));


        // if (!(item.IStatus != IStatus.Billed || item.IStatus != IStatus.PartaillyPaid || item.IStatus != IStatus.Paid))
        // {
        //     return await Result<int>.FailureAsync($"Faild to set Invoice with id: [{request.Id}] as Canceled.");
        // }

        if (item.IStatus is not IStatus.Billed)
            {
                return await Result<int>.FailureAsync(
                    AppText.Get("Failed to set Invoice with id: [{0}]  as Canceled.", request.Id));
            }



        item.IStatus = IStatus.Canceled;

        // raise a update domain event
        item.AddDomainEvent(new InvoiceUpdatedEvent(item));
        await context.SaveChangesAsync(cancellationToken);
        return await Result<int>.SuccessAsync(item.Id);
    }
}

