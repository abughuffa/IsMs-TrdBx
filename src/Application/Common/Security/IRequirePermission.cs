namespace CleanArchitecture.Blazor.Application.Common.Security;

/// <summary>
/// A request that only a user holding <see cref="RequiredPermission"/> may send.
/// Checked by <see cref="Pipeline.AuthorizationBehaviour{TRequest, TResponse}"/> against the signed-in user,
/// so do not put it on requests sent by background jobs or webhooks: they have no user and would be refused.
/// </summary>
public interface IRequirePermission
{
    string RequiredPermission { get; }
}
