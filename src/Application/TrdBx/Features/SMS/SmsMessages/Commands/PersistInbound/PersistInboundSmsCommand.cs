using CleanArchitecture.Blazor.Application.Features.SmsMessages.Caching;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using EntityFramework.Exceptions.Common;
using Microsoft.EntityFrameworkCore;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;

/// <summary>
/// Stores one inbound SMS, or one part of a long SMS, from the gateway's webhook or inbox.
/// Data is true when something new was stored, false for a duplicate.
/// A failure (or an exception) means nothing was stored and the caller should try again.
/// </summary>
public record PersistInboundSmsCommand(InboundSmsDto Sms) : ICacheInvalidatorRequest<Result<bool>>
{
    public IEnumerable<string>? Tags => SmsMessageCacheKey.Tags;
}

public class PersistInboundSmsCommandHandler : IRequestHandler<PersistInboundSmsCommand, Result<bool>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly ISmsGatewaySettingsProvider _settings;
    private readonly IApplicationHubWrapper _hub;
    private readonly ILogger<PersistInboundSmsCommandHandler> _log;

    public PersistInboundSmsCommandHandler(
        IApplicationDbContextFactory dbContextFactory,
        ISmsGatewaySettingsProvider settings,
        IApplicationHubWrapper hub,
        ILogger<PersistInboundSmsCommandHandler> log)
    {
        _dbContextFactory = dbContextFactory;
        _settings = settings;
        _hub = hub;
        _log = log;
    }

    public async ValueTask<Result<bool>> Handle(PersistInboundSmsCommand req, CancellationToken ct)
    {
        var s = req.Sms;
        if (string.IsNullOrWhiteSpace(s.From))
            return await Result<bool>.FailureAsync(AppText.Get("The sender is missing."));

        if (s.TotalParts > InboundSmsAssembler.MaxParts)
        {
            // Not retryable: report it as handled so the poller moves on, and log it loudly.
            _log.LogError("Inbound SMS gatewayId={Id} from={From} has {N} parts (limit {Max}); not stored.",
                s.GatewayId, s.From, s.TotalParts, InboundSmsAssembler.MaxParts);
            return await Result<bool>.SuccessAsync(false);
        }

        await using var db = await _dbContextFactory.CreateAsync(ct);

        return InboundSmsAssembler.IsMultipart(s)
            ? await PersistPartAsync(db, s, ct)
            : await PersistSingleAsync(db, s, ct);
    }

    private async Task<Result<bool>> PersistSingleAsync(IApplicationDbContext db, InboundSmsDto s, CancellationToken ct)
    {
        var gatewayId = s.GatewayId.ToString();
        var receivedAt = InboundSmsAssembler.ToUtc(s.Ts);

        var already = await db.SmsMessages.AnyAsync(x =>
            x.Direction == SmsDirection.Inbound &&
            x.GatewayId == gatewayId &&
            x.ReceivedAt == receivedAt, ct);
        if (already) return await Result<bool>.SuccessAsync(false);

        var body = s.Body ?? string.Empty;
        var entity = new SmsMessage
        {
            Direction = SmsDirection.Inbound,
            From = s.From,
            To = "self",
            Body = body.Length > InboundSmsAssembler.MaxBodyLength ? body[..InboundSmsAssembler.MaxBodyLength] : body,
            GatewayId = gatewayId,
            SimSlot = InboundSmsAssembler.SimSlotOrZero(s.SimSlot),
            ReceivedAt = receivedAt,
            Status = SmsStatus.Received,
        };

        try
        {
            entity.AddDomainEvent(new SmsMessageCreatedEvent(entity));
            db.SmsMessages.Add(entity);
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            return await Result<bool>.SuccessAsync(false); // the webhook and the poller raced; the other one stored it
        }

        await PublishAsync(entity);
        return await Result<bool>.SuccessAsync(true);
    }

    private async Task<Result<bool>> PersistPartAsync(IApplicationDbContext db, InboundSmsDto s, CancellationToken ct)
    {
        var concatRef = s.ConcatRef!.Value;
        var part = s.PartNumber!.Value;
        var total = s.TotalParts!.Value;

        if (await db.SmsInboundParts.AnyAsync(p => p.GatewayId == s.GatewayId && p.Ts == s.Ts, ct))
        {
            _log.LogDebug("Duplicate part gatewayId={Id}; skipping.", s.GatewayId);
            return await Result<bool>.SuccessAsync(false);
        }

        db.SmsInboundParts.Add(new SmsInboundPart
        {
            From = s.From,
            ConcatRef = concatRef,
            PartNumber = part,
            TotalParts = total,
            Body = s.Body ?? string.Empty,
            GatewayId = s.GatewayId,
            Ts = s.Ts,
            SimSlot = InboundSmsAssembler.SimSlotOrZero(s.SimSlot),
            CreatedAt = DateTime.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            return await Result<bool>.SuccessAsync(false);
        }

        var settings = await _settings.GetAsync(ct);
        var window = TimeSpan.FromMinutes(Math.Max(1, settings.AssemblyWindowMinutes));

        var assembled = await InboundSmsAssembler.TryAssembleAsync(db, s.From, concatRef, total, s.Ts, window, _log, ct);
        if (assembled is not null)
            await PublishAsync(assembled);

        return await Result<bool>.SuccessAsync(true);
    }

    private async Task PublishAsync(SmsMessage entity)
    {
        try
        {
            await _hub.SmsReceived(new SmsReceivedPayload(entity.Id));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Broadcast SmsReceived failed for SMS id={Id}", entity.Id);
        }
    }
}
