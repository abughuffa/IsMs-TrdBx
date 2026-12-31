namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;

/// <summary>A report row that belongs to a customer and its parent group.</summary>
public interface ICustomerRow
{
    /// <summary>The customer's parent, or the customer itself when it has none.</summary>
    int ParentId { get; }
    string Parent { get; }
    int CustomerId { get; }
    /// <summary>The customer's own name, without the parent.</summary>
    string CustomerName { get; }
}

/// <summary>The customer filter of a report: a parent stands for its whole group, a child for itself.</summary>
public static class CustomerFilter
{
    public static bool Matches(int? selectedId, int customerId, int parentId) =>
        selectedId is not int id || customerId == id || parentId == id;

    public static bool Matches(int? selectedId, ICustomerRow row) => Matches(selectedId, row.CustomerId, row.ParentId);

    /// <summary>The parents and children found in the rows, by id; children read "Parent - Child".</summary>
    public static Dictionary<int, string> Options(IEnumerable<ICustomerRow> rows)
    {
        var options = new Dictionary<int, string>();
        foreach (var row in rows)
        {
            options.TryAdd(row.ParentId, row.Parent);
            if (row.CustomerId != row.ParentId) options.TryAdd(row.CustomerId, $"{row.Parent} - {row.CustomerName}");
        }
        return options;
    }
}
