using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;

[Description("SmsMessages")]
public class SmsMessageDto
{
    [Display(Name = "Id")] public int Id { get; set; }
    public string To { get; set; } = null!;
    public string? From { get; set; }
    public string Body { get; set; } = null!;
    public int SimSlot { get; set; }
    /// <summary>Our id for an outbound message, sent to the gateway.</summary>
    public string? Reference { get; set; }
    /// <summary>The gateway's id: returned by /send, or given by /inbox and the webhook.</summary>
    public string? GatewayId { get; set; }
    public SmsDirection Direction { get; set; } = SmsDirection.Outbound;
    public SmsStatus Status { get; set; } = SmsStatus.Queued;
    public string? Error { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? ReceivedAt { get; set; }
    /// <summary>The message this one retried, when it was made by Resend.</summary>
    public int? RetryOfId { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }
}

/// <summary>One inbound SMS (or part of a long one) from the gateway's webhook or inbox.</summary>
public sealed record InboundSmsDto(
    long GatewayId,
    string From,
    string Body,
    long Ts,
    int? SimSlot = null,
    int? ConcatRef = null,
    int? PartNumber = null,
    int? TotalParts = null);

// Hub payloads go to every signed-in user, so they carry ids only: pages that may show
// the message load it through the permission-checked queries.

/// <summary>An inbound SMS was stored.</summary>
public sealed record SmsReceivedPayload(int Id);

/// <summary>An outbound SMS changed status.</summary>
public sealed record SmsStatusChangedPayload(int Id, string Status);

/// <summary>
/// Response of GET /status on the Android SMS Gateway.
/// Mirrors: { "mode": "WIFI", "uptimeSec": 123, "simReady": true, "sentCount": 4, "receivedCount": 9 }
/// </summary>
public sealed record SmsGatewayStatusDto(
    string Mode,
    long UptimeSec,
    bool SimReady,
    int SentCount,
    int ReceivedCount,
    int SchemaVersion = 0); // 0 = old gateway, no field emitted

/// <summary>Connection values to try, for testing settings before they are saved.</summary>
public sealed record SmsGatewayConnection(string BaseUrl, string? ApiKey, int TimeoutSeconds);

/// <summary>
/// Response of POST /send on the Android SMS Gateway.
/// Mirrors: { "id": "...", "status": "queued", "reference": "my-ref", "error": null }
/// status is one of "queued" | "sent" | "failed".
/// </summary>
public record SendSmsResult(
    string Id,
    string Status,
    string? Reference = null,
    string? Error = null);

/// <summary>
/// One row from GET /inbox?since=&amp;limit=, ordered by id.
/// Mirrors: { "id": 42, "from": "+123", "body": "hi", "ts": 1699999999999,
///            "simSlot": 1, "concatRef": 7, "partNumber": 1, "totalParts": 2 }
/// Note: /inbox calls the reference "concatRef"; the webhook payload calls it "refNumber".
/// </summary>
public sealed record SmsInboxItemDto(
    long Id,
    string From,
    string Body,
    long Ts,
    int? SimSlot = null,
    int? ConcatRef = null,
    int? PartNumber = null,
    int? TotalParts = null);

/// <summary>
/// One row from GET /outbox?since=&amp;limit=, ordered by id: a change of an outbound message's status.
/// Mirrors: { "id": 7, "reference": "my-ref", "status": "delivered", "error": null, "ts": 1699999999999 }
/// status is one of "queued" | "sent" | "failed" | "delivered" | "undelivered".
/// The webhook pushes the same fields with "type": "status".
/// </summary>
public sealed record SmsSendEventDto(
    long Id,
    string Reference,
    string Status,
    string? Error,
    long Ts);
