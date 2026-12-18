using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Services;

/// <summary>
/// Applies the pending <see cref="WialonTask"/> rows to the Wialon server through <see cref="IWialonService"/>
/// and records the result on the tracking unit (WUnitId, IsOnWialon, WStatus).
/// </summary>
/// <remarks>
/// <para>How the local data maps to Wialon:</para>
/// <list type="bullet">
/// <item>unit unique id (uid) = <see cref="TrackingUnit.SNo"/>, device type (hw) = <see cref="TrackingUnitModel.WhwTypeId"/></item>
/// <item>unit phone = the installed <see cref="SimCard.SimCardNo"/>, unit name = the tracked asset code</item>
/// <item>creator / account = the Wialon user of the customer's parent (or of the customer when it has no parent)</item>
/// <item>unit groups (Advanced plan) = the parent's main group and the owner's sub group (<see cref="Customer.WUnitGroupId"/>)</item>
/// <item>only InstalledActive, InstalledActiveGprs and InstalledActiveHosting units are kept on Wialon</item>
/// </list>
/// Tasks of one service log run in this order: removals, then the hand-over of a replaced unit's
/// Wialon object to its replacement, then create/check/update, then activate/deactivate.
/// </remarks>
public sealed class WialonTaskExecutor : IWialonTaskExecutor
{
    private const int MinNameLength = 4; // Wialon rejects shorter item names

    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;
    private readonly IWialonAccessRightsService _accessRights;
    private readonly ILogger<WialonTaskExecutor> _logger;

    public WialonTaskExecutor(
        IApplicationDbContextFactory dbContextFactory,
        IWialonService wialon,
        IWialonAccessRightsService accessRights,
        ILogger<WialonTaskExecutor> logger)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
        _accessRights = accessRights;
        _logger = logger;
    }

    // =====================================================================
    //  Entry points
    // =====================================================================

    public async Task<WialonSyncReport> ExecuteServiceLogTasksAsync(int serviceLogId, CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.Now);

        var unitIds = await context.WialonTasks
            .Where(t => t.ServiceLogId == serviceLogId && !t.IsExecuted)
            .Select(t => t.TrackingUnitId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (unitIds.Count == 0)
            return WialonSyncReport.Nothing;

        // Older pending tasks of the same units go first, so Wialon gets the changes in order.
        var tasks = await TasksWithUnits(context)
            .Where(t => !t.IsExecuted
                        && unitIds.Contains(t.TrackingUnitId)
                        && t.ServiceLogId <= serviceLogId
                        && t.ExcDate <= today)
            .ToListAsync(cancellationToken);

        return await RunAsync(context, Order(tasks), cancellationToken);
    }

    public async Task<WialonSyncReport> ExecuteTaskAsync(int wialonTaskId, CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var task = await TasksWithUnits(context).FirstOrDefaultAsync(t => t.Id == wialonTaskId, cancellationToken);
        if (task is null)
            return new WialonSyncReport(0, 0, [$"Wialon task {wialonTaskId} was not found."]);
        if (task.IsExecuted)
            return WialonSyncReport.Nothing;

        return await RunAsync(context, [task], cancellationToken);
    }

    // =====================================================================
    //  Run loop
    // =====================================================================

    private async Task<WialonSyncReport> RunAsync(IApplicationDbContext context, IReadOnlyList<WialonTask> tasks, CancellationToken ct)
    {
        var accountCache = new Dictionary<long, long?>();
        var executed = 0;

        foreach (var task in tasks)
        {
            try
            {
                await ExecuteAsync(context, task, accountCache, ct);

                // Before execution ExcDate is the date the task may run from; once done it is the
                // date it actually ran.
                task.IsExecuted = true;
                task.ExcDate = DateOnly.FromDateTime(DateTime.Now);
                task.AddDomainEvent(new WialonTaskUpdatedEvent(task));
                await context.SaveChangesAsync(ct);
                executed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Wialon task {TaskId} ({Action}) for tracking unit {UnitId} failed",
                    task.Id, task.WialonAPIAction, task.TrackingUnitId);

                // Keep what already happened on Wialon (for example the id of a unit that was just
                // created), so running the task again does not repeat it. The task stays pending.
                await TrySaveAsync(context, ct);

                // Later tasks depend on this one (activation needs the unit to exist, etc.): stop here.
                return new WialonSyncReport(executed, tasks.Count - executed,
                    [$"{task.Description} — {ex.Message}"]);
            }
        }

        return new WialonSyncReport(executed, 0, Array.Empty<string>());
    }

    private async Task TrySaveAsync(IApplicationDbContext context, CancellationToken ct)
    {
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not save the tracking unit after a failed Wialon task");
        }
    }

    private async Task ExecuteAsync(IApplicationDbContext context, WialonTask task, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        var unit = task.TrackingUnit
            ?? throw new InvalidOperationException($"Tracking unit {task.TrackingUnitId} was not found.");

        switch (task.WialonAPIAction)
        {
            case WialonAPIAction.AddToWialon:
                await AddAsync(context, unit, accountCache, ct);
                break;

            case WialonAPIAction.CheckOnWialon:
            case WialonAPIAction.UpdateOnWialon:
                if (IsReplacedUnitHandOver(task))
                    await HandOverToReplacementAsync(context, task, accountCache, ct);
                else
                    await CheckAsync(context, unit, accountCache, ct);
                break;

            case WialonAPIAction.ActivateOnWialon:
            case WialonAPIAction.DeactivateOnWialon:
            {
                var active = task.WialonAPIAction == WialonAPIAction.ActivateOnWialon;
                var wunit = await RequireAsync(context, unit, accountCache, ct);
                if (wunit.IsActive != active)
                    await _wialon.SetUnitActiveAsync(wunit.Id, active, ct);
                unit.WStatus = active ? WStatus.Active : WStatus.Inactive;
                break;
            }

            case WialonAPIAction.UpdateUnitPhoneOnWialon:
                await UpdatePhoneAsync(context, unit, accountCache, ct);
                break;

            case WialonAPIAction.SwitchSubUnitGroupOnWialon:
                await SwitchSubGroupAsync(context, unit, ct);
                break;

            case WialonAPIAction.RemoveFromWialon:
            {
                var wunit = await ResolveAsync(unit, ct);
                if (wunit is not null)
                    await _wialon.DeleteItem(checked((int)wunit.Id), ct);
                MarkNotOnWialon(unit);
                break;
            }

            default:
                throw new InvalidOperationException($"Wialon task {task.Id} has no action to execute.");
        }

        unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
    }

    // =====================================================================
    //  Actions
    // =====================================================================

    /// <summary>Creates the unit on Wialon, or adopts an existing one with the same unique id, then syncs it.</summary>
    private async Task<WialonUnitInfo> AddAsync(IApplicationDbContext context, TrackingUnit unit, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        var wunit = await ResolveAsync(unit, ct);

        if (wunit is null)
        {
            var creatorId = CreatorOf(unit)
                ?? throw new InvalidOperationException(
                    $"Customer of unit {unit.SNo} has no Wialon user id (WUserId), so the unit cannot be created on Wialon.");

            var hwTypeId = unit.TrackingUnitModel?.WhwTypeId ?? 0;
            if (hwTypeId <= 0)
                throw new InvalidOperationException(
                    $"Model of unit {unit.SNo} has no Wialon device type (WhwTypeId).");

            var name = NameOf(unit) ?? $"Unit {unit.SNo}";
            var newId = await _wialon.CreateUnitAsync(creatorId, name, hwTypeId, ct);

            // Save the id at once: if a later step fails, retrying must not create a second unit.
            unit.WUnitId = checked((int)newId);
            unit.IsOnWialon = true;
            unit.WStatus = WStatus.Active; // Wialon creates units activated
            await context.SaveChangesAsync(ct);

            wunit = await _wialon.GetUnitByIdAsync(newId, ct)
                    ?? new WialonUnitInfo { Id = newId, Name = name, HwTypeId = hwTypeId, IsActive = true };
        }

        await SyncAsync(context, unit, wunit, accountCache, ct);
        return wunit;
    }

    /// <summary>
    /// Brings Wialon in line with the local unit. An installed unit missing on Wialon is created;
    /// a unit that is not installed and missing on Wialon is just marked as not on Wialon.
    /// </summary>
    private async Task CheckAsync(IApplicationDbContext context, TrackingUnit unit, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        var wunit = await ResolveAsync(unit, ct);

        if (wunit is not null)
            await SyncAsync(context, unit, wunit, accountCache, ct);
        else if (BelongsOnWialon(unit))
            await AddAsync(context, unit, accountCache, ct);
        else
            MarkNotOnWialon(unit);
    }

    /// <summary>The unit's Wialon object; an installed unit missing on Wialon is created first.</summary>
    private async Task<WialonUnitInfo> RequireAsync(IApplicationDbContext context, TrackingUnit unit, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        var wunit = await ResolveAsync(unit, ct);
        if (wunit is not null) return wunit;

        if (BelongsOnWialon(unit))
            return await AddAsync(context, unit, accountCache, ct);

        throw new InvalidOperationException($"Unit {unit.SNo} was not found on Wialon.");
    }

    /// <summary>
    /// Replace: the replaced unit's Wialon object (with its history) is kept and given the
    /// device, phone and name of the new unit. The new unit's own Wialon object, if it had one,
    /// was deleted by its RemoveFromWialon task, which runs first.
    /// </summary>
    private async Task HandOverToReplacementAsync(IApplicationDbContext context, WialonTask task, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        var replaced = task.TrackingUnit!;

        var selected = await UnitsForSync(context)
            .Where(u => u.Id != replaced.Id
                        && context.WialonTasks.Any(t => t.ServiceLogId == task.ServiceLogId && t.TrackingUnitId == u.Id))
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException(
                $"The replacement unit of service log {task.ServiceLogId} was not found.");

        var wunit = await ResolveAsync(replaced, ct);
        MarkNotOnWialon(replaced);

        if (wunit is null)
        {
            // Nothing to hand over; the replacement unit's own Check task creates it if needed.
            _logger.LogInformation("Replaced unit {SNo} was not found on Wialon; nothing to hand over", replaced.SNo);
            return;
        }

        selected.WUnitId = checked((int)wunit.Id);
        selected.IsOnWialon = true;
        selected.WStatus = wunit.IsActive ? WStatus.Active : WStatus.Inactive;

        await SyncAsync(context, selected, wunit, accountCache, ct);
        selected.AddDomainEvent(new TrackingUnitUpdatedEvent(selected));
    }

    /// <summary>
    /// Install / replace SIM: writes the installed SIM card's number to the Wialon unit. An
    /// installed unit missing on Wialon is created (which also sets the phone).
    /// </summary>
    private async Task UpdatePhoneAsync(IApplicationDbContext context, TrackingUnit unit, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        var wunit = await ResolveAsync(unit, ct);
        if (wunit is null)
        {
            if (BelongsOnWialon(unit)) await AddAsync(context, unit, accountCache, ct);
            else MarkNotOnWialon(unit);
            return;
        }

        var phone = unit.SimCard?.SimCardNo;
        if (!string.IsNullOrWhiteSpace(phone) && !SamePhone(phone, wunit.Phone))
            await _wialon.UpdateUnitPhoneNumber(checked((int)wunit.Id), phone.Trim(), ct);

        unit.WUnitId = checked((int)wunit.Id);
        unit.IsOnWialon = true;
        unit.WStatus = wunit.IsActive ? WStatus.Active : WStatus.Inactive;
    }

    /// <summary>
    /// Reassign owner: moves the Wialon unit into the new owner's sub group, out of the other
    /// sub groups of the same parent, and gives the unit's access rights to the new owner only.
    /// Runs only when the unit exists on Wialon; otherwise the owner change stays local.
    /// </summary>
    private async Task SwitchSubGroupAsync(IApplicationDbContext context, TrackingUnit unit, CancellationToken ct)
    {
        var wunit = await ResolveAsync(unit, ct);
        if (wunit is null)
        {
            _logger.LogInformation("Unit {SNo} was not found on Wialon; owner changed locally only", unit.SNo);
            MarkNotOnWialon(unit);
            return;
        }

        await SyncGroupsAsync(context, unit, wunit.Id, ct);

        var accessErrors = await _accessRights.ApplyUnitAsync(context, unit, wunit.Id, ct);
        if (accessErrors.Count > 0)
            _logger.LogWarning("Access rights of unit {SNo} were not fully set: {Errors}", unit.SNo, string.Join("; ", accessErrors));

        unit.WUnitId = checked((int)wunit.Id);
        unit.IsOnWialon = true;
        unit.WStatus = wunit.IsActive ? WStatus.Active : WStatus.Inactive;
    }

    private static void MarkNotOnWialon(TrackingUnit unit)
    {
        unit.IsOnWialon = false;
        unit.WUnitId = null;
        unit.WStatus = null;
    }

    // =====================================================================
    //  Sync of one unit
    // =====================================================================

    /// <summary>
    /// Finds the unit on Wialon: by the stored WUnitId, else by its unique id (SNo).
    /// Updates WUnitId to what was found.
    /// </summary>
    private async Task<WialonUnitInfo?> ResolveAsync(TrackingUnit unit, CancellationToken ct)
    {
        if (unit.WUnitId is int id && id > 0)
        {
            var byId = await _wialon.GetUnitByIdAsync(id, ct);
            if (byId is not null) return byId;
        }

        var byUid = await _wialon.FindUnitByUniqueIdAsync(unit.SNo, ct);
        unit.WUnitId = byUid is null ? null : checked((int)byUid.Id);
        return byUid;
    }

    /// <summary>Writes the local device, phone, name, account and group to the Wialon unit when they differ.</summary>
    private async Task SyncAsync(IApplicationDbContext context, TrackingUnit unit, WialonUnitInfo wunit, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        var itemId = checked((int)wunit.Id);

        // Device type + unique id
        var hwTypeId = unit.TrackingUnitModel?.WhwTypeId ?? 0;
        if (hwTypeId <= 0) hwTypeId = (int)wunit.HwTypeId;
        if (!SameText(wunit.UniqueId, unit.SNo) || (hwTypeId > 0 && wunit.HwTypeId != hwTypeId))
            await _wialon.UpdateUnitDeviceTypeUniqueId(itemId, hwTypeId, unit.SNo, ct);

        // Phone number of the installed SIM card
        var phone = unit.SimCard?.SimCardNo;
        if (!string.IsNullOrWhiteSpace(phone) && !SamePhone(phone, wunit.Phone))
            await _wialon.UpdateUnitPhoneNumber(itemId, phone.Trim(), ct);

        if (BelongsOnWialon(unit))
        {
            var name = NameOf(unit);
            if (name is not null && !SameText(name, wunit.Name))
                await _wialon.UpdateItemNameAsync(wunit.Id, name, ct);

            await SyncAccountAsync(unit, wunit, accountCache, ct);
            await SyncGroupsAsync(context, unit, wunit.Id, ct);

            // BLogic AccessRights: parent and owner rights on the unit. Errors are logged, not
            // thrown, so a misconfigured preset never blocks activation or other unit tasks.
            var accessErrors = await _accessRights.ApplyUnitAsync(context, unit, wunit.Id, ct);
            if (accessErrors.Count > 0)
                _logger.LogWarning("Access rights of unit {SNo} were not fully set: {Errors}", unit.SNo, string.Join("; ", accessErrors));
        }

        unit.WUnitId = itemId;
        unit.IsOnWialon = true;
        unit.WStatus = wunit.IsActive ? WStatus.Active : WStatus.Inactive;
    }

    /// <summary>Moves the unit to the customer's account when it belongs to another one (e.g. after a transfer).</summary>
    private async Task SyncAccountAsync(TrackingUnit unit, WialonUnitInfo wunit, Dictionary<long, long?> accountCache, CancellationToken ct)
    {
        if (CreatorOf(unit) is not long userId || wunit.AccountId <= 0) return;

        if (!accountCache.TryGetValue(userId, out var accountId))
        {
            accountId = await _wialon.GetUserAccountIdAsync(userId, ct);
            accountCache[userId] = accountId;
        }

        if (accountId is long target && target != wunit.AccountId)
        {
            _logger.LogInformation("Moving Wialon unit {UnitId} from account {From} to account {To}",
                wunit.Id, wunit.AccountId, target);
            await _wialon.ChangeAccountAsync(wunit.Id, target, ct);
            wunit.AccountId = target;
        }
    }

    /// <summary>
    /// BLogic CustomersVsAccounts: a unit of an Advanced customer is in the parent's main group
    /// (e.g. AucGr) and in its owner's sub group (e.g. Auc.ConGr), and in no other sub group of
    /// that parent, so a child user who no longer owns it stops seeing it. A Basic customer has
    /// no groups. Wialon replaces a group's member list, so the other members are kept.
    /// </summary>
    private async Task SyncGroupsAsync(IApplicationDbContext context, TrackingUnit unit, long wialonUnitId, CancellationToken ct)
    {
        var owner = unit.Customer;
        if (owner is null) return;

        var root = owner.Parent ?? owner;

        var wanted = new HashSet<long>();
        if (root.WUnitGroupId is int mainGroup) wanted.Add(mainGroup);
        if (owner.ParentId is not null && owner.WUnitGroupId is int subGroup) wanted.Add(subGroup);

        var otherSubGroups = await context.Customers
            .Where(c => c.ParentId == root.Id && c.Id != owner.Id && c.WUnitGroupId != null)
            .Select(c => (long)c.WUnitGroupId!.Value)
            .ToListAsync(ct);

        foreach (var groupId in wanted)
        {
            var members = await _wialon.GetUnitGroupUnitsAsync(groupId, ct);
            if (!members.Contains(wialonUnitId))
                await _wialon.SetUnitGroupUnitsAsync(groupId, members.Append(wialonUnitId), ct);
        }

        foreach (var groupId in otherSubGroups.Where(g => !wanted.Contains(g)).Distinct())
        {
            var members = await _wialon.GetUnitGroupUnitsAsync(groupId, ct);
            if (members.Contains(wialonUnitId))
            {
                _logger.LogInformation("Removing Wialon unit {UnitId} from unit group {GroupId}", wialonUnitId, groupId);
                await _wialon.SetUnitGroupUnitsAsync(groupId, members.Where(m => m != wialonUnitId), ct);
            }
        }
    }

    // =====================================================================
    //  Helpers
    // =====================================================================

    private static IQueryable<TrackingUnit> UnitsForSync(IApplicationDbContext context) =>
        context.TrackingUnits
            .Include(u => u.TrackingUnitModel)
            .Include(u => u.SimCard)
            .Include(u => u.TrackedAsset)
            .Include(u => u.Customer).ThenInclude(c => c!.Parent);

    private static IQueryable<WialonTask> TasksWithUnits(IApplicationDbContext context) =>
        context.WialonTasks
            .Include(t => t.ServiceLog)
            .Include(t => t.TrackingUnit).ThenInclude(u => u!.TrackingUnitModel)
            .Include(t => t.TrackingUnit).ThenInclude(u => u!.SimCard)
            .Include(t => t.TrackingUnit).ThenInclude(u => u!.TrackedAsset)
            .Include(t => t.TrackingUnit).ThenInclude(u => u!.Customer).ThenInclude(c => c!.Parent);

    private static IReadOnlyList<WialonTask> Order(IEnumerable<WialonTask> tasks) =>
        tasks.OrderBy(t => t.ServiceLogId)
             .ThenBy(Priority)
             .ThenBy(t => t.Id)
             .ToList();

    private static int Priority(WialonTask task) => task.WialonAPIAction switch
    {
        WialonAPIAction.RemoveFromWialon => 0,
        _ when IsReplacedUnitHandOver(task) => 1,
        WialonAPIAction.ActivateOnWialon or WialonAPIAction.DeactivateOnWialon => 3,
        _ => 2
    };

    /// <summary>
    /// The Update task a Replace registers for the replaced unit (see SubscriptionServices.ReplacedUnitWialonTask).
    /// After the replace the replaced unit has no tracked asset any more.
    /// </summary>
    private static bool IsReplacedUnitHandOver(WialonTask task) =>
        task.WialonAPIAction == WialonAPIAction.UpdateOnWialon
        && task.ServiceLog?.ServiceTask == ServiceTask.Replace
        && task.TrackingUnit?.TrackedAssetId is null;

    /// <summary>
    /// BLogic LocalStatusVsWialonStatus: only InstalledActive, InstalledActiveGprs and
    /// InstalledActiveHosting units are on Wialon. InstalledInactive and every other status are not.
    /// </summary>
    private static bool BelongsOnWialon(TrackingUnit unit) => unit.UStatus is
        UStatus.InstalledActive or UStatus.InstalledActiveGprs or UStatus.InstalledActiveHosting;

    private static long? CreatorOf(TrackingUnit unit) =>
        unit.Customer?.Parent?.WUserId ?? unit.Customer?.WUserId;

    /// <summary>First candidate long enough for a Wialon name: unit name, asset code, asset number.</summary>
    private static string? NameOf(TrackingUnit unit) =>
        new[] { unit.UnitName, unit.TrackedAsset?.TrackedAssetCode, unit.TrackedAsset?.TrackedAssetNo }
            .Select(n => n?.Trim())
            .FirstOrDefault(n => n is { Length: >= MinNameLength });

    private static bool SameText(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Compares the last 9 digits, so "0912345678" and "+218912345678" count as the same number
    /// and a number stored in another format is not rewritten on every sync.
    /// </summary>
    private static bool SamePhone(string local, string? remote)
    {
        static string Tail(string? s)
        {
            var digits = new string((s ?? string.Empty).Where(char.IsDigit).ToArray());
            return digits.Length > 9 ? digits[^9..] : digits;
        }

        return Tail(local) == Tail(remote);
    }
}
