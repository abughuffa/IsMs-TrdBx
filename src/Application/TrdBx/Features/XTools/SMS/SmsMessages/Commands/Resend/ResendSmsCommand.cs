using CleanArchitecture.Blazor.Application.Features.SmsMessages.Caching;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.SendAndPersist;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.Resend;

/// <summary>
/// Sends a failed outbound SMS again as a new message linked to it (RetryOfId), so the record of
/// the first attempt stays as it was. A message can be resent once; resend the retry if it fails too.
/// </summary>
public class ResendSmsCommand : ICacheInvalidatorRequest<Result<SendSmsResult>>
{
    /// <summary>Primary key of the SmsMessage to resend.</summary>
    public int Id { get; set; }

    /// <summary>Optional: a corrected body. Null keeps the original.</summary>
    public string? OverrideBody { get; set; }

    /// <summary>Optional: a corrected recipient. Null keeps the original.</summary>
    public string? OverrideTo { get; set; }

    /// <summary>Optional: another SIM slot. Null keeps the original.</summary>
    public int? OverrideSimSlot { get; set; }

    public IEnumerable<string>? Tags => SmsMessageCacheKey.Tags;
}

public class ResendSmsCommandHandler : IRequestHandler<ResendSmsCommand, Result<SendSmsResult>>
{
    /// <summary>A message still Queued after this long never got its outcome stored, and may be resent.</summary>
    public static readonly TimeSpan StuckQueuedAfter = TimeSpan.FromMinutes(10);

    private readonly ISmsGatewayClient _gateway;
    private readonly IApplicationDbContextFactory _dbFactory;
    private readonly IApplicationHubWrapper _hub;
    private readonly IPermissionService _permissions;
    private readonly ILogger<ResendSmsCommandHandler> _log;

    public ResendSmsCommandHandler(
        ISmsGatewayClient gateway,
        IApplicationDbContextFactory dbFactory,
        IApplicationHubWrapper hub,
        IPermissionService permissions,
        ILogger<ResendSmsCommandHandler> log)
    {
        _gateway = gateway;
        _dbFactory = dbFactory;
        _hub = hub;
        _permissions = permissions;
        _log = log;
    }

    /// <summary>Whether the message may be resent, judged from its row; the database has the final say.</summary>
    public static bool CanResend(SmsDirection direction, SmsStatus status, DateTime? lastChangedUtc, DateTime nowUtc) =>
        direction == SmsDirection.Outbound &&
        (status is SmsStatus.Failed or SmsStatus.Unknown ||
         (status == SmsStatus.Queued && lastChangedUtc is { } changed && nowUtc - changed >= StuckQueuedAfter));

    public async ValueTask<Result<SendSmsResult>> Handle(ResendSmsCommand req, CancellationToken ct)
    {
        if (!await _permissions.HasPermissionAsync(Permissions.SmsMessages.Send))
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("You do not have permission to send SMS."));

        await using var db = await _dbFactory.CreateAsync(ct);

        var original = await db.SmsMessages.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.Id, ct);
        if (original is null)
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("SMS id {0} not found.", req.Id));

        if (!CanResend(original.Direction, original.Status, original.LastModifiedAt ?? original.CreatedAt, DateTime.UtcNow))
            return await Result<SendSmsResult>.FailureAsync(
                AppText.Get("SMS id {0} is {1}; only outbound messages that failed, have an unknown status, or are stuck in Queued can be resent.", req.Id, original.Status));

        var retry = await db.SmsMessages.AsNoTracking()
            .Where(x => x.RetryOfId == req.Id)
            .Select(x => new { x.Id })
            .FirstOrDefaultAsync(ct);
        if (retry is not null)
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("SMS id {0} was already resent as SMS id {1}.", req.Id, retry.Id));

        // The unique index on RetryOfId stops a second, simultaneous resend.
        return await OutboundSmsSender.SendAsync(db, _gateway, _hub, _log,
            new OutboundSms(
                To: req.OverrideTo ?? original.To,
                Body: req.OverrideBody ?? original.Body,
                SimSlot: req.OverrideSimSlot ?? original.SimSlot,
                RetryOfId: original.Id),
            ct);
    }
}
