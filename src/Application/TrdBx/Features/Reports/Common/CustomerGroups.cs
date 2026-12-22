namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>Customer names and parent groups, loaded once per report run.</summary>
public sealed class CustomerGroups
{
    private readonly Dictionary<int, (int? ParentId, string Name)> _customers;

    private CustomerGroups(Dictionary<int, (int? ParentId, string Name)> customers) => _customers = customers;

    public static async Task<CustomerGroups> LoadAsync(IApplicationDbContext context, CancellationToken ct)
    {
        var customers = await context.Customers.AsNoTracking()
            .Select(c => new { c.Id, c.ParentId, c.Name })
            .ToDictionaryAsync(c => c.Id, c => (c.ParentId, c.Name), ct);
        return new CustomerGroups(customers);
    }

    /// <summary>The customer's parent, or the customer itself when it has none.</summary>
    public int GroupOf(int customerId) =>
        _customers.TryGetValue(customerId, out var c) && c.ParentId is int parent ? parent : customerId;

    public string NameOf(int customerId) => _customers.TryGetValue(customerId, out var c) ? c.Name : $"#{customerId}";
}
