using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.ApplySendEvent;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using Mediator;

namespace CleanArchitecture.Blazor.Server.UI.Endpoints;

/// <summary>
/// POST /api/sms/webhook: the gateway phone pushes each inbound SMS here, and each change of a sent
/// message's status (those carry "type": "status").
/// The endpoint needs no login, so every call must carry an X-Signature header: the hex
/// HMAC-SHA256 of the body, keyed with the webhook secret saved on the SMS Gateway Settings page.
/// Without a saved secret the endpoint refuses every call, and inbound SMS arrive by polling only.
/// </summary>
public static class SmsWebhookEndpoints
{
    public const string Path = "/api/sms/webhook";

    /// <summary>A whole long SMS with headroom; anything bigger is not a gateway payload.</summary>
    private const int MaxBodyBytes = 64 * 1024;

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static IEndpointRouteBuilder MapSmsWebhook(this IEndpointRouteBuilder app)
    {
        app.MapPost(Path, async (
            HttpRequest req,
            ISmsGatewaySettingsProvider settings,
            IMediator mediator,
            ILoggerFactory lf,
            CancellationToken ct) =>
        {
            var log = lf.CreateLogger("SmsWebhook");

            if (req.ContentLength is > MaxBodyBytes)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            var cfg = await settings.GetAsync(ct);
            if (string.IsNullOrWhiteSpace(cfg.WebhookSecret))
            {
                log.LogWarning("Rejected SMS webhook: no webhook secret is saved, so calls cannot be verified.");
                return Results.Unauthorized();
            }

            string raw;
            using (var reader = new StreamReader(req.Body, Encoding.UTF8))
            {
                var buffer = new char[MaxBodyBytes + 1];
                var read = await reader.ReadBlockAsync(buffer.AsMemory(), ct);
                if (read > MaxBodyBytes)
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                raw = new string(buffer, 0, read);
            }

            if (!VerifyHmac(raw, cfg.WebhookSecret, req.Headers["X-Signature"].ToString()))
            {
                log.LogWarning("Rejected SMS webhook: bad signature.");
                return Results.Unauthorized();
            }

            InboundPayload? payload;
            StatusPayload? status = null;
            try
            {
                using var doc = JsonDocument.Parse(raw);
                var isStatus = doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("type", out var type)
                    && type.ValueKind == JsonValueKind.String
                    && type.GetString() == "status";
                if (isStatus)
                {
                    status = doc.RootElement.Deserialize<StatusPayload>(JsonOpts);
                    payload = null;
                }
                else
                {
                    payload = doc.RootElement.Deserialize<InboundPayload>(JsonOpts);
                }
            }
            catch (JsonException ex)
            {
                log.LogWarning(ex, "Bad SMS webhook payload.");
                return Results.BadRequest();
            }

            if (status is not null)
            {
                if (string.IsNullOrWhiteSpace(status.Reference) || string.IsNullOrWhiteSpace(status.Status))
                    return Results.BadRequest();

                var applied = await mediator.Send(new ApplySmsSendEventCommand(
                    new SmsSendEventDto(status.Id, status.Reference, status.Status, status.Error, status.Ts)), ct);

                return applied.Succeeded
                    ? Results.Ok(new { applied = applied.Data })
                    : Results.StatusCode(StatusCodes.Status500InternalServerError);
            }

            if (payload is null || string.IsNullOrWhiteSpace(payload.From))
                return Results.BadRequest();

            var result = await mediator.Send(new PersistInboundSmsCommand(new InboundSmsDto(
                GatewayId: payload.Id,
                From: payload.From,
                Body: payload.Body ?? "",
                Ts: payload.Ts,
                SimSlot: payload.SimSlot,
                ConcatRef: payload.ConcatRef,
                PartNumber: payload.PartNumber,
                TotalParts: payload.TotalParts)), ct);

            // A failure tells the gateway to retry; the poller is the second chance either way.
            return result.Succeeded
                ? Results.Ok(new { stored = result.Data })
                : Results.StatusCode(StatusCodes.Status500InternalServerError);
        })
        .AllowAnonymous()
        .DisableAntiforgery()
        .WithName("SmsWebhook");

        return app;
    }

    private static bool VerifyHmac(string body, string key, string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var computed = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(body));
        byte[] given;
        try { given = Convert.FromHexString(hex.Trim()); }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(computed, given);
    }

    /// <summary>A sent message's new status: { type: "status", id, reference, status, error?, ts }.</summary>
    public record StatusPayload(long Id, string Reference, string Status, string? Error, long Ts);

    public record InboundPayload(
        long Id,
        string From,
        string? Body,
        long Ts,
        int? SimSlot = null,
        [property: JsonPropertyName("refNumber")] int? ConcatRef = null,
        [property: JsonPropertyName("partNumber")] int? PartNumber = null,
        [property: JsonPropertyName("totalParts")] int? TotalParts = null);
}
