using CleanArchitecture.Blazor.Application.Features.Invoices.Caching;
using CleanArchitecture.Blazor.Domain.Enums;


namespace CleanArchitecture.Blazor.Application.Features.Invoices.Commands.Delete;

public class DeleteInvoiceCommand : ICacheInvalidatorRequest<Result<int>>
{
    public int[] Id { get; }
    public IEnumerable<string> Tags => InvoiceCacheKey.Tags;
    public DeleteInvoiceCommand(int[] id)
    {
        Id = id;
    }
}

public class DeleteInvoiceCommandHandler :
             IRequestHandler<DeleteInvoiceCommand, Result<int>>

{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    public DeleteInvoiceCommandHandler(
       IApplicationDbContextFactory dbContextFactory
    )
    {
       _dbContextFactory = dbContextFactory;
    }

    // private readonly IApplicationDbContext _context;
    // public DeleteInvoiceCommandHandler(
    //     IApplicationDbContext context
    // )
    // {
    //     _context = context;
    // }
    /// <summary>
    /// Deletes the requested invoices whose status allows it. The others are kept and named in the result:
    /// as warnings when something was deleted, as the error when nothing was.
    /// </summary>
    public async ValueTask<Result<int>> Handle(DeleteInvoiceCommand request, CancellationToken cancellationToken)
    {
        try
        {
            await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
            // Load invoices with all related data for cleanup
            var invoices = await context.Invoices
                .Include(i => i.InvoiceItemGroups) // Load item groups
                    .ThenInclude(ig => ig.ServiceLog) // Load service log for each group
                .Include(i => i.InvoiceItemGroups)
                    .ThenInclude(ig => ig.InvoiceItems) // Load items in each group
                .Where(i => request.Id.Contains(i.Id))
                .ToListAsync(cancellationToken);

            if (invoices.Count == 0)
                return await Result<int>.FailureAsync(AppText.Get("Invoice with ID {0} not found.", string.Join(", ", request.Id)));

            var deletable = invoices.Where(CanDelete).ToList();
            var kept = invoices.Except(deletable).Select(i => i.InvoiceNo).ToList();
            var warnings = kept.Count == 0
                ? Array.Empty<string>()
                : new[] { AppText.Get("Not deleted because of their status: {0}", string.Join(", ", kept)) };

            if (deletable.Count == 0) return await Result<int>.FailureAsync(warnings);

            foreach (var invoice in deletable)
            {
                foreach (var itemGroup in invoice.InvoiceItemGroups)
                {
                    // Mark the service log as unbilled so it can be included in future invoices
                    if (itemGroup.ServiceLog != null)
                    {
                        itemGroup.ServiceLog.IsBilled = false;
                    }
                    context.InvoiceItems.RemoveRange(itemGroup.InvoiceItems); // Delete items first
                }
                context.InvoiceItemGroups.RemoveRange(invoice.InvoiceItemGroups); // Delete item groups

                invoice.AddDomainEvent(new InvoiceDeletedEvent(invoice));
                context.Invoices.Remove(invoice); // Delete invoice
            }

            var result = await context.SaveChangesAsync(cancellationToken); // Save all deletions together
            return Result<int>.SuccessWithWarnings(result, warnings);
        }
        catch
        {
            return await Result<int>.FailureAsync(AppText.Get("Error deleting invoice {0}", string.Join(", ", request.Id)));
        }
    }

    private static bool CanDelete(Invoice invoice) =>
        !(invoice.IStatus == IStatus.SentToTax
          || invoice.IsTaxable && (invoice.IStatus == IStatus.Ready
                                   || invoice.IStatus == IStatus.Billed
                                   || invoice.IStatus == IStatus.Canceled)
          || invoice.IStatus == IStatus.PartaillyPaid
          || invoice.IStatus == IStatus.Paid);
}
