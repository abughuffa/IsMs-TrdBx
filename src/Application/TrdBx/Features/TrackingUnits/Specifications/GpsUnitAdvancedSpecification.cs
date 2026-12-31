

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Specifications;
#nullable disable warnings
/// <summary>
/// Specification class for advanced filtering of TrackingUnits.
/// </summary>
public class TrackingUnitAdvancedSpecification : Specification<TrackingUnit>
{
    public TrackingUnitAdvancedSpecification(TrackingUnitAdvancedFilter filter)
    {
        var today = DateTime.UtcNow;
        var todayrange = today.GetDateRange(TrackingUnitListView.TODAY.ToString(), filter.LocalTimezoneOffset);
        var last30daysrange = today.GetDateRange(TrackingUnitListView.LAST_30_DAYS.ToString(),filter.LocalTimezoneOffset);

        Query.Where(q => q.SNo != null)
             .Where(filter.Keyword, !string.IsNullOrEmpty(filter.Keyword))
             //.Where(q => q.SNo.Contains(filter.Keyword) || q.SimCard.SimCardNo!.Contains(filter.Keyword), !string.IsNullOrEmpty(filter.Keyword))
             // A parent customer stands for itself and its children
             .Where(x => x.CustomerId == filter.CustomerId || x.Customer.ParentId == filter.CustomerId, filter.CustomerId is not null)
             .Where(x => x.UStatus == filter.UStatus, filter.UStatus is not null)
             .Where(x => x.CreatedAt >= todayrange.Start && x.CreatedAt < todayrange.End.AddDays(1), filter.ListView == TrackingUnitListView.TODAY)
             .Where(x => x.CreatedAt >= last30daysrange.Start, filter.ListView == TrackingUnitListView.LAST_30_DAYS);
       
    }
}
