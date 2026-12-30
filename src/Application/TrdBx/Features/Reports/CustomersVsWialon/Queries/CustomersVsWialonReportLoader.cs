using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.DTOs;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.CustomersVsWialon.Queries;

/// <summary>Report filters shared by the view and export queries.</summary>
public abstract class CustomersVsWialonReportFilter
{
    /// <summary>Parent customer group; matches the parent itself and its children.</summary>
    public int? ParentCustomerId { get; set; }
    /// <summary>"Both", "Local only" or "Wialon only".</summary>
    public string? Presence { get; set; }
    public ReportStatus? Status { get; set; }
    public CustomersVsWialonIssue? Issue { get; set; }
}

/// <summary>
/// Reads Wialon (three bulk read-only calls: users, resources, unit groups), loads the local customers, matches them
/// and runs the analyzer.
/// Scope: available customers, customers that are not available but still have a Wialon user, and Wialon users with no
/// local customer.
/// </summary>
public static class CustomersVsWialonReportLoader
{
    private const string UserType = "user";
    private const string AccountType = "avl_resource";
    private const string UnitGroupType = "avl_unit_group";

    public static async Task<CustomersVsWialonReportDto> LoadAsync(IApplicationDbContext context, IWialonService wialon,
        CustomersVsWialonReportFilter filter, DateTime now, CancellationToken ct)
    {
        var (sources, usersRead) = await MatchAsync(context, wialon, ct);

        IEnumerable<CustomersVsWialonRowDto> rows = sources.Select(CustomersVsWialonAnalyzer.Analyze);
        if (filter.ParentCustomerId is int parentFilter) rows = rows.Where(r => r.ParentId == parentFilter);
        if (filter.Presence is { } presence) rows = rows.Where(r => r.Presence == presence);
        if (filter.Status is { } status) rows = rows.Where(r => r.Status == status);
        if (filter.Issue is { } issue) rows = rows.Where(r => r.Issues.Contains(issue));

        return new CustomersVsWialonReportDto
        {
            ReadAt = now,
            WialonUsersRead = usersRead,
            Rows = rows
                .OrderBy(r => r.Parent, StringComparer.Ordinal)
                .ThenBy(r => r.CustomerId is null)              // local customers first,
                .ThenBy(r => r.CustomerId != r.ParentId)        // the parent before its children
                .ThenBy(r => r.Customer ?? r.WialonUserName ?? string.Empty, StringComparer.Ordinal)
                .ToList()
        };
    }

    /// <summary>
    /// Pairs the local customers with the Wialon users. A user is found by the stored id, else by user name; a unit
    /// group by the stored id, else by its expected name within the account. An item whose id is stored on a customer
    /// is never matched by name to another one.
    /// </summary>
    public static async Task<(IReadOnlyList<CustomersVsWialonSource> Sources, int WialonUsersRead)> MatchAsync(
        IApplicationDbContext context, IWialonService wialon, CancellationToken ct)
    {
        // Wialon
        var users = (await wialon.ListItemsAsync(UserType, ct)).DistinctBy(u => u.Id).ToDictionary(u => u.Id);
        var accounts = (await wialon.ListItemsAsync(AccountType, ct)).DistinctBy(a => a.Id).ToDictionary(a => a.Id);
        var groups = (await wialon.ListItemsAsync(UnitGroupType, ct)).DistinctBy(g => g.Id).ToDictionary(g => g.Id);

        // Local
        var customers = await context.Customers.AsNoTracking()
            .Select(c => new { c.Id, c.ParentId, c.Name, c.UserName, c.Account, c.BillingPlan, c.IsAvailable, c.WUserId, c.WUnitGroupId })
            .ToListAsync(ct);
        var byId = customers.ToDictionary(c => c.Id);

        // Users first: a child's expected account needs its parent's user. Available customers pick before the others.
        var takenUsers = customers.Where(c => c.WUserId is not null).Select(c => (long)c.WUserId!.Value).ToHashSet();
        var userOf = new Dictionary<int, (WialonItemInfo User, CustomerMatch Match)>();
        foreach (var customer in customers.OrderByDescending(c => c.IsAvailable).ThenBy(c => c.Id))
        {
            if (customer.WUserId is int id && users.TryGetValue(id, out var stored))
                userOf[customer.Id] = (stored, CustomerMatch.WialonId);
            else if (FindFree(users.Values, takenUsers, u => !string.IsNullOrWhiteSpace(customer.UserName) && CustomersVsWialonAnalyzer.SameName(u.Name, customer.UserName)) is { } named)
            {
                userOf[customer.Id] = (named, CustomerMatch.Name);
                takenUsers.Add(named.Id);
            }
        }

        string? AccountName(long accountId) => accounts.TryGetValue(accountId, out var account) ? account.Name : null;
        long? AccountOf(int customerId) =>
            userOf.TryGetValue(customerId, out var found) && found.User.AccountId > 0 ? found.User.AccountId : null;

        var takenGroups = customers.Where(c => c.WUnitGroupId is not null).Select(c => (long)c.WUnitGroupId!.Value).ToHashSet();
        var sources = new List<CustomersVsWialonSource>();
        foreach (var customer in customers.OrderBy(c => c.Id))
        {
            var hasUser = userOf.TryGetValue(customer.Id, out var found);
            if (!customer.IsAvailable && !hasUser) continue; // out of scope

            var root = customer.ParentId is int parentId && byId.TryGetValue(parentId, out var parent) ? parent : customer;
            var local = new LocalCustomerSide
            {
                CustomerId = customer.Id,
                Name = customer.Name,
                ParentId = root.Id,
                ParentName = root.Name,
                UserName = customer.UserName,
                Account = customer.Account,
                BillingPlan = customer.BillingPlan,
                IsAvailable = customer.IsAvailable,
                WUserId = customer.WUserId,
                WUnitGroupId = customer.WUnitGroupId
            };
            var expectedAccount = AccountOf(root.Id);

            WialonItemInfo? group = null;
            var groupMatch = CustomerMatch.None;
            if (hasUser && customer.IsAvailable && local.NeedsGroup)
            {
                if (customer.WUnitGroupId is int groupId && groups.TryGetValue(groupId, out group))
                    groupMatch = CustomerMatch.WialonId;
                else if (expectedAccount is long account
                         && FindFree(groups.Values, takenGroups, g => g.AccountId == account && local.IsGroupName(g.Name)) is { } named)
                {
                    group = named;
                    groupMatch = CustomerMatch.Name;
                    takenGroups.Add(named.Id);
                }
            }

            sources.Add(new CustomersVsWialonSource
            {
                Local = local,
                Wialon = hasUser
                    ? new WialonCustomerSide { User = found.User, AccountName = AccountName(found.User.AccountId), Group = group }
                    : null,
                UserMatch = hasUser ? found.Match : CustomerMatch.None,
                GroupMatch = groupMatch,
                ExpectedAccountId = expectedAccount
            });
        }

        // Account id -> parent customer, to place Wialon-only users
        var parentByAccount = customers
            .Where(c => c.ParentId is null)
            .Select(c => (Customer: c, Account: AccountOf(c.Id)))
            .Where(x => x.Account is not null)
            .GroupBy(x => x.Account!.Value)
            .ToDictionary(g => g.Key, g => (g.First().Customer.Id, g.First().Customer.Name));
        var matched = userOf.Values.Select(u => u.User.Id).ToHashSet();
        sources.AddRange(users.Values.Where(u => !matched.Contains(u.Id)).Select(user => new CustomersVsWialonSource
        {
            Wialon = new WialonCustomerSide { User = user, AccountName = AccountName(user.AccountId) },
            WialonOnlyParent = parentByAccount.TryGetValue(user.AccountId, out var p) ? p : null,
            UserMatch = CustomerMatch.None,
            GroupMatch = CustomerMatch.None
        }));

        return (sources, users.Count);
    }

    private static WialonItemInfo? FindFree(IEnumerable<WialonItemInfo> items, IReadOnlySet<long> taken, Func<WialonItemInfo, bool> matches) =>
        items.FirstOrDefault(i => !taken.Contains(i.Id) && matches(i));
}
