using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Features.Customers.Specifications;
#nullable disable warnings
/// <summary>
/// Specification class for filtering Ccs by their ID.
/// </summary>
public class AvaliableParentsSpecification : Specification<Customer>
{
    public AvaliableParentsSpecification()
    {
        Query.Where(q => (q.BillingPlan == BillingPlan.Advanced && q.ParentId == null && q.IsAvailable == true));
    }

}