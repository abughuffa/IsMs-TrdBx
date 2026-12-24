using System.Text.RegularExpressions;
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
            return await Result<SendSmsResult>.FailureAsync($"'{sms.To}' is not a valid phone number.");

        var reference = string.IsNullOrWhiteSpace(sms.Reference) ? Guid.NewGuid().ToString("N") : sms.Reference.Trim();
        if (await db.SmsMessages.AnyAsync(x => x.Reference == reference, ct))
            return await Result<SendSmsResult>.FailureAsync($"Reference '{reference}' is already in use.");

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
                ? $"SMS id {sms.RetryOfId} has already been resent."
                : $"Reference '{reference}' is already in use.");
        }

        // Phase 2: hand it to the gateway.
        SendSmsResult? result = null;
        try
        {
            result = await gateway.SendAsync(to, sms.Body, sms.SimSlot, reference, ct);
            item.GatewayId = string.IsNullOrWhiteSpace(result.Id) ? null : result.Id;
            item.Status = MapStatus(result.Status);
            item.Error = item.Status == SmsStatus.Failed
                ? result.Error ?? "The gateway refused the message."
                : result.Error;
            if (item.Status is SmsStatus.Accepted or SmsStatus.Sent)
                item.SentAt = DateTime.UtcNow;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // We cannot tell whether the phone got it; Unknown can be checked and resent.
            item.Status = SmsStatus.Unknown;
            item.Error = "Cancelled while sending; check the gateway before resending.";
        }
        catch (Exception ex)
        {
            log.LogError(ex, "SMS send failed for reference={Reference}", reference);
            item.Status = SmsStatus.Failed;
            item.Error = ex.Message;
        }

        if (item.Error?.Length > 1024)
            item.Error = item.Error[..1024];

        // Phase 3: store the outcome. Not cancellable: the gateway has already been called.
        try
        {
            item.AddDomainEvent(new SmsMessageUpdatedEvent(item));
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The row stays Queued; Resend allows a Queued row once it is old enough.
            log.LogError(ex, "Failed to store the outcome ({Status}) of SMS reference={Reference}", item.Status, reference);
        }

        try
        {
            await hub.SmsStatusChanged(new SmsStatusChangedPayload(item.Id, item.Status.ToString()));
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Broadcast SmsStatusChanged failed for SMS id={Id}", item.Id);
        }

        return item.Status switch
        {
            SmsStatus.Accepted or SmsStatus.Sent => await Result<SendSmsResult>.SuccessAsync(result!),
            SmsStatus.Failed => await Result<SendSmsResult>.FailureAsync($"SMS not sent: {item.Error}"),
            _ => await Result<SendSmsResult>.FailureAsync(
                $"The gateway gave an unexpected status ({result?.Status ?? "none"}). Check the phone before resending."),
        };
    }

    /// <summary>The gateway's "queued" means the phone accepted the message; there are no delivery reports yet.</summary>
    public static SmsStatus MapStatus(string? status) => status?.ToLowerInvariant() switch
    {
        "queued" => SmsStatus.Accepted,
        "sent" => SmsStatus.Sent,
        "failed" => SmsStatus.Failed,
        _ => SmsStatus.Unknown
    };
}
