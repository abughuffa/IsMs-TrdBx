using System.Text.RegularExpressions;
using CleanArchitecture.Blazor.Application.Common.ExceptionHandlers;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Domain.Enums;
using EntityFramework.Exceptions.Common;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.SendAndPersist;

/// <summary>An SMS to send. <see cref="RetryOfId"/> is set by Resend.</summary>
public sealed record OutboundSms(string To, string Body, int SimSlot, string? Reference = null, int? RetryOfId = null);

/// <summary>
/// The one way SMS are sent: store the message as Queued, hand it to the gateway, store the outcome.
/// Used by Send, Resend and the tracking units' Send config.
/// The result succeeds only when the gateway accepted the message.
/// </summary>
public static partial class OutboundSmsSender
{
    public const int MaxBodyLength = 1600;
    public const int MaxSimSlot = 1;

    [GeneratedRegex(@"^\+?[0-9]{3,15}$")]
    private static partial Regex PhoneNumberPattern();

    /// <summary>Removes spaces, dashes, dots and brackets people type in phone numbers.</summary>
    public static string NormalizeNumber(string? number) =>
        new string((number ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '(' or ')' or '.')).ToArray());

    /// <summary>Digits with an optional leading +, 3 to 15 digits (E.164 allows at most 15).</summary>
    public static bool IsValidNumber(string? number) => PhoneNumberPattern().IsMatch(NormalizeNumber(number));

    public static async Task<Result<SendSmsResult>> SendAsync(
        IApplicationDbContext db,
        ISmsGatewayClient gateway,
        IApplicationHubWrapper hub,
        ILogger log,
        OutboundSms sms,
        CancellationToken ct)
    {
        var to = NormalizeNumber(sms.To);
        if (!IsValidNumber(to))
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("'{0}' is not a valid phone number.", sms.To));

        var reference = string.IsNullOrWhiteSpace(sms.Reference) ? Guid.NewGuid().ToString("N") : sms.Reference.Trim();
        if (await db.SmsMessages.AnyAsync(x => x.Reference == reference, ct))
            return await Result<SendSmsResult>.FailureAsync(AppText.Get("Reference '{0}' is already in use.", reference));

        // Phase 1: store it as Queued, so it is on record even if the app stops mid-send.
        var item = new SmsMessage
        {
            Direction = SmsDirection.Outbound,
            To = to,
            Body = sms.Body,
            SimSlot = sms.SimSlot,
            Reference = reference,
            RetryOfId = sms.RetryOfId,
            Status = SmsStatus.Queued,
        };

        try
        {
            item.AddDomainEvent(new SmsMessageCreatedEvent(item));
            db.SmsMessages.Add(item);
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            return await Result<SendSmsResult>.FailureAsync(sms.RetryOfId is not null
                ? AppText.Get("SMS id {0} has already been resent.", sms.RetryOfId)
                : AppText.Get("Reference '{0}' is already in use.", reference));
        }

        // Phase 2: hand it to the gateway. The outcome is kept in locals, not on the tracked row:
        // Phase 3 writes it only if no send/delivery report got there first.
        SendSmsResult? result = null;
        string? gatewayId = null;
        SmsStatus status;
        string? error;
        DateTime? sentAt = null;
        try
        {
            result = await gateway.SendAsync(to, sms.Body, sms.SimSlot, reference, ct);
            gatewayId = string.IsNullOrWhiteSpace(result.Id) ? null : result.Id;
            status = MapStatus(result.Status);
            error = status == SmsStatus.Failed
                ? result.Error ?? "The gateway refused the message."
                : result.Error;
            if (status is SmsStatus.Accepted or SmsStatus.Sent)
                sentAt = DateTime.UtcNow;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // We cannot tell whether the phone got it; Unknown can be checked and resent.
            status = SmsStatus.Unknown;
            error = "Cancelled while sending; check the gateway before resending.";
        }
        catch (Exception ex) when (MayHaveReachedThePhone(ex))
        {
            // A timeout or an unreadable reply: the phone may well have taken the message.
            // Unknown, not Failed, so its later sent/delivered report still applies.
            log.LogWarning("SMS send outcome unknown for reference={Reference}: {Error}", reference, ex.Message);
            status = SmsStatus.Unknown;
            error = $"{ex.Message} The phone may have sent it; check before resending.";
        }
        catch (SmsGatewayException ex)
        {
            // Gateway down, slow or refusing: the message says it all, no stack trace.
            log.LogWarning("SMS send failed for reference={Reference}: {Error}", reference, ex.Message);
            status = SmsStatus.Failed;
            error = ex.Message;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "SMS send failed for reference={Reference}", reference);
            status = SmsStatus.Failed;
            error = ex.Message;
        }

        if (error?.Length > 1024)
            error = error[..1024];

        // Phase 3: store the outcome, but only while the row is still Queued. A send/delivery
        // report (webhook or /outbox) may have been applied in the meantime by another DbContext;
        // it is newer than the /send reply and must not be overwritten. Not cancellable: the
        // gateway has already been called.
        var final = new Outcome(status, error, gatewayId);
        try
        {
            var now = DateTime.UtcNow;
            var stored = await db.SmsMessages
                .Where(x => x.Id == item.Id && x.Status == SmsStatus.Queued)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(x => x.Status, status)
                    .SetProperty(x => x.Error, error)
                    .SetProperty(x => x.GatewayId, gatewayId)
                    .SetProperty(x => x.SentAt, sentAt)
                    .SetProperty(x => x.LastModifiedAt, now), CancellationToken.None);

            if (stored == 0)
            {
                // A report got there first: keep its status, only fill in the gateway id.
                if (gatewayId is not null)
                {
                    await db.SmsMessages
                        .Where(x => x.Id == item.Id && x.GatewayId == null)
                        .ExecuteUpdateAsync(u => u.SetProperty(x => x.GatewayId, gatewayId), CancellationToken.None);
                }
                final = await db.SmsMessages.AsNoTracking()
                    .Where(x => x.Id == item.Id)
                    .Select(x => new Outcome(x.Status, x.Error, x.GatewayId))
                    .FirstAsync(CancellationToken.None);
                log.LogInformation("SMS reference={Reference} was already {Status} when its /send reply was stored; kept that.",
                    reference, final.Status);
            }
        }
        catch (Exception ex)
        {
            // The row stays Queued; Resend allows a Queued row once it is old enough.
            log.LogError(ex, "Failed to store the outcome ({Status}) of SMS reference={Reference}", status, reference);
        }

        try
        {
            await hub.SmsStatusChanged(new SmsStatusChangedPayload(item.Id, final.Status.ToString()));
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Broadcast SmsStatusChanged failed for SMS id={Id}", item.Id);
        }

        return final.Status switch
        {
            SmsStatus.Accepted or SmsStatus.Sent or SmsStatus.Delivered => await Result<SendSmsResult>.SuccessAsync(
                result ?? new SendSmsResult(final.GatewayId ?? reference, final.Status.ToString().ToLowerInvariant(), reference, null)),
            SmsStatus.Failed => await Result<SendSmsResult>.FailureAsync(AppText.Get("SMS not sent: {0}", AppText.Get(final.Error ?? string.Empty))),
            _ => await Result<SendSmsResult>.FailureAsync(final.Error is { Length: > 0 }
                ? AppText.Get("SMS outcome unknown: {0}", AppText.Get(final.Error))
                : AppText.Get("The gateway gave an unexpected status ({0}). Check the phone before resending.", result?.Status ?? AppText.Get("none"))),
        };
    }

    private sealed record Outcome(SmsStatus Status, string? Error, string? GatewayId);

    /// <summary>
    /// True when the request may have reached the phone even though no usable reply came back:
    /// the HTTP timeout fired, or the phone answered with a body we could not read.
    /// </summary>
    private static bool MayHaveReachedThePhone(Exception ex) =>
        ex is SmsGatewayException { InnerException: OperationCanceledException or System.Text.Json.JsonException };

    /// <summary>The gateway's "queued" means the phone accepted the message; there are no delivery reports yet.</summary>
    public static SmsStatus MapStatus(string? status) => status?.ToLowerInvariant() switch
    {
        "queued" => SmsStatus.Accepted,
        "sent" => SmsStatus.Sent,
        "failed" => SmsStatus.Failed,
        _ => SmsStatus.Unknown
    };
}
