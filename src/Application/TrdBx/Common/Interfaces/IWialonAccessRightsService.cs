using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

/// <summary>
/// Wialon access rights (BLogic AccessRights / AccessRightsPresets): the presets and rules kept in
/// the local database, and applying them to customers' Wialon users and units.
/// </summary>
public interface IWialonAccessRightsService
{
    Task<WialonAccessSetup> GetSetupAsync(CancellationToken cancellationToken = default);

    Task<Result<int>> SavePresetAsync(WialonAccessPresetDto preset, CancellationToken cancellationToken = default);

    Task<Result> DeletePresetAsync(int presetId, CancellationToken cancellationToken = default);

    Task<Result> SetRulePresetAsync(int ruleId, int? presetId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the access mask a Wialon user has on a Wialon item, both found by name, e.g. what
    /// "Auc.Con" has on the account "AucCo" (to fill a preset without knowing the numbers).
    /// </summary>
    Task<Result<long>> ImportMaskAsync(WialonItemKind kind, string userName, string itemName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies the rules to a customer's whole family: the parent, all its children and all their
    /// units that are on Wialon.
    /// </summary>
    Task<Result> ApplyCustomerFamilyAsync(int customerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies the unit rules to one unit (customer and its parent must be loaded), removes the
    /// access of every other customer's user, then reads the rights back to check them. Users that
    /// are not customers are left alone. Returns the errors; never throws for Wialon errors.
    /// </summary>
    Task<IReadOnlyList<string>> ApplyUnitAsync(IApplicationDbContext context, TrackingUnit unit, long wialonUnitId, CancellationToken cancellationToken = default);
}

public sealed class WialonAccessPresetDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public WialonItemKind ItemKind { get; set; } = WialonItemKind.Unit;
    public long? AccessMask { get; set; }
    public string? Description { get; set; }
    public int UsedByRules { get; set; }
}

public sealed class WialonAccessRuleDto
{
    public int Id { get; set; }
    public BillingPlan BillingPlan { get; set; }
    public WialonAccessHolder Holder { get; set; }
    public WialonAccessTarget Target { get; set; }
    public WialonItemKind ItemKind { get; set; }
    public int? PresetId { get; set; }
}

public sealed class WialonAccessSetup
{
    public IReadOnlyList<WialonAccessPresetDto> Presets { get; init; } = [];
    public IReadOnlyList<WialonAccessRuleDto> Rules { get; init; } = [];
    public string SharedReportsResourceName { get; init; } = string.Empty;
}

public static class WialonAccess
{
    /// <summary>The kind of Wialon item a rule target is.</summary>
    public static WialonItemKind KindOf(WialonAccessTarget target) => target switch
    {
        WialonAccessTarget.Account or WialonAccessTarget.SharedReportsResource => WialonItemKind.Resource,
        WialonAccessTarget.SubUsers => WialonItemKind.User,
        WialonAccessTarget.AllUnitGroups or WialonAccessTarget.OwnUnitGroup => WialonItemKind.UnitGroup,
        WialonAccessTarget.Units => WialonItemKind.Unit,
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null)
    };

    /// <summary>Wialon "itemsType" of a kind, for searching items by name.</summary>
    public static string WialonType(WialonItemKind kind) => kind switch
    {
        WialonItemKind.Resource => "avl_resource",
        WialonItemKind.User => "user",
        WialonItemKind.Unit => "avl_unit",
        WialonItemKind.UnitGroup => "avl_unit_group",
        WialonItemKind.Route => "avl_route",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    // Rights lists (names and order) from BLogic/AccessRightPresetMaskSet; bit values from the
    // Wialon SDK "Items access rights check" page (core/check_items_billing, access flags tables).

    /// <summary>Standard access rights, common to every item type.</summary>
    public static readonly IReadOnlyList<(long Flag, string Name)> StandardRights =
    [
        (0x1, "View object and its basic properties"),
        (0x2, "View detailed object properties"),
        (0x4, "Manage access to this object"),
        (0x8, "Delete object"),
        (0x10, "Rename object"),
        (0x20, "View custom fields"),
        (0x40, "Manage custom fields"),
        (0x1000, "View admin fields"),
        (0x2000, "Manage admin fields"),
        (0x80, "Edit not mentioned properties"),
        (0x100, "Change icon"),
        (0x200, "Request reports and messages"),
        (0x400, "Edit ACL-propagated objects"),
        (0x800, "Manage object log"),
        (0x4000, "View and download files"),
        (0x8000, "Upload and delete files"),
    ];

    private static readonly IReadOnlyList<(long Flag, string Name)> ResourceRights =
    [
        (0x1000000, "View geofences"),
        (0x2000000, "Create, edit, and delete geofences"),
        (0x4000000, "View jobs"),
        (0x8000000, "Create, edit, and delete jobs"),
        (0x100000, "View notifications"),
        (0x200000, "Create, edit, and delete notifications"),
        (0x40000000, "View drivers"),
        (0x80000000, "Create, edit, and delete drivers"),
        (0x800000000, "View passengers"),
        (0x1000000000, "Create, edit, and delete passengers"),
        (0x100000000000, "View trailers"),
        (0x200000000000, "Create, edit, and delete trailers"),
        (0x10000000, "View report templates"),
        (0x20000000, "Create, edit, and delete report templates"),
        (0x100000000, "Manage account"),
        (0x200000000, "View orders"),
        (0x400000000, "Create, edit, and delete orders"),
    ];

    private static readonly IReadOnlyList<(long Flag, string Name)> UserRights =
    [
        (0x100000, "Manage user's access rights"),
        (0x200000, "Act on behalf of this user (create objects, log in, etc.)"),
        (0x400000, "Change user's general properties"),
    ];

    // Wialon has one table for units and unit groups.
    private static readonly IReadOnlyList<(long Flag, string Name)> UnitRights =
    [
        (0x4000000, "View connectivity settings (device type, unique ID, phone, access password, message validity filtering, speed parameter)"),
        (0x100000, "Edit connectivity settings (device type, unique ID, phone, access password, message validity filtering, speed parameter)"),
        (0x200000, "Create, edit, and delete sensors"),
        (0x400000, "Edit counters"),
        (0x800000, "Delete messages"),
        (0x1000000, "Send commands"),
        (0x2000000, "Manage events"),
        (0x10000000, "View service intervals"),
        (0x20000000, "Create, edit, and delete service intervals"),
        (0x40000000, "Import messages"),
        (0x80000000, "Export messages"),
        (0x400000000, "View commands"),
        (0x800000000, "Create, edit, and delete commands"),
        (0x4000000000, "Edit trip, driving and health check settings"),
        (0x8000000000, "Use unit in jobs, notifications, routes, retranslators"),
    ];

    private static readonly IReadOnlyList<(long Flag, string Name)> RouteRights =
    [
        (0x100000, "Edit route properties"),
    ];

    /// <summary>Special access rights of an item type.</summary>
    public static IReadOnlyList<(long Flag, string Name)> SpecialRights(WialonItemKind kind) => kind switch
    {
        WialonItemKind.Resource => ResourceRights,
        WialonItemKind.User => UserRights,
        WialonItemKind.Unit or WialonItemKind.UnitGroup => UnitRights,
        WialonItemKind.Route => RouteRights,
        _ => []
    };

    /// <summary>All the rights listed for an item type (standard + special).</summary>
    public static long ListedRightsMask(WialonItemKind kind) =>
        StandardRights.Concat(SpecialRights(kind)).Aggregate(0L, (mask, r) => mask | r.Flag);

    /// <summary>Wialon "Sets all possible access flags to an item".</summary>
    public const long AllRights = 0xFFFFFFFFFFFFFFF;
}
