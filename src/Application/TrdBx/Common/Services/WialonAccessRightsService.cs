using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Services;

/// <inheritdoc cref="IWialonAccessRightsService" />
public sealed class WialonAccessRightsService : IWialonAccessRightsService
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;
    private readonly ILogger<WialonAccessRightsService> _logger;

    public WialonAccessRightsService(
        IApplicationDbContextFactory dbContextFactory,
        IWialonService wialon,
        ILogger<WialonAccessRightsService> logger)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
        _logger = logger;
    }

    // =====================================================================
    //  Presets and rules (Wialon Access Rights page)
    // =====================================================================

    public async Task<WialonAccessSetup> GetSetupAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var rules = await context.WialonAccessRules.AsNoTracking()
            .OrderBy(r => r.BillingPlan).ThenBy(r => r.Holder).ThenBy(r => r.Target)
            .ToListAsync(cancellationToken);

        var presets = await context.WialonAccessPresets.AsNoTracking()
            .OrderBy(p => p.ItemKind).ThenBy(p => p.Name)
            .ToListAsync(cancellationToken);

        return new WialonAccessSetup
        {
            SharedReportsResourceName = _wialon.SharedReportsResourceName,
            Presets = presets.Select(p => new WialonAccessPresetDto
            {
                Id = p.Id,
                Name = p.Name,
                ItemKind = p.ItemKind,
                AccessMask = p.AccessMask,
                Description = p.Description,
                UsedByRules = rules.Count(r => r.PresetId == p.Id)
            }).ToList(),
            Rules = rules.Select(r => new WialonAccessRuleDto
            {
                Id = r.Id,
                BillingPlan = r.BillingPlan,
                Holder = r.Holder,
                Target = r.Target,
                ItemKind = WialonAccess.KindOf(r.Target),
                PresetId = r.PresetId
            }).ToList()
        };
    }

    public async Task<Result<int>> SavePresetAsync(WialonAccessPresetDto dto, CancellationToken cancellationToken = default)
    {
        var name = dto.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
            return Result<int>.Failure(AppText.Get("The preset needs a name."));
        if (dto.AccessMask is < 0)
            return Result<int>.Failure(AppText.Get("The access mask cannot be negative."));

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        if (await context.WialonAccessPresets.AnyAsync(
                p => p.Id != dto.Id && p.ItemKind == dto.ItemKind && p.Name == name, cancellationToken))
            return Result<int>.Failure(AppText.Get("A {0} preset named \"{1}\" already exists.", dto.ItemKind, name));

        WialonAccessPreset preset;
        if (dto.Id == 0)
        {
            preset = new WialonAccessPreset();
            context.WialonAccessPresets.Add(preset);
        }
        else
        {
            preset = await context.WialonAccessPresets.FirstOrDefaultAsync(p => p.Id == dto.Id, cancellationToken)
                     ?? throw new NotFoundException(AppText.Get("Preset {0} was not found.", dto.Id));

            if (preset.ItemKind != dto.ItemKind
                && await context.WialonAccessRules.AnyAsync(r => r.PresetId == preset.Id, cancellationToken))
                return Result<int>.Failure(AppText.Get("This preset is used by rules, so its item type cannot change."));
        }

        preset.Name = name;
        preset.ItemKind = dto.ItemKind;
        preset.AccessMask = dto.AccessMask;
        preset.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();

        await context.SaveChangesAsync(cancellationToken);
        return Result<int>.Success(preset.Id);
    }

    public async Task<Result> DeletePresetAsync(int presetId, CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var preset = await context.WialonAccessPresets.FirstOrDefaultAsync(p => p.Id == presetId, cancellationToken);
        if (preset is null)
            return Result.Failure(AppText.Get("Preset {0} was not found.", presetId));

        if (await context.WialonAccessRules.AnyAsync(r => r.PresetId == presetId, cancellationToken))
            return Result.Failure(AppText.Get("This preset is used by rules: choose another preset for them first."));

        context.WialonAccessPresets.Remove(preset);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> SetRulePresetAsync(int ruleId, int? presetId, CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var rule = await context.WialonAccessRules.FirstOrDefaultAsync(r => r.Id == ruleId, cancellationToken);
        if (rule is null)
            return Result.Failure(AppText.Get("Rule {0} was not found.", ruleId));

        if (presetId is int id)
        {
            var preset = await context.WialonAccessPresets.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (preset is null)
                return Result.Failure(AppText.Get("Preset {0} was not found.", id));
            if (preset.ItemKind != WialonAccess.KindOf(rule.Target))
                return Result.Failure(AppText.Get("The rule needs a {0} preset, not a {1} preset.", WialonAccess.KindOf(rule.Target), preset.ItemKind));
        }

        rule.PresetId = presetId;
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<long>> ImportMaskAsync(WialonItemKind kind, string userName, string itemName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(itemName))
            return Result<long>.Failure(AppText.Get("Enter the Wialon user name and the item name."));

        try
        {
            var user = await _wialon.FindItemByNameAsync("user", userName.Trim(), null, cancellationToken);
            if (user is null)
                return Result<long>.Failure(AppText.Get("Wialon user \"{0}\" was not found.", userName));

            var item = await _wialon.FindItemByNameAsync(WialonAccess.WialonType(kind), itemName.Trim(), null, cancellationToken);
            if (item is null)
                return Result<long>.Failure(AppText.Get("Wialon {0} \"{1}\" was not found.", kind, itemName));

            var accessors = await _wialon.GetItemAccessorsAsync(item.Id, cancellationToken);
            return accessors.TryGetValue(user.Id, out var mask)
                ? Result<long>.Success(mask)
                : Result<long>.Success(0); // no entry = no access
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Reading the access of {User} on {Item} failed", userName, itemName);
            return Result<long>.Failure(AppText.Get("Reading the access from Wialon failed: {0}", ex.Message));
        }
    }

    // =====================================================================
    //  Applying the rules
    // =====================================================================

    public async Task<Result> ApplyCustomerFamilyAsync(int customerId, CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var customer = await context.Customers.Include(c => c.Parent)
            .FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);
        if (customer is null)
            return Result.Failure(AppText.Get("Customer {0} was not found.", customerId));

        var root = customer.Parent ?? customer;
        if (root.WUserId is not int rootUserId)
            return Result.Failure(AppText.Get("Customer {0} is not on Wialon yet (no WUserId).", root.Name));

        var rules = await RulesAsync(context, root.BillingPlan, cancellationToken);
        if (rules.Count == 0)
            return Result.Success(); // nothing configured yet

        var children = await context.Customers.AsNoTracking()
            .Where(c => c.ParentId == root.Id)
            .ToListAsync(cancellationToken);

        var errors = new List<string>();
        var granted = new List<Grant>();

        var accountId = await TryAsync(() => _wialon.GetUserAccountIdAsync(rootUserId, cancellationToken), errors, AppText.Get("Find the account"));
        var sharedResource = await TryAsync(
            () => _wialon.FindItemByNameAsync("avl_resource", _wialon.SharedReportsResourceName, null, cancellationToken),
            errors, AppText.Get("Find the shared reports resource"));
        if (sharedResource is null && rules.ContainsKey((WialonAccessHolder.ParentUser, WialonAccessTarget.SharedReportsResource)))
            _logger.LogWarning("Shared reports resource {Name} was not found on Wialon", _wialon.SharedReportsResourceName);

        // Parent user
        await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.Account, rootUserId, accountId, granted, errors, cancellationToken);
        await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.SharedReportsResource, rootUserId, sharedResource?.Id, granted, errors, cancellationToken);
        foreach (var child in children)
            await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.SubUsers, rootUserId, child.WUserId, granted, errors, cancellationToken);

        var groups = children.Select(c => c.WUnitGroupId).Prepend(root.WUnitGroupId);
        foreach (var group in groups.Where(g => g is not null).Distinct())
            await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.AllUnitGroups, rootUserId, group, granted, errors, cancellationToken);

        // Child users
        foreach (var child in children.Where(c => c.WUserId is not null))
        {
            await GrantAsync(rules, WialonAccessHolder.ChildUser, WialonAccessTarget.Account, child.WUserId, accountId, granted, errors, cancellationToken);
            await GrantAsync(rules, WialonAccessHolder.ChildUser, WialonAccessTarget.SharedReportsResource, child.WUserId, sharedResource?.Id, granted, errors, cancellationToken);
            await GrantAsync(rules, WialonAccessHolder.ChildUser, WialonAccessTarget.OwnUnitGroup, child.WUserId, child.WUnitGroupId, granted, errors, cancellationToken);
        }

        // Read the account, group, sub user and shared resource rights back.
        foreach (var item in granted.GroupBy(g => g.ItemId))
        {
            var actual = await TryAsync(() => _wialon.GetItemAccessDetailsAsync(item.Key, cancellationToken), errors, AppText.Get("Check access on item {0}", item.Key));
            if (actual is not null) CheckGrants(item, actual, errors);
        }

        // Units of the family that are on Wialon
        var familyIds = children.Select(c => c.Id).Append(root.Id).ToList();
        var units = await context.TrackingUnits
            .Include(u => u.Customer).ThenInclude(c => c!.Parent)
            .Where(u => u.CustomerId != null && familyIds.Contains(u.CustomerId.Value) && u.IsOnWialon && u.WUnitId != null)
            .ToListAsync(cancellationToken);

        foreach (var unit in units)
            errors.AddRange(await ApplyUnitAsync(context, unit, unit.WUnitId!.Value, cancellationToken));

        return errors.Count == 0
            ? Result.Success()
            : Result.Failure(errors.Distinct());
    }

    public async Task<IReadOnlyList<string>> ApplyUnitAsync(IApplicationDbContext context, TrackingUnit unit, long wialonUnitId, CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var owner = unit.Customer;
        if (owner is null) return errors;

        var root = owner.Parent ?? owner;
        var rules = await RulesAsync(context, root.BillingPlan, cancellationToken);

        var holders = new List<(WialonAccessHolder Holder, Customer Customer)> { (WialonAccessHolder.ParentUser, root) };
        if (owner.ParentId is not null) holders.Add((WialonAccessHolder.ChildUser, owner));

        var granted = new List<Grant>();
        foreach (var (holder, customer) in holders)
        {
            if (customer.WUserId is not > 0)
                errors.Add(AppText.Get("Customer {0} has no Wialon user, so it was given no access to the unit", customer.Name));
            else if (!rules.TryGetValue((holder, WialonAccessTarget.Units), out var mask))
                errors.Add(AppText.Get("No unit access preset is set for {0} ({1} plan, {2}) on the Wialon Access Rights page", customer.Name, root.BillingPlan, holder));
            else if (await SetAsync(customer.WUserId.Value, wialonUnitId, mask, errors, cancellationToken))
                granted.Add(new Grant(customer.WUserId.Value, wialonUnitId, mask, WialonItemKind.Unit));
        }

        // Only the unit's own customers may see it: every other customer's user loses its access,
        // whatever its parent. Users that are not customers (staff, API) are left alone.
        var allowedUsers = holders.Select(h => (long?)h.Customer.WUserId).ToHashSet();
        var sessionUserId = await TryAsync(() => _wialon.GetSessionUserIdAsync(cancellationToken), errors, AppText.Get("Find the API user"));
        var otherUsers = (await context.Customers.AsNoTracking()
                .Where(c => c.WUserId != null)
                .Select(c => (long)c.WUserId!.Value)
                .ToListAsync(cancellationToken))
            .Where(u => !allowedUsers.Contains(u) && u != sessionUserId)
            .ToHashSet();

        var before = await TryAsync(() => _wialon.GetItemAccessDetailsAsync(wialonUnitId, cancellationToken), errors, AppText.Get("Read unit access"));
        if (before is null) return errors;

        var removed = new HashSet<long>();
        foreach (var userId in otherUsers.Where(u => before.GetValueOrDefault(u).Any != 0))
        {
            if (await SetAsync(userId, wialonUnitId, 0, errors, cancellationToken))
                removed.Add(userId);
        }

        // Read the rights back: Wialon drops rights the API user does not hold itself, and a user
        // may still reach the unit through a group.
        var after = removed.Count == 0
            ? before
            : await TryAsync(() => _wialon.GetItemAccessDetailsAsync(wialonUnitId, cancellationToken), errors, AppText.Get("Check unit access"));
        if (after is null) return errors;

        CheckGrants(granted, after, errors);
        foreach (var userId in removed.Where(u => after.GetValueOrDefault(u).Any != 0))
            errors.Add(AppText.Get("Wialon user {0} still has access to unit {1}, although it belongs to another customer", userId, wialonUnitId));

        return errors;
    }

    // =====================================================================
    //  Helpers
    // =====================================================================

    /// <summary>Rights sent to Wialon and accepted by it, still to be read back.</summary>
    private sealed record Grant(long UserId, long ItemId, long Mask, WialonItemKind Kind);

    /// <summary>Reports the rights that were sent but that Wialon does not show as given directly to the user.</summary>
    private static void CheckGrants(IEnumerable<Grant> grants, IReadOnlyDictionary<long, WialonItemAccess> actual, List<string> errors)
    {
        foreach (var grant in grants)
        {
            var saved = actual.GetValueOrDefault(grant.UserId).Granted;
            var missing = grant.Mask & WialonAccess.ListedRightsMask(grant.Kind) & ~saved;
            if (missing != 0)
                errors.Add(AppText.Get("Wialon did not save all the rights of user {0} on {1} {2}: sent 0x{3:X}, saved 0x{4:X}, missing 0x{5:X}", grant.UserId, grant.Kind, grant.ItemId, grant.Mask, saved, missing));
        }
    }

    /// <summary>The configured rules of a plan: only those whose preset has a mask.</summary>
    private static async Task<Dictionary<(WialonAccessHolder, WialonAccessTarget), long>> RulesAsync(
        IApplicationDbContext context, BillingPlan plan, CancellationToken ct)
    {
        var rules = await context.WialonAccessRules.AsNoTracking()
            .Where(r => r.BillingPlan == plan && r.Preset != null && r.Preset.AccessMask != null)
            .Select(r => new { r.Holder, r.Target, Mask = r.Preset!.AccessMask!.Value })
            .ToListAsync(ct);

        return rules.ToDictionary(r => (r.Holder, r.Target), r => r.Mask);
    }

    private async Task GrantAsync(
        Dictionary<(WialonAccessHolder, WialonAccessTarget), long> rules,
        WialonAccessHolder holder, WialonAccessTarget target,
        long? userId, long? itemId, List<Grant> granted, List<string> errors, CancellationToken ct)
    {
        if (userId is not long user || itemId is not long item || user <= 0 || item <= 0) return;
        if (!rules.TryGetValue((holder, target), out var mask)) return;

        if (await SetAsync(user, item, mask, errors, ct))
            granted.Add(new Grant(user, item, mask, WialonAccess.KindOf(target)));
    }

    private async Task<bool> SetAsync(long userId, long itemId, long mask, List<string> errors, CancellationToken ct)
    {
        try
        {
            await _wialon.SetItemAccessAsync(userId, itemId, mask, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Setting access {Mask:X} of Wialon user {UserId} on item {ItemId} failed", mask, userId, itemId);
            errors.Add(AppText.Get("Access of user {0} on item {1}: {2}", userId, itemId, ex.Message));
            return false;
        }
    }

    private async Task<T?> TryAsync<T>(Func<Task<T>> action, List<string> errors, string what)
    {
        try
        {
            return await action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "{What} failed", what);
            errors.Add(AppText.Get("{0}: {1}", what, ex.Message));
            return default;
        }
    }
}
