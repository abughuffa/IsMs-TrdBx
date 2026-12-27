using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.DTOs;
using FluentValidation;

namespace CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.Commands;

/// <summary>
/// Saves the SMS gateway settings. The API key and the webhook secret are write-only:
/// leave them empty to keep the saved value, or set the matching Clear flag to remove it.
/// </summary>
public class UpdateSmsGatewaySettingsCommand : IRequest<Result<SmsGatewaySettingsDto>>
{
    public string BaseUrl { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>A new API key; empty keeps the saved one.</summary>
    public string? ApiKey { get; set; }
    public bool ClearApiKey { get; set; }

    public bool EnableInboundPolling { get; set; } = true;
    public int PollingIntervalSeconds { get; set; } = 30;

    public string? WebhookPublicUrl { get; set; }
    /// <summary>A new webhook secret; empty keeps the saved one.</summary>
    public string? WebhookSecret { get; set; }
    public bool ClearWebhookSecret { get; set; }

    public int SweeperIntervalSeconds { get; set; } = 60;
    public int AssemblyWindowMinutes { get; set; } = 10;
    public int OrphanThresholdMinutes { get; set; } = 30;
    public int RetentionDays { get; set; } = 30;
    public int MaxGroupsPerSweep { get; set; } = 50;

    /// <summary>Whether a key or secret is already saved; set by the page, used by the validator.</summary>
    public bool HasSavedApiKey { get; set; }
    public bool HasSavedWebhookSecret { get; set; }

    public static UpdateSmsGatewaySettingsCommand From(SmsGatewaySettingsDto s) => new()
    {
        BaseUrl = s.BaseUrl,
        TimeoutSeconds = s.TimeoutSeconds,
        EnableInboundPolling = s.EnableInboundPolling,
        PollingIntervalSeconds = s.PollingIntervalSeconds,
        WebhookPublicUrl = s.WebhookPublicUrl,
        SweeperIntervalSeconds = s.SweeperIntervalSeconds,
        AssemblyWindowMinutes = s.AssemblyWindowMinutes,
        OrphanThresholdMinutes = s.OrphanThresholdMinutes,
        RetentionDays = s.RetentionDays,
        MaxGroupsPerSweep = s.MaxGroupsPerSweep,
        HasSavedApiKey = !string.IsNullOrEmpty(s.ApiKey),
        HasSavedWebhookSecret = !string.IsNullOrEmpty(s.WebhookSecret),
    };

    /// <summary>True when a webhook secret will be saved after this command.</summary>
    public bool WillHaveWebhookSecret =>
        !string.IsNullOrWhiteSpace(WebhookSecret) || (HasSavedWebhookSecret && !ClearWebhookSecret);
}

public class UpdateSmsGatewaySettingsCommandValidator : AbstractValidator<UpdateSmsGatewaySettingsCommand>
{
    public UpdateSmsGatewaySettingsCommandValidator()
    {
        RuleFor(x => x.BaseUrl)
            .NotEmpty()
            .MaximumLength(500)
            .Must(BeHttpUrl)
            .WithMessage(_ => AppText.Get("The base URL must be an absolute http or https URL."));

        RuleFor(x => x.TimeoutSeconds).InclusiveBetween(1, 120);
        RuleFor(x => x.PollingIntervalSeconds).InclusiveBetween(5, 3600);
        RuleFor(x => x.ApiKey).MaximumLength(128);

        RuleFor(x => x.WebhookPublicUrl)
            .MaximumLength(500)
            .Must(u => string.IsNullOrWhiteSpace(u) || BeHttpUrl(u))
            .WithMessage(_ => AppText.Get("The webhook URL must be an absolute http or https URL, or empty."));
        RuleFor(x => x.WebhookSecret).MaximumLength(256);
        RuleFor(x => x.WebhookSecret)
            .Must((cmd, _) => cmd.WillHaveWebhookSecret)
            .When(x => !string.IsNullOrWhiteSpace(x.WebhookPublicUrl))
            .WithMessage(_ => AppText.Get("A webhook secret is required when a webhook URL is set: the app refuses unsigned webhook calls."));

        RuleFor(x => x.SweeperIntervalSeconds).InclusiveBetween(10, 3600);
        RuleFor(x => x.AssemblyWindowMinutes).InclusiveBetween(1, 1440);
        RuleFor(x => x.OrphanThresholdMinutes)
            .InclusiveBetween(1, 1440)
            .GreaterThanOrEqualTo(x => x.AssemblyWindowMinutes)
            .WithMessage(_ => AppText.Get("The orphan threshold must be at least the assembly window, or parts are deleted before their message can be assembled."));
        RuleFor(x => x.RetentionDays).InclusiveBetween(1, 365);
        RuleFor(x => x.MaxGroupsPerSweep).InclusiveBetween(1, 1000);
    }

    private static bool BeHttpUrl(string? u) =>
        Uri.TryCreate(u, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

public class UpdateSmsGatewaySettingsCommandHandler
    : IRequestHandler<UpdateSmsGatewaySettingsCommand, Result<SmsGatewaySettingsDto>>
{
    private readonly ISmsGatewaySettingsProvider _provider;
    private readonly IPermissionService _permissions;

    public UpdateSmsGatewaySettingsCommandHandler(ISmsGatewaySettingsProvider provider, IPermissionService permissions)
    {
        _provider = provider;
        _permissions = permissions;
    }

    public async ValueTask<Result<SmsGatewaySettingsDto>> Handle(UpdateSmsGatewaySettingsCommand req, CancellationToken ct)
    {
        if (!await _permissions.HasPermissionAsync(Permissions.SmsMessages.UpdateSettings))
            return await Result<SmsGatewaySettingsDto>.FailureAsync(AppText.Get("You do not have permission to change the SMS gateway settings."));

        var current = await _provider.GetAsync(ct);

        var updated = new SmsGatewaySettingsDto
        {
            Id = current.Id,
            BaseUrl = req.BaseUrl.Trim(),
            TimeoutSeconds = req.TimeoutSeconds,
            ApiKey = KeepOrReplace(current.ApiKey, req.ApiKey, req.ClearApiKey),
            EnableInboundPolling = req.EnableInboundPolling,
            PollingIntervalSeconds = req.PollingIntervalSeconds,
            WebhookPublicUrl = string.IsNullOrWhiteSpace(req.WebhookPublicUrl) ? null : req.WebhookPublicUrl.Trim(),
            WebhookSecret = KeepOrReplace(current.WebhookSecret, req.WebhookSecret, req.ClearWebhookSecret),
            SweeperIntervalSeconds = req.SweeperIntervalSeconds,
            AssemblyWindowMinutes = req.AssemblyWindowMinutes,
            OrphanThresholdMinutes = req.OrphanThresholdMinutes,
            RetentionDays = req.RetentionDays,
            MaxGroupsPerSweep = req.MaxGroupsPerSweep,
        };

        // The validator checked the secret against what the page said was saved; check the real value.
        if (updated.WebhookPublicUrl is not null && string.IsNullOrEmpty(updated.WebhookSecret))
            return await Result<SmsGatewaySettingsDto>.FailureAsync(AppText.Get("A webhook secret is required when a webhook URL is set."));

        await _provider.UpdateAsync(updated, ct);
        return await Result<SmsGatewaySettingsDto>.SuccessAsync(await _provider.GetAsync(ct));
    }

    private static string? KeepOrReplace(string? saved, string? entered, bool clear) =>
        clear ? null
        : string.IsNullOrWhiteSpace(entered) ? saved
        : entered.Trim();
}
