namespace CleanArchitecture.Blazor.Application.Pipeline;

/// <summary>
/// Refuses a request marked with <see cref="IRequirePermission"/> when the current user lacks the permission:
/// a failed result when the request returns one, otherwise an <see cref="UnauthorizedAccessException"/>, which
/// the error page explains to the user. Runs before the cache, so a cached answer is refused as well.
/// </summary>
public sealed class AuthorizationBehaviour<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>, IRequirePermission
{
    private readonly IPermissionService _permissionService;
    private readonly ILogger<AuthorizationBehaviour<TRequest, TResponse>> _logger;

    public AuthorizationBehaviour(
        IPermissionService permissionService,
        ILogger<AuthorizationBehaviour<TRequest, TResponse>> logger)
    {
        _permissionService = permissionService;
        _logger = logger;
    }

    public async ValueTask<TResponse> Handle(
        TRequest request,
        MessageHandlerDelegate<TRequest, TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!await _permissionService.HasPermissionAsync(request.RequiredPermission).ConfigureAwait(false))
        {
            _logger.LogWarning("Refused {RequestType}: the user lacks {Permission}",
                typeof(TRequest).Name, request.RequiredPermission);
            var message = AppText.Get("You do not have permission to perform this action.");
            return typeof(IResult).IsAssignableFrom(typeof(TResponse))
                ? ResultFailureFactory.Create<TResponse>(message)
                : throw new UnauthorizedAccessException(message);
        }

        return await next(request, cancellationToken).ConfigureAwait(false);
    }
}
