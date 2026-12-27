using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Caching;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.SendAndPersist;

/// <summary>Sends an SMS through the gateway and keeps it in SmsMessages.</summary>
public class SendAndPersistSmsCommand : ICacheInvalidatorRequest<Result<SendSmsResult>>
{
    [Display(Name = "To")] public string To { get; set; } = string.Empty;
    [Display(Name = "Body")] public string Body { get; set; } = string.Empty;
    [Display(Name = "SimSlot")] public int SimSlot { get; set; }
    public string? Reference { get; set; }

    public IEnumerable<string>? Tags => SmsMessageCacheKey.Tags;
}

public class SendAndPersistSmsCommandHandler : IRequestHandler<SendAndPersistSmsCommand, Result<SendSmsResult>>
{
    private readonly ISmsGatewayClient _gateway;
    private readonly IApplicationDbContextFactory _dbFactory;
    private readonly IApplicationHubWrapper _hub;
    private readonly IPermissionService _permissions;
    private readonly ILogger<SendAndPersistSmsCommandHandler> _log;

    public SendAndPersistSmsCommandHandler(
        ISmsGatewayClient gateway,
        IApplicationDbContextFactory dbFactory,
        IApplicationHubWrapper hub,
        IPermissionService permissions,
        ILogger<SendAndPersistSmsCommandHandler> log)
    {
        _gateway = gateway;
        _dbFactory = dbFactory;
        _hub = hub;
        _permissions = permissions;
        _log = log;
    }

    public async ValueTask<Result<SendSmsResult>> Handle(SendAndPersistSmsCommand req, CancellationToken ct)
    {
        if (!await _permissions.HasPermissionAsync(Permissions.SmsMessages.Send))
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("You do not have permission to send SMS."));

        await using var db = await _dbFactory.CreateAsync(ct);
        return await OutboundSmsSender.SendAsync(db, _gateway, _hub, _log,
            new OutboundSms(req.To, req.Body, req.SimSlot, req.Reference), ct);
    }
}
