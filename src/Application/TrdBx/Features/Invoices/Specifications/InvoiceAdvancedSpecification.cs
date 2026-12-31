using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Features.Invoices.Specifications;
#nullable disable warnings
/// <summary>
/// Specification class for advanced filtering of Invoices.
/// </summary>
public class InvoiceAdvancedSpecification : Specification<Invoice>
{
    public InvoiceAdvancedSpecification(InvoiceAdvancedFilter filter)
    {
        var today = DateTime.UtcNow;
        var todayrange = today.GetDateRange(InvoiceListView.TODAY.ToString());
        var last30daysrange = today.GetDateRange(InvoiceListView.LAST_30_DAYS.ToString());

        Query.Where(q => q.InvoiceNo != null)
             .Where(filter.Keyword, !string.IsNullOrEmpty(filter.Keyword))
             // A parent customer stands for itself and its children
             .Where(x => x.CustomerId == filter.CustomerId || x.Customer.ParentId == filter.CustomerId, filter.CustomerId is not null)
             .Where(x => x.InvoiceType == filter.InvoiceType, filter.InvoiceType is not null)
             .Where(x => x.IStatus == filter.IStatus, filter.IStatus is not null)
             .Where(q => q.CreatedById == filter.CurrentUser.UserId, filter.ListView == InvoiceListView.My && filter.CurrentUser is not null)
             .Where(x => x.CreatedAt >= todayrange.Start && x.CreatedAt < todayrange.End.AddDays(1), filter.ListView == InvoiceListView.TODAY)
             .Where(x => x.CreatedAt >= last30daysrange.Start, filter.ListView == InvoiceListView.LAST_30_DAYS);
    }
}
