using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CleanArchitecture.Blazor.Application.Common.ExceptionHandlers;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using Microsoft.Extensions.Logging;

namespace CleanArchitecture.Blazor.Infrastructure.Services;

/// <summary>
/// HTTP client for the physical SMS gateway device.
///
/// All failure modes are normalised into <see cref="SmsGatewayException"/> so
/// that <c>SmsGatewayExceptionHandler&lt;,&gt;</c> can produce user-friendly
/// results without leaking HttpClient / socket / JSON details up the stack.
///
/// Exception contract:
///   • Non-success HTTP status       → SmsGatewayException (with StatusCode + Operation)
///   • Transport failure (DNS/TLS)   → SmsGatewayException (wrapping HttpRequestException)
///   • Timeout (per request)         → SmsGatewayException (wrapping OperationCanceledException)
///   • Malformed JSON response       → SmsGatewayException (wrapping JsonException)
///   • Caller-initiated cancellation → OperationCanceledException (rethrown untouched)
///   • Business-level "failed" reply → SendSmsResult with Status="failed" (not an exception)
///
/// The shared <see cref="HttpClient"/> is never changed: HttpClient refuses new BaseAddress /
/// Timeout values after its first request, and its default headers are not thread-safe. Each call
/// builds its own request with an absolute URI and its own X-Api-Key header, and applies the
/// configured timeout with a linked CancellationTokenSource.
/// </summary>
public class SmsGatewayClient : ISmsGatewayClient
{
    private readonly HttpClient _http;
    private readonly ISmsGatewaySettingsProvider _provider;
    private readonly ISmsGatewaySettingsCache _cache;
    private readonly ILogger<SmsGatewayClient> _log;

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public SmsGatewayClient(
        HttpClient http,
        ISmsGatewaySettingsProvider provider,
        ISmsGatewaySettingsCache cache,
        ILogger<SmsGatewayClient> log)
    {
        _http = http;
        _provider = provider;
        _cache = cache;
        _log = log;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Configuration
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>Where and how to call the gateway for one request.</summary>
    private sealed record Target(Uri BaseUri, string? ApiKey, TimeSpan Timeout)
    {
        public HttpRequestMessage Request(HttpMethod method, string path, object? json = null)
        {
            var req = new HttpRequestMessage(method, new Uri(BaseUri, path));
            if (!string.IsNullOrWhiteSpace(ApiKey))
                req.Headers.Add("X-Api-Key", ApiKey);
            if (json is not null)
                req.Content = JsonContent.Create(json, options: JsonOpts);
            return req;
        }
    }

    private async Task<Target> ResolveAsync(CancellationToken ct, SmsGatewayConnection? connection = null)
    {
        if (connection is null)
        {
            // Prefer the cache; fall back to the provider (which also seeds it).
            var saved = _cache.Current ?? await _provider.GetAsync(ct).ConfigureAwait(false);
            if (saved is null)
            {
                throw new SmsGatewayException(
                    "SMS gateway settings are not configured.",
                    operation: "ApplyConfig");
            }
            connection = new SmsGatewayConnection(saved.BaseUrl, saved.ApiKey, saved.TimeoutSeconds);
        }
        var s = connection;

        if (string.IsNullOrWhiteSpace(s.BaseUrl))
        {
            throw new SmsGatewayException(
                "SMS gateway Base URL is empty.",
                operation: "ApplyConfig");
        }

        if (!Uri.TryCreate(s.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            throw new SmsGatewayException(
                $"SMS gateway Base URL '{s.BaseUrl}' is not a valid absolute URI.",
                operation: "ApplyConfig");
        }

        var timeout = TimeSpan.FromSeconds(s.TimeoutSeconds > 0 ? s.TimeoutSeconds : 30);
        return new Target(baseUri, s.ApiKey, timeout);
    }

    /// <summary>A token that fires when the caller cancels or the configured timeout passes.</summary>
    private static CancellationTokenSource TimeoutSource(Target target, CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(target.Timeout);
        return cts;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Public API
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<SmsGatewayStatusDto> GetStatusAsync(SmsGatewayConnection? connection = null, CancellationToken ct = default)
    {
        var target = await ResolveAsync(ct, connection).ConfigureAwait(false);

        return await SendAsync<SmsGatewayStatusDto>(
            target,
            operation: "GetStatus",
            request: () => target.Request(HttpMethod.Get, "/status"),
            ct).ConfigureAwait(false);
    }

    public async Task<SendSmsResult> SendAsync(
        string to, string body, int simSlot, string? reference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(to))
            throw new ArgumentException("Recipient number is required.", nameof(to));
        if (string.IsNullOrWhiteSpace(body))
            throw new ArgumentException("Message body is required.", nameof(body));

        var target = await ResolveAsync(ct).ConfigureAwait(false);

        var payload = new
        {
            to,
            body,
            simSlot,
            reference = string.IsNullOrWhiteSpace(reference) ? null : reference,
        };

        using var cts = TimeoutSource(target, ct);
        var token = cts.Token;
        try
        {
            using var req = target.Request(HttpMethod.Post, "/send", payload);
            using var resp = await _http.SendAsync(req, token).ConfigureAwait(false);

            // Business-level rejection: the gateway understood us but refused.
            // These are *not* transport errors — return a result, don't throw.
            if (resp.StatusCode is HttpStatusCode.BadRequest
                                or HttpStatusCode.BadGateway
                                or HttpStatusCode.ServiceUnavailable)
            {
                var problem = await TryReadAsync<ErrorResponse>(resp, token).ConfigureAwait(false);
                // 400 sends { error: "bad_request", detail: "<why>" }; 502 sends a /send
                // response whose "error" is the reason. Prefer the detail when there is one.
                var msg = problem?.Detail
                       ?? problem?.Error
                       ?? $"Gateway returned {(int)resp.StatusCode}.";

                _log.LogWarning(
                    "SMS /send rejected: status={Status} reference={Reference} detail={Detail}",
                    (int)resp.StatusCode, reference, msg);

                return new SendSmsResult(reference ?? string.Empty, "failed", reference, msg);
            }

            await EnsureSuccessAsync(resp, "/send", "SendSms", token).ConfigureAwait(false);

            var result = await resp.Content
                .ReadFromJsonAsync<SendSmsResult>(JsonOpts, token)
                .ConfigureAwait(false);

            return result ?? new SendSmsResult(reference ?? string.Empty, "queued", reference, null);
        }
        catch (SmsGatewayException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex)
        {
            throw new SmsGatewayException(
                $"HTTP failure calling SMS gateway '/send': {ex.Message}",
                operation: "SendSms",
                statusCode: (int?)ex.StatusCode,
                innerException: ex);
        }
        catch (OperationCanceledException ex)
        {
            throw new SmsGatewayException(
                "SMS gateway timed out sending the message.",
                operation: "SendSms",
                innerException: ex);
        }
        catch (JsonException ex)
        {
            throw new SmsGatewayException(
                "SMS gateway returned an invalid response for '/send'.",
                operation: "SendSms",
                innerException: ex);
        }
    }

    public async Task<IReadOnlyList<SmsInboxItemDto>> GetInboxAsync(
        long sinceId = 0, int limit = 200, CancellationToken ct = default)
    {
        if (limit is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "limit must be 1..1000.");

        var target = await ResolveAsync(ct).ConfigureAwait(false);

        var url = $"/inbox?since={sinceId}&limit={limit}";

        var env = await SendAsync<InboxEnvelope>(
            target,
            operation: "GetInbox",
            request: () => target.Request(HttpMethod.Get, url),
            ct).ConfigureAwait(false);

        return env?.Messages ?? (IReadOnlyList<SmsInboxItemDto>)Array.Empty<SmsInboxItemDto>();
    }

    public async Task<IReadOnlyList<SmsSendEventDto>> GetSendEventsAsync(
        long sinceId = 0, int limit = 200, CancellationToken ct = default)
    {
        if (limit is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "limit must be 1..1000.");

        var target = await ResolveAsync(ct).ConfigureAwait(false);

        var url = $"/outbox?since={sinceId}&limit={limit}";

        var env = await SendAsync<OutboxEnvelope>(
            target,
            operation: "GetOutbox",
            request: () => target.Request(HttpMethod.Get, url),
            ct).ConfigureAwait(false);

        return env?.Events ?? (IReadOnlyList<SmsSendEventDto>)Array.Empty<SmsSendEventDto>();
    }

    public async Task SetWebhookAsync(string url, string? secret, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Webhook URL is required.", nameof(url));

        var target = await ResolveAsync(ct).ConfigureAwait(false);

        await SendAsync<object?>(
            target,
            operation: "SetWebhook",
            request: () => target.Request(HttpMethod.Post, "/webhook", new { url, secret }),
            ct).ConfigureAwait(false);

        _log.LogDebug("SMS webhook registered: {Url}", url);
    }

    public async Task ClearWebhookAsync(CancellationToken ct = default)
    {
        var target = await ResolveAsync(ct).ConfigureAwait(false);

        using var cts = TimeoutSource(target, ct);
        var token = cts.Token;
        try
        {
            using var req = target.Request(HttpMethod.Delete, "/webhook");
            using var resp = await _http.SendAsync(req, token).ConfigureAwait(false);

            // Idempotent delete: 404 means it's already gone.
            if (resp.StatusCode == HttpStatusCode.NotFound) return;

            await EnsureSuccessAsync(resp, "DELETE /webhook", "ClearWebhook", token).ConfigureAwait(false);
        }
        catch (SmsGatewayException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex)
        {
            throw new SmsGatewayException(
                $"HTTP failure calling SMS gateway 'DELETE /webhook': {ex.Message}",
                operation: "ClearWebhook",
                statusCode: (int?)ex.StatusCode,
                innerException: ex);
        }
        catch (OperationCanceledException ex)
        {
            throw new SmsGatewayException(
                "SMS gateway timed out clearing the webhook.",
                operation: "ClearWebhook",
                innerException: ex);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Internal transport helper
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sends the request built by <paramref name="request"/>, normalises every failure
    /// mode into <see cref="SmsGatewayException"/>, and deserialises the JSON
    /// body into <typeparamref name="T"/>.
    /// </summary>
    private async Task<T> SendAsync<T>(
        Target target,
        string operation,
        Func<HttpRequestMessage> request,
        CancellationToken ct)
    {
        using var cts = TimeoutSource(target, ct);
        var token = cts.Token;
        try
        {
            using var req = request();
            using var resp = await _http.SendAsync(req, token).ConfigureAwait(false);
            await EnsureSuccessAsync(resp, operation, operation, token).ConfigureAwait(false);

            // For fire-and-forget operations (SetWebhook), the body may be empty.
            if (typeof(T) == typeof(object))
                return default!;

            var payload = await resp.Content
                .ReadFromJsonAsync<T>(JsonOpts, token)
                .ConfigureAwait(false);

            return payload
                ?? throw new SmsGatewayException(
                    $"SMS gateway returned an empty body for '{operation}'.",
                    operation: operation,
                    statusCode: (int)resp.StatusCode);
        }
        catch (SmsGatewayException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex)
        {
            throw new SmsGatewayException(
                $"HTTP failure calling SMS gateway '{operation}': {ex.Message}",
                operation: operation,
                statusCode: (int?)ex.StatusCode,
                innerException: ex);
        }
        catch (OperationCanceledException ex)
        {
            throw new SmsGatewayException(
                $"SMS gateway timed out for '{operation}'.",
                operation: operation,
                innerException: ex);
        }
        catch (JsonException ex)
        {
            throw new SmsGatewayException(
                $"SMS gateway returned an invalid response for '{operation}'.",
                operation: operation,
                innerException: ex);
        }
    }

    private async Task EnsureSuccessAsync(
        HttpResponseMessage resp,
        string endpoint,
        string operation,
        CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;

        string? detail = null;
        try
        {
            var problem = await TryReadAsync<ErrorResponse>(resp, ct).ConfigureAwait(false);
            detail = problem?.Detail ?? problem?.Error;
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex,
                "Could not read problem-details body for {Operation}.", operation);
        }

        var msg = detail is null
            ? $"SMS gateway returned {(int)resp.StatusCode} for {endpoint}."
            : $"SMS gateway returned {(int)resp.StatusCode} for {endpoint}: {detail}";

        // 401/403 is a *configuration* problem worth surfacing distinctly.
        // The handler will map StatusCode → "credentials rejected" anyway,
        // but we still carry the code so logs and messages stay accurate.
        throw new SmsGatewayException(
            msg,
            operation: operation,
            statusCode: (int)resp.StatusCode);
    }

    private static async Task<T?> TryReadAsync<T>(
        HttpResponseMessage resp, CancellationToken ct) where T : class
    {
        try
        {
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(body)) return null;
            return JsonSerializer.Deserialize<T>(body, JsonOpts);
        }
        catch (JsonException)
        {
            // Body wasn't our expected error shape — caller will fall back
            // to the generic HTTP status message.
            return null;
        }
        catch (Exception)
        {
            // Cancellation / disposal races — treat as "no detail available".
            return null;
        }
    }

    private sealed record InboxEnvelope(List<SmsInboxItemDto> Messages);
    private sealed record OutboxEnvelope(List<SmsSendEventDto> Events);
    private sealed record ErrorResponse(string? Error, string? Detail);
}