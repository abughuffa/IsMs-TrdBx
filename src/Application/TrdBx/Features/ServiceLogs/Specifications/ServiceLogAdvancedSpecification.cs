using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Features.ServiceLogs.Specifications;
#nullable disable warnings
/// <summary>
/// Specification class for advanced filtering of ServiceLogs.
/// </summary>
public class ServiceLogAdvancedSpecification : Specification<ServiceLog>
{
    public ServiceLogAdvancedSpecification(ServiceLogAdvancedFilter filter)
    {
        var today = DateTime.UtcNow;
        var todayrange = today.GetDateRange(ServiceLogListView.TODAY.ToString());

        Query.Where(q => q.Subscriptions.Any(s => s.TrackingUnitId == filter.TrackingUnitId) ||
                         q.WialonTasks.Any(w => w.TrackingUnitId == filter.TrackingUnitId), !filter.TrackingUnitId.Equals(0))
            // A parent customer stands for itself and its children
            .Where(x => x.CustomerId == filter.CustomerId || x.Customer.ParentId == filter.CustomerId, filter.CustomerId is not null)
            .Where(x => x.ServiceTask == filter.ServiceTask, filter.ServiceTask is not null)
            .Where(x => x.IsDeserved == filter.IsDeserved, filter.IsDeserved is not null)
            .Where(x => x.IsBilled == filter.IsBilled, filter.IsBilled is not null)
            .Where(x => x.CreatedAt >= todayrange.Start && x.CreatedAt < todayrange.End.AddDays(1), filter.ListView == ServiceLogListView.TODAY);

    }
}
