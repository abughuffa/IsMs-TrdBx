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
            return Result<int>.Failure("The preset needs a name.");
        if (dto.AccessMask is < 0)
            return Result<int>.Failure("The access mask cannot be negative.");

        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        if (await context.WialonAccessPresets.AnyAsync(
                p => p.Id != dto.Id && p.ItemKind == dto.ItemKind && p.Name == name, cancellationToken))
            return Result<int>.Failure($"A {dto.ItemKind} preset named \"{name}\" already exists.");

        WialonAccessPreset preset;
        if (dto.Id == 0)
        {
            preset = new WialonAccessPreset();
            context.WialonAccessPresets.Add(preset);
        }
        else
        {
            preset = await context.WialonAccessPresets.FirstOrDefaultAsync(p => p.Id == dto.Id, cancellationToken)
                     ?? throw new NotFoundException($"Preset {dto.Id} was not found.");

            if (preset.ItemKind != dto.ItemKind
                && await context.WialonAccessRules.AnyAsync(r => r.PresetId == preset.Id, cancellationToken))
                return Result<int>.Failure("This preset is used by rules, so its item type cannot change.");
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
            return Result.Failure($"Preset {presetId} was not found.");

        if (await context.WialonAccessRules.AnyAsync(r => r.PresetId == presetId, cancellationToken))
            return Result.Failure("This preset is used by rules: choose another preset for them first.");

        context.WialonAccessPresets.Remove(preset);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> SetRulePresetAsync(int ruleId, int? presetId, CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var rule = await context.WialonAccessRules.FirstOrDefaultAsync(r => r.Id == ruleId, cancellationToken);
        if (rule is null)
            return Result.Failure($"Rule {ruleId} was not found.");

        if (presetId is int id)
        {
            var preset = await context.WialonAccessPresets.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (preset is null)
                return Result.Failure($"Preset {id} was not found.");
            if (preset.ItemKind != WialonAccess.KindOf(rule.Target))
                return Result.Failure($"The rule needs a {WialonAccess.KindOf(rule.Target)} preset, not a {preset.ItemKind} preset.");
        }

        rule.PresetId = presetId;
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<long>> ImportMaskAsync(WialonItemKind kind, string userName, string itemName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(itemName))
            return Result<long>.Failure("Enter the Wialon user name and the item name.");

        try
        {
            var user = await _wialon.FindItemByNameAsync("user", userName.Trim(), null, cancellationToken);
            if (user is null)
                return Result<long>.Failure($"Wialon user \"{userName}\" was not found.");

            var item = await _wialon.FindItemByNameAsync(WialonAccess.WialonType(kind), itemName.Trim(), null, cancellationToken);
            if (item is null)
                return Result<long>.Failure($"Wialon {kind} \"{itemName}\" was not found.");

            var accessors = await _wialon.GetItemAccessorsAsync(item.Id, cancellationToken);
            return accessors.TryGetValue(user.Id, out var mask)
                ? Result<long>.Success(mask)
                : Result<long>.Success(0); // no entry = no access
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Reading the access of {User} on {Item} failed", userName, itemName);
            return Result<long>.Failure($"Reading the access from Wialon failed: {ex.Message}");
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
            return Result.Failure($"Customer {customerId} was not found.");

        var root = customer.Parent ?? customer;
        if (root.WUserId is not int rootUserId)
            return Result.Failure($"Customer {root.Name} is not on Wialon yet (no WUserId).");

        var rules = await RulesAsync(context, root.BillingPlan, cancellationToken);
        if (rules.Count == 0)
            return Result.Success(); // nothing configured yet

        var children = await context.Customers.AsNoTracking()
            .Where(c => c.ParentId == root.Id)
            .ToListAsync(cancellationToken);

        var errors = new List<string>();

        var accountId = await TryAsync(() => _wialon.GetUserAccountIdAsync(rootUserId, cancellationToken), errors, "Find the account");
        var sharedResource = await TryAsync(
            () => _wialon.FindItemByNameAsync("avl_resource", _wialon.SharedReportsResourceName, null, cancellationToken),
            errors, "Find the shared reports resource");
        if (sharedResource is null && rules.ContainsKey((WialonAccessHolder.ParentUser, WialonAccessTarget.SharedReportsResource)))
            _logger.LogWarning("Shared reports resource {Name} was not found on Wialon", _wialon.SharedReportsResourceName);

        // Parent user
        await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.Account, rootUserId, accountId, errors, cancellationToken);
        await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.SharedReportsResource, rootUserId, sharedResource?.Id, errors, cancellationToken);
        foreach (var child in children)
            await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.SubUsers, rootUserId, child.WUserId, errors, cancellationToken);

        var groups = children.Select(c => c.WUnitGroupId).Prepend(root.WUnitGroupId);
        foreach (var group in groups.Where(g => g is not null).Distinct())
            await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.AllUnitGroups, rootUserId, group, errors, cancellationToken);

        // Child users
        foreach (var child in children.Where(c => c.WUserId is not null))
        {
            await GrantAsync(rules, WialonAccessHolder.ChildUser, WialonAccessTarget.Account, child.WUserId, accountId, errors, cancellationToken);
            await GrantAsync(rules, WialonAccessHolder.ChildUser, WialonAccessTarget.SharedReportsResource, child.WUserId, sharedResource?.Id, errors, cancellationToken);
            await GrantAsync(rules, WialonAccessHolder.ChildUser, WialonAccessTarget.OwnUnitGroup, child.WUserId, child.WUnitGroupId, errors, cancellationToken);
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
        if (rules.Count == 0) return errors;

        await GrantAsync(rules, WialonAccessHolder.ParentUser, WialonAccessTarget.Units, root.WUserId, wialonUnitId, errors, cancellationToken);

        if (owner.ParentId is not null)
        {
            await GrantAsync(rules, WialonAccessHolder.ChildUser, WialonAccessTarget.Units, owner.WUserId, wialonUnitId, errors, cancellationToken);

            // A child sees only its own units: remove the access of the parent's other children
            // (after a transfer or reassign the previous owner keeps none).
            if (rules.ContainsKey((WialonAccessHolder.ChildUser, WialonAccessTarget.Units)))
            {
                var otherUsers = await context.Customers.AsNoTracking()
                    .Where(c => c.ParentId == root.Id && c.Id != owner.Id && c.WUserId != null)
                    .Select(c => c.WUserId!.Value)
                    .ToListAsync(cancellationToken);

                var accessors = await TryAsync(() => _wialon.GetItemAccessorsAsync(wialonUnitId, cancellationToken), errors, "Read unit access");
                foreach (var userId in otherUsers.Where(u => accessors is not null && accessors.TryGetValue(u, out var m) && m != 0))
                    await SetAsync(userId, wialonUnitId, 0, errors, cancellationToken);
            }
        }

        return errors;
    }

    // =====================================================================
    //  Helpers
    // =====================================================================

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
        long? userId, long? itemId, List<string> errors, CancellationToken ct)
    {
        if (userId is not long user || itemId is not long item || user <= 0 || item <= 0) return;
        if (!rules.TryGetValue((holder, target), out var mask)) return;

        await SetAsync(user, item, mask, errors, ct);
    }

    private async Task SetAsync(long userId, long itemId, long mask, List<string> errors, CancellationToken ct)
    {
        try
        {
            await _wialon.SetItemAccessAsync(userId, itemId, mask, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Setting access {Mask:X} of Wialon user {UserId} on item {ItemId} failed", mask, userId, itemId);
            errors.Add($"Access of user {userId} on item {itemId}: {ex.Message}");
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
            errors.Add($"{what}: {ex.Message}");
            return default;
        }
    }
}
