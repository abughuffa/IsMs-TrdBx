using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;

namespace CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.Queries;

/// <summary>
/// Calls the gateway's /status with the values on the settings page, before they are saved.
/// An empty API key uses the saved key, as saving would.
/// </summary>
public record TestSmsGatewayQuery(string BaseUrl, string? ApiKey, bool ClearApiKey, int TimeoutSeconds)
    : IRequest<Result<SmsGatewayStatusDto>>;

public class TestSmsGatewayQueryHandler : IRequestHandler<TestSmsGatewayQuery, Result<SmsGatewayStatusDto>>
{
    private readonly ISmsGatewayClient _gateway;
    private readonly ISmsGatewaySettingsProvider _provider;
    private readonly IPermissionService _permissions;
    private readonly ILogger<TestSmsGatewayQueryHandler> _logger;

    public TestSmsGatewayQueryHandler(
        ISmsGatewayClient gateway,
        ISmsGatewaySettingsProvider provider,
        IPermissionService permissions,
        ILogger<TestSmsGatewayQueryHandler> logger)
    {
        _gateway = gateway;
        _provider = provider;
        _permissions = permissions;
        _logger = logger;
    }

    public async ValueTask<Result<SmsGatewayStatusDto>> Handle(TestSmsGatewayQuery req, CancellationToken ct)
    {
        if (!await _permissions.HasPermissionAsync(Permissions.SmsMessages.UpdateSettings))
            return await Result<SmsGatewayStatusDto>.FailureAsync(AppText.Get("You do not have permission to test the SMS gateway."));

        if (!Uri.TryCreate(req.BaseUrl?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return await Result<SmsGatewayStatusDto>.FailureAsync(AppText.Get("The base URL must be an absolute http or https URL."));

        var saved = await _provider.GetAsync(ct);
        var apiKey = req.ClearApiKey ? null
            : string.IsNullOrWhiteSpace(req.ApiKey) ? saved.ApiKey
            : req.ApiKey.Trim();

        try
        {
            var status = await _gateway.GetStatusAsync(
                new SmsGatewayConnection(uri.ToString(), apiKey, Math.Clamp(req.TimeoutSeconds, 1, 120)), ct);
            return await Result<SmsGatewayStatusDto>.SuccessAsync(status);
        }
        catch (SmsGatewayException ex)
        {
            // An unreachable or failing gateway is an expected outcome of a test:
            // return it as a result the page shows, not an exception.
            // Gateway down, slow or refusing: the message says it all, no stack trace.
            _logger.LogWarning("SMS gateway test failed for {BaseUrl}: {Reason}",
                uri.GetLeftPart(UriPartial.Authority), Describe(ex));
            return await Result<SmsGatewayStatusDto>.FailureAsync(Describe(ex));
        }
    }

    private static string Describe(SmsGatewayException ex) => ex.StatusCode switch
    {
        401 or 403 => "the gateway rejected the API key.",
        404 => "the gateway has no /status endpoint at this URL. Check the base URL.",
        _ when ex.InnerException is HttpRequestException http => http.Message,
        _ => ex.Message
    };
}
