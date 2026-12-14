namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

/// <summary>
/// Creates a customer's Wialon user, account and unit group, or finds them when they already
/// exist, and stores their ids on the customer (WUserId, WUnitGroupId).
/// </summary>
public interface IWialonCustomerProvisioner
{
    /// <summary>
    /// Parent customer: user named UserName (created by the API token's user), account named
    /// Account with the customer's billing plan, and for the Advanced plan a unit group named
    /// Account + "Gr".
    /// Child customer: user named UserName and unit group named UserName + "Gr", both created
    /// by the parent's Wialon user.
    /// Items found by name are reused, so running it again after a failure is safe. The ids are
    /// saved only when every step succeeded.
    /// </summary>
    Task<Result> ProvisionAsync(int customerId, CancellationToken cancellationToken = default);
}
