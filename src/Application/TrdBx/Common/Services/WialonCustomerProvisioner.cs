using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Services;

/// <inheritdoc cref="IWialonCustomerProvisioner" />
public sealed class WialonCustomerProvisioner : IWialonCustomerProvisioner
{
    private const string UserType = "user";
    private const string AccountType = "avl_resource";
    private const string UnitGroupType = "avl_unit_group";
    private const string GroupSuffix = "Gr";

    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;
    private readonly IWialonAccessRightsService _accessRights;
    private readonly ILogger<WialonCustomerProvisioner> _logger;

    public WialonCustomerProvisioner(
        IApplicationDbContextFactory dbContextFactory,
        IWialonService wialon,
        IWialonAccessRightsService accessRights,
        ILogger<WialonCustomerProvisioner> logger)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
        _accessRights = accessRights;
        _logger = logger;
    }

    public async Task<Result> ProvisionAsync(int customerId, CancellationToken cancellationToken = default)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);

        var customer = await context.Customers
            .Include(c => c.Parent)
            .FirstOrDefaultAsync(c => c.Id == customerId, cancellationToken);

        if (customer is null)
            return Result.Failure(AppText.Get("Customer {0} was not found.", customerId));

        if (string.IsNullOrWhiteSpace(customer.UserName))
            return Result.Failure(AppText.Get("Customer {0} has no user name, so no Wialon user can be created.", customer.Name));

        try
        {
            var (userId, groupId) = customer.Parent is null
                ? await ProvisionParentAsync(customer, cancellationToken)
                : await ProvisionChildAsync(customer, customer.Parent, cancellationToken);

            customer.WUserId = checked((int)userId);
            customer.WUnitGroupId = groupId is long g ? checked((int)g) : customer.WUnitGroupId;
            customer.AddDomainEvent(new CustomerUpdatedEvent(customer));
            await context.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Customer {Customer} linked to Wialon user {UserId}, unit group {GroupId}",
                customer.Name, userId, groupId);

            // BLogic AccessRights: set the rights of the customer's family (parent, children, their units).
            var access = await _accessRights.ApplyCustomerFamilyAsync(customer.Id, cancellationToken);
            return access.Succeeded
                ? Result.Success()
                : Result.Failure(AppText.Get("Wialon access rights of customer {0} were not fully set: {1}", customer.Name, access.ErrorMessage));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Wialon setup of customer {CustomerId} ({Customer}) failed", customer.Id, customer.Name);
            return Result.Failure(AppText.Get("Wialon setup of customer {0} failed: {1}", customer.Name, ex.Message));
        }
    }

    /// <summary>
    /// User (created by the API token's user), then the account owned by that user, then for the
    /// Advanced plan the unit group "Account + Gr" created by that user.
    /// </summary>
    private async Task<(long UserId, long? GroupId)> ProvisionParentAsync(Customer customer, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(customer.Account))
            throw new InvalidOperationException(AppText.Get("The customer has no account name."));

        var managerId = await _wialon.GetSessionUserIdAsync(ct)
            ?? throw new InvalidOperationException(AppText.Get("No Wialon session: check the Wialon connection on the Wialon Settings page."));

        var userId = await FindOrCreateUserAsync(customer.UserName, managerId, ct);

        var account = await _wialon.FindItemByNameAsync(AccountType, customer.Account, userId, ct);
        if (account is null)
            await _wialon.CreateAccountAsync(userId, customer.Account, customer.BillingPlan, ct);

        long? groupId = null;
        if (customer.BillingPlan == BillingPlan.Advanced)
            groupId = await FindOrCreateGroupAsync(customer.Account + GroupSuffix, userId, ct);

        return (userId, groupId);
    }

    /// <summary>User and unit group "UserName + Gr", both created by the parent's Wialon user.</summary>
    private async Task<(long UserId, long? GroupId)> ProvisionChildAsync(Customer customer, Customer parent, CancellationToken ct)
    {
        if (parent.WUserId is not int parentUserId)
            throw new InvalidOperationException(
                AppText.Get("Parent customer {0} is not on Wialon yet (no WUserId). Sync the parent to Wialon first.", parent.Name));

        var userId = await FindOrCreateUserAsync(customer.UserName, parentUserId, ct);
        var groupId = await FindOrCreateGroupAsync(customer.UserName + GroupSuffix, parentUserId, ct);

        return (userId, groupId);
    }

    private async Task<long> FindOrCreateUserAsync(string userName, long creatorId, CancellationToken ct)
    {
        // Wialon user names are unique on the server, so any user with this name is the customer's.
        var user = await _wialon.FindItemByNameAsync(UserType, userName, creatorId: null, ct);
        if (user is not null)
            return user.Id;

        return await _wialon.CreateUserAsync(creatorId, userName, DefaultPassword(userName), ct);
    }

    private async Task<long> FindOrCreateGroupAsync(string name, long creatorId, CancellationToken ct)
    {
        var group = await _wialon.FindItemByNameAsync(UnitGroupType, name, creatorId, ct);
        return group?.Id ?? await _wialon.CreateUnitGroupAsync(creatorId, name, ct);
    }

    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";   // no I, O
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";   // no l, o
    private const string Digits = "23456789";                  // no 0, 1
    private const string Symbols = "!@#$%*";

    /// <summary>
    /// Initial password of a new Wialon user: 8 random characters with at least one upper-case
    /// letter, lower-case letter, digit and symbol. It is not stored or shown: set the customer's
    /// password in the Wialon CMS before handing the account over.
    /// </summary>
    private static string DefaultPassword(string userName)
    {
        const int length = 8;
        var all = Upper + Lower + Digits + Symbols;

        var chars = new List<char>(length)
        {
            Pick(Upper), Pick(Lower), Pick(Digits), Pick(Symbols)
        };
        while (chars.Count < length)
            chars.Add(Pick(all));

        // Shuffle so the required character classes are not always in the same positions
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = System.Security.Cryptography.RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars.ToArray());

        static char Pick(string set) => set[System.Security.Cryptography.RandomNumberGenerator.GetInt32(set.Length)];
    }
}
