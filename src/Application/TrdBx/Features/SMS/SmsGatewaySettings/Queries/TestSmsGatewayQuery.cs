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

    public TestSmsGatewayQueryHandler(ISmsGatewayClient gateway, ISmsGatewaySettingsProvider provider, IPermissionService permissions)
    {
        _gateway = gateway;
        _provider = provider;
        _permissions = permissions;
    }

    public async ValueTask<Result<SmsGatewayStatusDto>> Handle(TestSmsGatewayQuery req, CancellationToken ct)
    {
        if (!await _permissions.HasPermissionAsync(Permissions.SmsMessages.UpdateSettings))
            return await Result<SmsGatewayStatusDto>.FailureAsync("You do not have permission to test the SMS gateway.");

        if (!Uri.TryCreate(req.BaseUrl?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return await Result<SmsGatewayStatusDto>.FailureAsync("The base URL must be an absolute http or https URL.");

        var saved = await _provider.GetAsync(ct);
        var apiKey = req.ClearApiKey ? null
            : string.IsNullOrWhiteSpace(req.ApiKey) ? saved.ApiKey
            : req.ApiKey.Trim();

        var status = await _gateway.GetStatusAsync(
            new SmsGatewayConnection(uri.ToString(), apiKey, Math.Clamp(req.TimeoutSeconds, 1, 120)), ct);
        return await Result<SmsGatewayStatusDto>.SuccessAsync(status);
    }
}
