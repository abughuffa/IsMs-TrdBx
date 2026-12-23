using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.Common;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Analysis;
using CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Queries;

/// <summary>Report filters shared by the view and export queries.</summary>
public abstract class UnitsVsWialonReportFilter
{
    /// <summary>Parent customer group; matches the parent itself and its children.</summary>
    public int? ParentCustomerId { get; set; }
    public ReportStatus? Status { get; set; }
    public UnitsVsWialonIssue? Issue { get; set; }
}

/// <summary>
/// Reads Wialon (three bulk read-only calls: units, user accounts, unit group members), loads the local tracking
/// units and customers, matches them and runs the analyzer.
/// Scope: active local units, local units that are not active but active on Wialon, and Wialon units with no local unit.
/// </summary>
public static class UnitsVsWialonReportLoader
{
    /// <summary>Wialon rejects item names shorter than this, so the Wialon sync skips them (WialonTaskExecutor).</summary>
    private const int MinNameLength = 4;

    public static async Task<UnitsVsWialonReportDto> LoadAsync(IApplicationDbContext context, IWialonService wialon,
        UnitsVsWialonReportFilter filter, DateTime now, CancellationToken ct)
    {
        // Wialon
        var wialonUnits = await wialon.ListUnitsAsync(ct);
        var userAccounts = await wialon.ListUserAccountsAsync(ct);
        var groupMembers = await wialon.ListUnitGroupMembersAsync(ct);

        var groupsOfUnit = new Dictionary<long, HashSet<long>>();
        foreach (var (groupId, members) in groupMembers)
            foreach (var unitId in members)
                (groupsOfUnit.TryGetValue(unitId, out var set) ? set : groupsOfUnit[unitId] = []).Add(groupId);

        var wialonById = wialonUnits.GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First());
        var wialonBySerial = wialonUnits
            .Where(u => !string.IsNullOrWhiteSpace(u.UniqueId))
            .GroupBy(u => u.UniqueId!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // Local
        var customers = await context.Customers.AsNoTracking()
            .Select(c => new { c.Id, c.ParentId, c.Name, c.WUserId, c.WUnitGroupId })
            .ToDictionaryAsync(c => c.Id, ct);
        var units = await context.TrackingUnits.AsNoTracking()
            .Select(t => new
            {
                t.Id, t.SNo, t.UnitName, t.UStatus, t.WUnitId, t.CustomerId,
                SimCardNo = t.SimCard != null ? t.SimCard.SimCardNo : null,
                AssetCode = t.TrackedAsset != null ? t.TrackedAsset.TrackedAssetCode : null,
                AssetNo = t.TrackedAsset != null ? t.TrackedAsset.TrackedAssetNo : null
            })
            .ToListAsync(ct);

        int RootOf(int customerId) =>
            customers.TryGetValue(customerId, out var c) && c.ParentId is int parent ? parent : customerId;
        string NameOf(int customerId) => customers.TryGetValue(customerId, out var c) ? c.Name : $"#{customerId}";
        string GroupOwner(long groupId) =>
            customers.Values.FirstOrDefault(c => c.WUnitGroupId == groupId)?.Name ?? $"group {groupId}";

        // Account id -> parent customer, to place Wialon-only units
        var parentByAccount = customers.Values
            .Where(c => c.ParentId is null && c.WUserId is int)
            .Select(c => (Customer: c, Account: userAccounts.TryGetValue(c.WUserId!.Value, out var a) ? a : (long?)null))
            .Where(x => x.Account is long)
            .GroupBy(x => x.Account!.Value)
            .ToDictionary(g => g.Key, g => (g.First().Customer.Id, g.First().Customer.Name));

        WialonUnitSide ToSide(WialonUnitInfo u) => new()
        {
            Id = u.Id,
            Name = u.Name,
            UniqueId = u.UniqueId,
            Phone = u.Phone,
            IsActive = u.IsActive,
            AccountId = u.AccountId,
            GroupIds = groupsOfUnit.TryGetValue(u.Id, out var g) ? g : new HashSet<long>()
        };

        var sources = new List<UnitsVsWialonSource>();
        var matchedWialonIds = new HashSet<long>();
        foreach (var unit in units)
        {
            WialonUnitInfo? found = null;
            var match = UnitMatch.None;
            if (unit.WUnitId is int wid && wialonById.TryGetValue(wid, out var byId))
            {
                found = byId;
                match = UnitMatch.WialonId;
            }
            else if (wialonBySerial.TryGetValue(unit.SNo.Trim(), out var bySerial))
            {
                found = bySerial;
                match = UnitMatch.SerialNumber;
            }
            if (found is not null) matchedWialonIds.Add(found.Id);

            var isActive = unit.UStatus is UStatus.InstalledActiveGprs or UStatus.InstalledActiveHosting or UStatus.InstalledActive;
            if (!isActive && found is not { IsActive: true }) continue; // out of scope
            if (unit.CustomerId is not int customerId) continue;           // an active unit always has a customer

            var owner = customers.GetValueOrDefault(customerId);
            var rootId = RootOf(customerId);
            var root = customers.GetValueOrDefault(rootId);
            var rootUser = root?.WUserId;

            var wanted = new List<WialonGroupRef>();
            if (root?.WUnitGroupId is int mainGroup) wanted.Add(new WialonGroupRef(mainGroup, root.Name));
            if (owner?.ParentId is not null && owner.WUnitGroupId is int subGroup) wanted.Add(new WialonGroupRef(subGroup, owner.Name));
            var forbidden = customers.Values
                .Where(c => c.ParentId == rootId && c.Id != customerId && c.WUnitGroupId is int)
                .Select(c => new WialonGroupRef(c.WUnitGroupId!.Value, c.Name))
                .Where(g => wanted.All(w => w.Id != g.Id))
                .DistinctBy(g => g.Id)
                .ToList();

            sources.Add(new UnitsVsWialonSource
            {
                Local = new LocalUnitSide
                {
                    UnitId = unit.Id,
                    SNo = unit.SNo,
                    UnitName = unit.UnitName,
                    ExpectedName = new[] { unit.UnitName, unit.AssetCode, unit.AssetNo }
                        .Select(n => n?.Trim())
                        .FirstOrDefault(n => n is { Length: >= MinNameLength }),
                    Status = unit.UStatus,
                    WUnitId = unit.WUnitId,
                    SimCardNo = unit.SimCardNo?.Trim(),
                    CustomerId = customerId,
                    CustomerName = NameOf(customerId),
                    ParentId = rootId,
                    ParentName = NameOf(rootId),
                    RootWUserId = rootUser,
                    ExpectedAccountId = rootUser is int u && userAccounts.TryGetValue(u, out var account) ? account : null,
                    WantedGroups = wanted,
                    ForbiddenGroups = forbidden
                },
                Wialon = found is null ? null : ToSide(found),
                Match = match
            });
        }

        foreach (var orphan in wialonUnits.Where(u => !matchedWialonIds.Contains(u.Id)).DistinctBy(u => u.Id))
        {
            sources.Add(new UnitsVsWialonSource
            {
                Wialon = ToSide(orphan),
                Match = UnitMatch.None,
                WialonOnlyParent = parentByAccount.TryGetValue(orphan.AccountId, out var p) ? p : null
            });
        }

        IEnumerable<UnitsVsWialonRowDto> rows = sources.Select(UnitsVsWialonAnalyzer.Analyze);
        if (filter.ParentCustomerId is int parentFilter) rows = rows.Where(r => r.ParentId == parentFilter);
        if (filter.Status is { } status) rows = rows.Where(r => r.Status == status);
        if (filter.Issue is { } issue) rows = rows.Where(r => r.Issues.Contains(issue));

        return new UnitsVsWialonReportDto
        {
            Today = DateOnly.FromDateTime(now),
            ReadAt = now,
            WialonUnitsRead = wialonById.Count,
            Rows = rows
                .OrderBy(r => r.Parent, StringComparer.Ordinal)
                .ThenBy(r => r.Customer ?? string.Empty, StringComparer.Ordinal)
                .ThenByDescending(r => r.Status)
                .ThenBy(r => r.SNo ?? r.WialonUniqueId ?? string.Empty, StringComparer.Ordinal)
                .ToList()
        };
    }
}
