using CleanArchitecture.Blazor.Application.Features.SmsMessages.Caching;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.ApplySendEvent;

/// <summary>
/// Applies a send or delivery result reported by the gateway phone (GET /outbox or the webhook)
/// to the outbound message with that reference. Data is true when the message changed.
/// Unknown references and results that would move a message backwards change nothing.
/// </summary>
public record ApplySmsSendEventCommand(SmsSendEventDto Event) : ICacheInvalidatorRequest<Result<bool>>
{
    public IEnumerable<string>? Tags => SmsMessageCacheKey.Tags;
}

public class ApplySmsSendEventCommandHandler : IRequestHandler<ApplySmsSendEventCommand, Result<bool>>
{
    public const string NotDeliveredError = "The network reported the message as not delivered.";

    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IApplicationHubWrapper _hub;
    private readonly ILogger<ApplySmsSendEventCommandHandler> _log;

    public ApplySmsSendEventCommandHandler(
        IApplicationDbContextFactory dbContextFactory,
        IApplicationHubWrapper hub,
        ILogger<ApplySmsSendEventCommandHandler> log)
    {
        _dbContextFactory = dbContextFactory;
        _hub = hub;
        _log = log;
    }

    public async ValueTask<Result<bool>> Handle(ApplySmsSendEventCommand req, CancellationToken ct)
    {
        var e = req.Event;
        if (string.IsNullOrWhiteSpace(e.Reference))
            return await Result<bool>.SuccessAsync(false);

        await using var db = await _dbContextFactory.CreateAsync(ct);

        var message = await db.SmsMessages.FirstOrDefaultAsync(x =>
            x.Direction == SmsDirection.Outbound && x.Reference == e.Reference, ct);
        if (message is null)
        {
            _log.LogDebug("Send event {Id} ({Status}) is for unknown reference {Reference}; ignored.",
                e.Id, e.Status, e.Reference);
            return await Result<bool>.SuccessAsync(false);
        }

        if (!Apply(message, e.Status, e.Error, InboundSmsAssembler.ToUtc(e.Ts)))
            return await Result<bool>.SuccessAsync(false);

        message.AddDomainEvent(new SmsMessageUpdatedEvent(message));
        await db.SaveChangesAsync(ct);

        try
        {
            await _hub.SmsStatusChanged(new SmsStatusChangedPayload(message.Id, message.Status.ToString()));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Broadcast SmsStatusChanged failed for SMS id={Id}", message.Id);
        }

        return await Result<bool>.SuccessAsync(true);
    }

    /// <summary>
    /// Moves <paramref name="message"/> to the status the gateway reported, when that is a step forward:
    /// Queued / Accepted / Unknown → Sent | Failed → Delivered | Failed (not delivered).
    /// Delivered and Failed are final. "queued" changes nothing: the send itself already recorded it.
    /// </summary>
    public static bool Apply(SmsMessage message, string? status, string? error, DateTime atUtc)
    {
        if (message.Direction != SmsDirection.Outbound) return false;

        var pending = message.Status is SmsStatus.Queued or SmsStatus.Accepted or SmsStatus.Unknown;
        var open = pending || message.Status == SmsStatus.Sent;

        switch (status?.ToLowerInvariant())
        {
            case "sent" when pending:
                message.Status = SmsStatus.Sent;
                message.SentAt = atUtc;
                message.Error = null;
                return true;

            case "failed" when pending:
                message.Status = SmsStatus.Failed;
                message.Error = Truncate(error ?? "The phone could not send the message.");
                return true;

            case "delivered" when open:
                message.Status = SmsStatus.Delivered;
                message.SentAt ??= atUtc;
                message.DeliveredAt = atUtc;
                message.Error = null;
                return true;

            case "undelivered" when open:
                message.Status = SmsStatus.Failed;
                message.Error = Truncate(error ?? NotDeliveredError);
                return true;

            default:
                return false;
        }
    }

    private static string Truncate(string s) => s.Length > 1024 ? s[..1024] : s;
}
