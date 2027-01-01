using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Features.Invoices.Caching;
using CleanArchitecture.Blazor.Application.Features.Invoices.DTOs;
using CleanArchitecture.Blazor.Application.Features.Invoices.Helper;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Features.Invoices.Commands.CreateForServiceLogs;

/// <summary>
/// Invoices the given deserved service logs to one customer, with one invoice for each invoice type among them.
/// All or nothing: one service log that cannot be invoiced refuses the whole request.
/// </summary>
public class CreateServiceLogInvoicesCommand : ICacheInvalidatorRequest<Result<CreateServiceLogInvoicesResult>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Invoices.Create;

    public required IReadOnlyCollection<int> Ids { get; init; }

    /// <summary>The customer on the invoices: the service logs' own customer, or their Advanced parent.</summary>
    public required int CustomerId { get; init; }

    /// <summary>From the latest service date among the service logs up to today.</summary>
    [Display(Name = "Invoice Date")]
    public DateOnly InvoiceDate { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    [Display(Name = "Discount Rate")]
    public decimal DiscountRate { get; set; } = 0.0m;
    [Display(Name = "Tax Rate")]
    public decimal TaxRate { get; set; } = 1.0m;
    [Display(Name = "IgnoreTaxes")]
    public bool IgnoreTaxes { get; set; } = false;

    public string CacheKey => InvoiceCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => InvoiceCacheKey.TagsWithServiceLogs;
}

/// <param name="InvoiceNos">Numbers of the invoices created, in invoice type order.</param>
public sealed record CreateServiceLogInvoicesResult(IReadOnlyList<string> InvoiceNos);

public class CreateServiceLogInvoicesCommandHandler
    : IRequestHandler<CreateServiceLogInvoicesCommand, Result<CreateServiceLogInvoicesResult>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IObjectMapper _objectMapper;
    private readonly ISubscriptionServices _subscriptionServices;

    public CreateServiceLogInvoicesCommandHandler(
        IApplicationDbContextFactory dbContextFactory, IObjectMapper objectMapper, ISubscriptionServices subscriptionServices)
    {
        _dbContextFactory = dbContextFactory;
        _objectMapper = objectMapper;
        _subscriptionServices = subscriptionServices;
    }

    public async ValueTask<Result<CreateServiceLogInvoicesResult>> Handle(
        CreateServiceLogInvoicesCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var customer = await context.Customers.Include(c => c.Parent)
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken);
        if (customer is null)
            return await Result<CreateServiceLogInvoicesResult>.FailureAsync(AppText.Get("Customer with ID {0} not found.", request.CustomerId));

        var ids = request.Ids.Distinct().ToList();
        var serviceLogs = await context.ServiceLogs
            .Include(l => l.Subscriptions)
            .Include(l => l.Customer)
            .Include(l => l.InvoiceItemGroup)
            .Where(l => ids.Contains(l.Id))
            .OrderBy(l => l.Id)
            .ToListAsync(cancellationToken);

        var errors = ids.Except(serviceLogs.Select(l => l.Id)).Select(id => AppText.Get("Service log #{0} was not found.", id))
            .Concat(serviceLogs.Select(l => WhyNotInvoiceable(l, customer)).OfType<string>())
            .ToList();
        if (errors.Count == 0 && serviceLogs.Max(l => l.SerDate) is var latest && request.InvoiceDate < latest)
            errors.Add(AppText.Get("The invoice date cannot be before {0}, the latest service date.", latest.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        if (errors.Count > 0) return await Result<CreateServiceLogInvoicesResult>.FailureAsync(errors);

        var invoices = new List<Invoice>();
        string? invoiceNo = null;
        foreach (var group in serviceLogs.GroupBy(l => InvoiceLogic.TypeOf(l.ServiceTask)!.Value).OrderBy(g => g.Key))
        {
            invoiceNo = invoiceNo is null
                ? await _subscriptionServices.GetSerialNumberAsync(context, SerialFor.Invoice, request.InvoiceDate, cancellationToken)
                : SerialNumbers.After(invoiceNo);

            var draft = new InvoiceDto
            {
                InvoiceNo = invoiceNo,
                InvoiceType = group.Key,
                Description = InvoiceLogic.DescriptionOf(group.Key),
                CustomerId = customer.Id,
                DisplayCusName = customer.Parent is null ? customer.Name : $"{customer.Parent.Name}-{customer.Name}",
                IsTaxable = customer.IsTaxable,
                InvoiceDate = request.InvoiceDate,
                DueDate = request.InvoiceDate.AddDays(30),
                DiscountRate = request.DiscountRate,
                TaxRate = request.TaxRate,
                IsTaxIgnored = request.IgnoreTaxes,
                IStatus = IStatus.Draft,
                InvoiceItemGroups = []
            };
            await InvoiceLogic.ProcessServiceLogsForInvoiceAsync(draft, group.ToList());
            InvoiceLogic.CalculateTotals(draft);

            var invoice = _objectMapper.Map<Invoice>(draft);
            invoice.AddDomainEvent(new InvoiceUpdatedEvent(invoice));
            context.Invoices.Add(invoice);
            invoices.Add(invoice);
        }

        // One save for all of them, so either every invoice is created or none.
        await context.SaveChangesAsync(cancellationToken);
        return await Result<CreateServiceLogInvoicesResult>.SuccessAsync(
            new CreateServiceLogInvoicesResult(invoices.Select(i => i.InvoiceNo).ToList()));
    }

    /// <summary>The reason this service log cannot go on an invoice to the customer, or null when it can.</summary>
    private static string? WhyNotInvoiceable(ServiceLog log, Customer customer)
    {
        if (!log.IsDeserved) return AppText.Get("Service log {0} is not deserved.", log.ServiceNo);
        if (log.InvoiceItemGroup is not null) return AppText.Get("Service log {0} is already invoiced.", log.ServiceNo);
        if (InvoiceLogic.TypeOf(log.ServiceTask) is null)
            return AppText.Get("Service log {0} has a task that is not invoiced: {1}.", log.ServiceNo, log.ServiceTask);

        // Only an Advanced parent is invoiced for its children, as in CreateInvoiceCommand.
        var isOwn = log.CustomerId == customer.Id;
        var isChild = customer.BillingPlan == BillingPlan.Advanced && log.Customer?.ParentId == customer.Id;
        return isOwn || isChild ? null : AppText.Get("Service log {0} does not belong to {1}.", log.ServiceNo, customer.Name);
    }
}
