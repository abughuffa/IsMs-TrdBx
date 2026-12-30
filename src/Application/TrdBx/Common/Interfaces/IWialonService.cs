using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Common.Interfaces;


/// <summary>
/// Rights of one user on one item. <paramref name="Direct"/> is null when Wialon did not report the
/// direct rights separately.
/// </summary>
public readonly record struct WialonItemAccess(long? Direct, long Combined)
{
    /// <summary>The rights set on the item for this user, as far as Wialon tells.</summary>
    public long Granted => Direct ?? Combined;

    /// <summary>Every right the user has, wherever it comes from.</summary>
    public long Any => Combined | (Direct ?? 0);
}

/// <summary>
/// Main interface for Wialon API service operations
/// </summary>
public interface IWialonService
{
    // ========== EVENTS ==========
    
    /// <summary>
    /// Event triggered when session status changes
    /// </summary>
    event EventHandler<WialonSessionEventArgs>? SessionStatusChanged;
    
    /// <summary>
    /// Event triggered when session expires
    /// </summary>
    event EventHandler<WialonSessionEventArgs>? SessionExpired;
    
    /// <summary>
    /// Event triggered when token is about to expire
    /// </summary>
    event EventHandler<WialonSessionEventArgs>? TokenExpiring;
    
    // ========== SESSION MANAGEMENT ==========
    
    /// <summary>
    /// Logs into Wialon using the configured token
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>Login result containing session info</returns>
    Task<WialonLoginResult> LoginAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Logs out from current Wialon session
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>True if logout was successful</returns>
    Task<bool> LogoutAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Attempts to retrieve a new token by submitting credentials to the remote CMS login endpoint.
    /// Returns the access_token string when successful, or null when it could not be retrieved.
    /// </summary>
    Task<string?> RetrieveTokenAsync(string username, string password, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Gets the current session ID (if session is active)
    /// </summary>
    /// <returns>Session ID or null if no active session</returns>
    Task<string?> GetSessionIdAsync();
    
    /// <summary>
    /// Checks if the current session is valid
    /// </summary>
    /// <returns>True if session exists and hasn't timed out</returns>
    Task<bool> IsSessionValidAsync();
    
    /// <summary>
    /// Ensures a valid session exists, reconnecting if necessary
    /// </summary>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>True if a valid session exists after operation</returns>
    Task<bool> EnsureSessionAsync(CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Gets detailed health status of the Wialon service
    /// </summary>
    /// <returns>Health status information</returns>
    Task<WialonHealthStatus> GetHealthStatusAsync();
    
    /// <summary>
    /// Updates the API token and re-establishes session
    /// </summary>
    /// <param name="newToken">New API token</param>
    /// <param name="cancellationToken">Cancellation token</param>
    /// <returns>True if token was updated and new session established</returns>
    Task<bool> UpdateTokenAsync(string newToken, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Validates if the current token is still valid with Wialon
    /// </summary>
    /// <returns>True if token is valid</returns>
    Task<bool> ValidateCurrentTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Attempts to retrieve a new token by submitting credentials to the remote CMS login endpoint.
    /// Returns the access_token string when successful, or null when it could not be retrieved.
    /// </summary>
   // Task<string?> RetrieveTokenAsync(string username, string password, CancellationToken cancellationToken = default);
    
    // ========== RESOURCE MANAGEMENT ==========
    
    /// <summary>
    /// Creates a new resource (company/account) in Wialon
    /// </summary>
    Task<WialonResponse?> CreateResource(int creatorId, string name, string dataFlags, bool skipCreatorCheck, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Creates a new account under a resource
    /// </summary>
    Task<WialonResponse?> CreateAccount(int itemId, string plan, CancellationToken cancellationToken = default);
    
    // ========== UNIT MANAGEMENT ==========
    
    /// <summary>
    /// Creates a new unit group for organizing units
    /// </summary>
    Task<WialonResponse?> CreateUnitGroup(int creatorId, string name, string dataFlags, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Creates a new user in the system
    /// </summary>
    Task<WialonResponse?> CreateUser(int creatorId, string name, string password, string dataFlags, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Creates a new tracking unit
    /// </summary>
    Task<WialonResponse?> CreateUnit(int creatorId, string name, int hwTypeId, string dataFlags, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Activates or deactivates a unit
    /// </summary>
    Task<WialonResponse?> ActivateUnit(int itemId, string active, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Deletes an item by its ID
    /// </summary>
    Task<WialonResponse?> DeleteItem(int itemId, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Updates a unit's device type and unique identifier
    /// </summary>
    Task<WialonResponse?> UpdateUnitDeviceTypeUniqueId(int itemId, int deviceTypeId, string uniqueId, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Updates hardware parameters for a unit
    /// </summary>
    Task<WialonResponse?> UpdateHardwareParameters(string hwId, string action, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Updates a unit's phone number (SIM card number)
    /// </summary>
    Task<WialonResponse?> UpdateUnitPhoneNumber(int itemId, string phoneNumber, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Updates a unit's access password
    /// </summary>
    Task<WialonResponse?> UpdateUnitAccessPassword(int itemId, string accessPassword, CancellationToken cancellationToken = default);
    
    /// <summary>
    /// Sets the members of a unit group. Wialon replaces the whole list, so pass every unit
    /// that should be in the group, not only the ones to add.
    /// </summary>
    Task<WialonResponse?> AddRemoveUnitToUnitGroup(int itemId, int[] units, CancellationToken cancellationToken = default);

    // ========== UNIT SYNCHRONIZATION ==========
    // These throw WialonApiException when Wialon returns an error.

    /// <summary>
    /// Reads a unit (core/search_item). Returns null when it does not exist or is not visible.
    /// </summary>
    Task<WialonUnitInfo?> GetUnitByIdAsync(long unitId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a unit by its device unique id (core/search_items on sys_unique_id). Null when none matches exactly.
    /// </summary>
    Task<WialonUnitInfo?> FindUnitByUniqueIdAsync(string uniqueId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a unit (core/create_unit) and returns its id. The name needs at least 4 characters.
    /// </summary>
    Task<long> CreateUnitAsync(long creatorId, string name, long hwTypeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Activates or deactivates a unit (unit/set_active).
    /// </summary>
    Task SetUnitActiveAsync(long unitId, bool active, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renames an item (item/update_name). The name needs at least 4 characters.
    /// </summary>
    Task UpdateItemNameAsync(long itemId, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the account (billing resource) id a user belongs to, or null when the user is not found.
    /// </summary>
    Task<long?> GetUserAccountIdAsync(long userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves an item to another account (account/change_account). Wialon also changes its creator.
    /// </summary>
    Task ChangeAccountAsync(long itemId, long accountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the ids of the units in a unit group.
    /// </summary>
    Task<IReadOnlyList<long>> GetUnitGroupUnitsAsync(long groupId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces the members of a unit group (unit_group/update_units).
    /// </summary>
    Task SetUnitGroupUnitsAsync(long groupId, IEnumerable<long> unitIds, CancellationToken cancellationToken = default);

    // ========== BULK READS (reports) ==========

    /// <summary>
    /// Reads every unit the session user can see, in one core/search_items call (same properties as
    /// <see cref="GetUnitByIdAsync"/>).
    /// </summary>
    Task<IReadOnlyList<WialonUnitInfo>> ListUnitsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The account (billing resource) id of every user the session user can see: user id to account id.
    /// Users without an account are left out.
    /// </summary>
    Task<IReadOnlyDictionary<long, long>> ListUserAccountsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The member unit ids of every unit group the session user can see: group id to unit ids.
    /// </summary>
    Task<IReadOnlyDictionary<long, IReadOnlyList<long>>> ListUnitGroupMembersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the general properties (id, name, creator, account) of every item of a type the session user can see,
    /// in one core/search_items call. itemsType is a Wialon item type: "user", "avl_resource", "avl_unit_group"...
    /// </summary>
    Task<IReadOnlyList<WialonItemInfo>> ListItemsAsync(string itemsType, CancellationToken cancellationToken = default);

    // ========== CUSTOMER PROVISIONING ==========

    /// <summary>
    /// Id of the Wialon user the API token belongs to (the creator of new customer accounts),
    /// or null when no session can be established.
    /// </summary>
    Task<long?> GetSessionUserIdAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an item by its exact name (core/search_items on sys_name). itemsType is a Wialon item
    /// type: "user", "avl_resource", "avl_unit_group"... When creatorId is given, only an item
    /// created by that user matches.
    /// </summary>
    Task<WialonItemInfo?> FindItemByNameAsync(string itemsType, string name, long? creatorId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a user (core/create_user) and returns its id.
    /// </summary>
    Task<long> CreateUserAsync(long creatorId, string name, string password, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an account: a resource created on behalf of <paramref name="creatorId"/>
    /// (core/create_resource) turned into an account with the Wialon billing plan configured for
    /// <paramref name="plan"/> (account/create_account). Returns the account (resource) id.
    /// </summary>
    Task<long> CreateAccountAsync(long creatorId, string name, BillingPlan plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a unit group (core/create_unit_group) and returns its id.
    /// </summary>
    Task<long> CreateUnitGroupAsync(long creatorId, string name, CancellationToken cancellationToken = default);

    /// <summary>Name of the shared reports resource (Wialon:SharedReportsResourceName setting).</summary>
    string SharedReportsResourceName { get; }

    /// <summary>
    /// Secret prefix of a new customer user's password (Wialon:CustomerPasswordPrefix setting);
    /// empty when not set. Do not log or show it.
    /// </summary>
    string CustomerPasswordPrefix { get; }

    /// <summary>
    /// Sets the access a user has to an item (user/update_item_access). A mask of 0 removes the access.
    /// </summary>
    Task SetItemAccessAsync(long userId, long itemId, long accessMask, CancellationToken cancellationToken = default);

    /// <summary>
    /// The users with access to an item and their access masks (core/check_accessors).
    /// </summary>
    Task<IReadOnlyDictionary<long, long>> GetItemAccessorsAsync(long itemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The users with access to an item, with the rights given to each one directly told apart from
    /// those received through a group. Used to check what Wialon really saved.
    /// </summary>
    Task<IReadOnlyDictionary<long, WialonItemAccess>> GetItemAccessDetailsAsync(long itemId, CancellationToken cancellationToken = default);
}