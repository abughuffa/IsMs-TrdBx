
using CleanArchitecture.Blazor.Application.Features.Invoices.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;


namespace CleanArchitecture.Blazor.Application.Features.Invoices.Helper;


public class InvoiceLogic 
{

    /// <summary>
    /// The type of invoice a service log goes on, or null when its task is never invoiced.
    /// Same tasks as the UnBilled…InvoiceBy… specifications.
    /// </summary>
    public static InvoiceType? TypeOf(ServiceTask task) => task switch
    {
        ServiceTask.Check => InvoiceType.Check,
        ServiceTask.Install => InvoiceType.Install,
        ServiceTask.Replace => InvoiceType.Replace,
        ServiceTask.RenewUnitSub => InvoiceType.Renew,
        ServiceTask.ActivateUnit or ServiceTask.ActivateUnitForGprs or ServiceTask.ActivateUnitForHosting
            or ServiceTask.DeactivateUnit => InvoiceType.Subscription,
        ServiceTask.Recover or ServiceTask.ReInstall or ServiceTask.Transfer or ServiceTask.InstallSimCard
            or ServiceTask.RecoverSimCard or ServiceTask.ReplacSimCard => InvoiceType.Support,
        _ => null
    };

    /// <summary>The description printed on an invoice of this type.</summary>
    public static string DescriptionOf(InvoiceType type) => type switch
    {
        InvoiceType.Check => "فاتورة فحص فني",
        InvoiceType.Install => "فاتورة سداد وحدات تتبع",
        InvoiceType.Replace => "فاتورة استبدال وحدات",
        InvoiceType.Renew => "فاتورة تجديد اشتراك",
        InvoiceType.Subscription => "فاتورة تفعيل / إلغاء تفعيل الاشتراك",
        InvoiceType.Support => "فاتورة اعمال دعم فني",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };

    /// <summary>Fills in the discount, tax and grand total from the invoice's total and rates.</summary>
    public static void CalculateTotals(InvoiceDto invoice)
    {
        invoice.DiscountAmount = invoice.Total * (invoice.DiscountRate / 100);
        invoice.TaxableAmount = invoice.Total - invoice.DiscountAmount;

        if (invoice.IsTaxIgnored)
        {
            invoice.TaxAmount = 0.0m;
            invoice.GrandTotal = invoice.TaxableAmount;
        }
        else
        {
            invoice.TaxAmount = Math.Round(invoice.TaxableAmount * (invoice.TaxRate / 100), 3, MidpointRounding.AwayFromZero);
            invoice.GrandTotal = Math.Round(invoice.TaxableAmount + invoice.TaxAmount, 3, MidpointRounding.AwayFromZero);
        }
    }

    public static async Task ProcessServiceLogsForInvoiceAsync(InvoiceDto invoice, List<ServiceLog> serviceLogs)
    {
        int groupSerialIndex = 1; // Start serial index at 1 for first group

        foreach (var serviceLog in serviceLogs)
        {
            // Convert service log to invoice item group with proper serial index
            var itemGroup = await CreateInvoiceItemGroupAsync(serviceLog, groupSerialIndex++);
            invoice.InvoiceItemGroups.Add(itemGroup); // Add group to invoice

            // Mark service log as billed since it's now included in invoice
            serviceLog.IsBilled = true;
        }

        // Calculate total invoice Total by summing all group subtotals
        invoice.Total = invoice.InvoiceItemGroups.Sum(ig => ig.SubTotal);
    }

    public static async Task<InvoiceItemGroupDto> CreateInvoiceItemGroupAsync(ServiceLog serviceLog, int serialIndex)
    {
        // Convert service log amount from Double to decimal for consistency
        //decimal serviceLogAmount = (decimal)serviceLog.Amount;
        decimal subsTotal = 0.0m; // Initialize subtotal for Subscriptions
        int itemSubSerialIndex = 1; // Start sub-serial index at 1

        // Create item group with basic information from service log
        var itemGroup = new InvoiceItemGroupDto
        {
            SerialIndex = serialIndex, // Position in invoice
            ServiceLogId = serviceLog.Id, // Link to original service log 
            Description = serviceLog.Description, // Copy description
            Amount = serviceLog.Amount,
            SubTotal = 0.0m,
            InvoiceItems = new()
        };



        // Process each Sub in the service log
        foreach (var subscription in serviceLog.Subscriptions.OrderBy(s => s.Id))
        {
            // Convert Sub to invoice item
            var invoiceItem = await CreateInvoiceItemAsync(subscription, itemSubSerialIndex++);
            itemGroup.InvoiceItems.Add(invoiceItem); // Add item to group
            subsTotal += (decimal)invoiceItem.Amount; // Accumulate Sub amounts
        }

        // Calculate group subtotal: servicelog amount + sum of all Sub amounts
        itemGroup.SubTotal = serviceLog.Amount + subsTotal;

        return itemGroup;
    }

    public static async Task<InvoiceItemDto> CreateInvoiceItemAsync(Subscription subscription, int subSerialIndex)
    {
        // Create invoice item with all required information
        return new InvoiceItemDto
        {
            SubSerialIndex = subSerialIndex, // Position in item group
            SubscriptionId = subscription.Id, // Link to original Sub
            Description = subscription.Description, // Copy description
            Amount = (decimal)subscription.Amount, // Convert amount to decimal
        };
    }

}

