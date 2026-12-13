using CleanArchitecture.Blazor.Domain.Entities;

namespace CleanArchitecture.Blazor.Application.Features.WialonTasks.Specifications;
#nullable disable warnings
/// <summary>
/// Specification class for advanced filtering of WialonTasks.
/// </summary>
public class WialonTaskAdvancedSpecification : Specification<WialonTask>
{
    public WialonTaskAdvancedSpecification(WialonTaskAdvancedFilter filter)
    {


        Query.Where(q => q.Description != null)
             .Where(filter.Keyword, !string.IsNullOrEmpty(filter.Keyword))
             .Where(q => q.ServiceLogId == filter.ServiceLogId, (filter.ServiceLogId != 0 && filter.ServiceLogId is not null))
             .Where(q => q.TrackingUnitId == filter.TrackingUnitId, (filter.TrackingUnitId != 0 && filter.TrackingUnitId is not null));
            // .Where(q => q.TrackingUnitId == filter.TrackingUnitId, !(filter.TrackingUnitId.Equals(0) || filter.TrackingUnitId.Equals(null)));

    }
}
