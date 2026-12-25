using CleanArchitecture.Blazor.Application.Common.ExceptionHandlers;
using CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.DTOs;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.ApplySendEvent;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using Mediator;

namespace CleanArchitecture.Blazor.Server.UI.Services;

/// <summary>
/// Background worker for inbound SMS.
///
/// <see cref="SmsGatewaySettingsDto.EnableInboundPolling"/> is the master switch: when false the
/// loop idles and neither phase runs. Settings are read fresh on every tick.
///
/// Phases (when polling is enabled):
///   • Poll  — every <c>PollingIntervalSeconds</c>, pull new inbound SMS from the gateway and store
///             them. Exponential backoff with jitter; poison-message protection; cursor checkpoint.
///             When idle, checks now and then whether the gateway's ids restarted (app reinstalled).
///             Then pull the send and delivery results (GET /outbox) and apply them to sent messages.
///   • Sweep — every <c>SweeperIntervalSeconds</c>: (a) retry the assembly of long SMS whose parts
///             are all stored, (b) delete parts that never completed, (c) delete assembled parts
///             past retention.
/// </summary>
public sealed class SmsInboundService : BackgroundService
{
    private const string CursorKey = "sms.inbound.lastGatewayId";
    private const string OutboxCursorKey = "sms.outbound.lastEventId";
    private const int InboxBatchSize = 200;
    private const int InboxMaxLimit = 1000;
    private const int MaxPoisonRetries = 3;
    private const int MaxBackoffSeconds = 60;

    private static readonly TimeSpan PollingDisabledRecheck = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan InitialSweepDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan IdRestartCheckInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan OutboxUnsupportedRecheck = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISmsGatewaySettingsCache _cache;
    private readonly ILogger<SmsInboundService> _log;

    private readonly SemaphoreSlim _wake = new(0, 1); // settings-change signal
    private readonly Dictionary<long, int> _poisonCounters = new();
    private readonly Dictionary<long, int> _eventPoisonCounters = new();

    private long _lastId;
    private bool _cursorLoaded;
    private int _consecutiveFailures;
    private DateTime _lastIdRestartCheck = DateTime.MinValue;

    private long _lastEventId;
    private bool _outboxCursorLoaded;
    private DateTime _lastEventIdRestartCheck = DateTime.MinValue;
    /// <summary>Gateway versions before /outbox answer 404; they are asked again after this time.</summary>
    private DateTime _outboxUnsupportedUntil = DateTime.MinValue;

    /// <summary>The settings snapshot last acted on; a new one makes both phases due at once.</summary>
    private SmsGatewaySettingsDto? _lastCfg;

    public SmsInboundService(
        IServiceScopeFactory scopeFactory,
        ISmsGatewaySettingsCache cache,
        ILogger<SmsInboundService> log)
    {
        _scopeFactory = scopeFactory;
        _cache = cache;
        _log = log;
    }

    private async Task<T> WithDbAsync<T>(Func<IApplicationDbContext, Task<T>> work, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IApplicationDbContextFactory>();
        await using var db = await factory.CreateAsync(ct).ConfigureAwait(false);
        return await work(db).ConfigureAwait(false);
    }

    private async Task<T> WithMediatorAsync<T>(Func<IMediator, ValueTask<T>> work)
    {
        using var scope = _scopeFactory.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        return await work(mediator).ConfigureAwait(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    // Main loop
    // ─────────────────────────────────────────────────────────────────────

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _log.LogInformation("SMS inbound service started.");

        _cache.Changed += OnSettingsChanged;

        await EnsureCacheLoadedAsync(stoppingToken).ConfigureAwait(false);
        await TryLoadCursorAsync(stoppingToken).ConfigureAwait(false);

        var nextPollAt = DateTime.UtcNow;
        var nextSweepAt = DateTime.UtcNow + InitialSweepDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            var cfg = _cache.Current;
            var now = DateTime.UtcNow;

            if (!ReferenceEquals(cfg, _lastCfg))
            {
                _lastCfg = cfg;
                nextPollAt = now;
                nextSweepAt = now;
            }

            if (cfg is null)
            {
                await EnsureCacheLoadedAsync(stoppingToken).ConfigureAwait(false);
                await SafeWaitAsync(TimeSpan.FromSeconds(10), stoppingToken).ConfigureAwait(false);
                continue;
            }

            if (!cfg.EnableInboundPolling)
            {
                await SafeWaitAsync(PollingDisabledRecheck, stoppingToken).ConfigureAwait(false);
                continue;
            }

            if (now >= nextPollAt)
            {
                try
                {
                    await PollOnceAsync(stoppingToken).ConfigureAwait(false);
                    await PollSendEventsSafeAsync(stoppingToken).ConfigureAwait(false);

                    if (_consecutiveFailures > 0)
                    {
                        _log.LogInformation("SMS poll recovered after {N} consecutive failure(s).", _consecutiveFailures);
                        _consecutiveFailures = 0;
                    }

                    nextPollAt = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Max(5, cfg.PollingIntervalSeconds));
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _consecutiveFailures++;
                    var backoff = ComputeBackoff(_consecutiveFailures);
                    if (ex is SmsGatewayException)
                        // Gateway down, slow or refusing: the message says it all, no stack trace.
                        _log.LogWarning("SMS poll failed (attempt {N}): {Error} Backing off {Backoff}s.",
                            _consecutiveFailures, ex.Message, backoff.TotalSeconds);
                    else
                        _log.LogWarning(ex, "SMS poll failed (attempt {N}, reason={Reason}). Backing off {Backoff}s.",
                            _consecutiveFailures, ClassifyReason(ex), backoff.TotalSeconds);
                    nextPollAt = DateTime.UtcNow + backoff;
                }
            }

            if (now >= nextSweepAt)
            {
                nextSweepAt = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Max(10, cfg.SweeperIntervalSeconds));
                try
                {
                    await RunSweeperAsync(cfg, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "SMS sweeper iteration failed.");
                }
            }

            var nextWake = nextPollAt < nextSweepAt ? nextPollAt : nextSweepAt;
            var delay = nextWake - DateTime.UtcNow;
            if (delay < TimeSpan.Zero) delay = TimeSpan.Zero;

            await SafeWaitAsync(delay, stoppingToken).ConfigureAwait(false);
        }

        _cache.Changed -= OnSettingsChanged;
        _log.LogInformation("SMS inbound service stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────
    // Settings / cache / cursor
    // ─────────────────────────────────────────────────────────────────────

    private void OnSettingsChanged(object? sender, SmsGatewaySettingsDto e)
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { /* already pending */ }
    }

    private async Task EnsureCacheLoadedAsync(CancellationToken ct)
    {
        if (_cache.Current is not null) return;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var provider = scope.ServiceProvider.GetRequiredService<ISmsGatewaySettingsProvider>();
            await provider.GetAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _log.LogWarning(ex, "Could not load SMS gateway settings; will retry.");
        }
    }

    /// <summary>Waits for <paramref name="delay"/>, a settings change, or cancellation.</summary>
    private async Task SafeWaitAsync(TimeSpan delay, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var wake = _wake.WaitAsync(linked.Token);
        var sleep = Task.Delay(delay, linked.Token);

        await Task.WhenAny(wake, sleep).ConfigureAwait(false);
        linked.Cancel();
    }

    private async Task<long> LoadCursorAsync(string key, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<ISmsCursorStore>();
        return await store.GetAsync(key, ct).ConfigureAwait(false);
    }

    private async Task TryLoadCursorAsync(CancellationToken ct)
    {
        try
        {
            _lastId = await LoadCursorAsync(CursorKey, ct).ConfigureAwait(false);
            _cursorLoaded = true;
            _log.LogInformation("SMS inbound cursor restored at gatewayId={Last}.", _lastId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _cursorLoaded = false;
            _lastId = 0;
            _log.LogWarning(ex, "Could not load SMS cursor; starting from 0 (duplicates are skipped).");
        }
    }

    private Task SaveCursorAsync(long value, CancellationToken ct) => SaveCursorAsync(CursorKey, value, ct);

    private async Task SaveCursorAsync(string key, long value, CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<ISmsCursorStore>();
            await store.SetAsync(key, value, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _log.LogWarning(ex, "Could not persist SMS cursor {Key}={Value}.", key, value);
        }
    }

    // ─────────────────────────────────────────────────────────────────────
    // Backoff / diagnostics
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>Exponential backoff with ±20% jitter: 5s → 10s → 20s → 40s → 60s…</summary>
    private static TimeSpan ComputeBackoff(int failures)
    {
        var exponent = Math.Min(failures - 1, 4);
        var baseSeconds = Math.Min(MaxBackoffSeconds, 5 * Math.Pow(2, exponent));
        var jitter = 0.8 + Random.Shared.NextDouble() * 0.4;
        return TimeSpan.FromSeconds(baseSeconds * jitter);
    }

    private static string ClassifyReason(Exception ex) => ex switch
    {
        SmsGatewayException { StatusCode: not null } s => $"gateway op={s.Operation} status={s.StatusCode}",
        SmsGatewayException s => $"gateway op={s.Operation} (no status)",
        HttpRequestException http => $"transport status={(int?)http.StatusCode}",
        TaskCanceledException => "http timeout",
        OperationCanceledException => "cancelled",
        _ => ex.GetType().Name
    };

    /// <summary>Counts a failure; true when the message has failed too often and should be skipped.</summary>
    private bool IsPoison(long gatewayId) => IsPoison(_poisonCounters, gatewayId, "Inbound SMS gatewayId");

    private bool IsPoison(Dictionary<long, int> counters, long id, string what)
    {
        var next = (counters.TryGetValue(id, out var n) ? n : 0) + 1;
        if (next < MaxPoisonRetries)
        {
            counters[id] = next;
            return false;
        }
        counters.Remove(id);
        _log.LogError("{What}={Id} failed {N} times; skipping it.", what, id, MaxPoisonRetries);
        return true;
    }

    // ─────────────────────────────────────────────────────────────────────
    // Poll phase
    // ─────────────────────────────────────────────────────────────────────

    private async Task PollOnceAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var gateway = sp.GetRequiredService<ISmsGatewayClient>();
        var mediator = sp.GetRequiredService<IMediator>();

        if (!_cursorLoaded) await TryLoadCursorAsync(ct).ConfigureAwait(false);

        var batch = (await gateway.GetInboxAsync(_lastId, limit: InboxBatchSize, ct).ConfigureAwait(false))
            .OrderBy(x => x.Id)
            .ToList();

        if (batch.Count == 0)
        {
            await CheckForIdRestartAsync(gateway, ct).ConfigureAwait(false);
            return;
        }

        var startCursor = _lastId;
        var maxSeen = _lastId;
        int persisted = 0, duplicates = 0, skipped = 0;

        foreach (var item in batch)
        {
            if (ct.IsCancellationRequested) break;

            bool stored;
            try
            {
                var result = await mediator.Send(new PersistInboundSmsCommand(new InboundSmsDto(
                    GatewayId: item.Id,
                    From: item.From,
                    Body: item.Body,
                    Ts: item.Ts,
                    SimSlot: item.SimSlot,
                    ConcatRef: item.ConcatRef,
                    PartNumber: item.PartNumber,
                    TotalParts: item.TotalParts)), ct).ConfigureAwait(false);

                if (!result.Succeeded)
                {
                    _log.LogWarning("Persist inbound SMS gatewayId={Id} failed: {Errors}.", item.Id, result.ErrorMessage);
                    stored = false;
                }
                else
                {
                    if (result.Data) persisted++; else duplicates++;
                    _poisonCounters.Remove(item.Id);
                    stored = true;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Unexpected error persisting gatewayId={Id}.", item.Id);
                stored = false;
            }

            if (!stored)
            {
                if (!IsPoison(item.Id)) break; // retry from this message on the next poll
                skipped++;
            }
            maxSeen = item.Id;
        }

        if (maxSeen > startCursor)
        {
            _lastId = maxSeen;
            await SaveCursorAsync(_lastId, ct).ConfigureAwait(false);
        }

        if (persisted > 0 || duplicates > 0 || skipped > 0)
        {
            _log.LogInformation(
                "SMS poll: fetched={Fetched} stored={Stored} dup={Dup} skipped={Skipped} cursor={Cursor}.",
                batch.Count, persisted, duplicates, skipped, _lastId);
        }
    }

    /// <summary>
    /// The gateway restarts its ids from 1 when its app is reinstalled. The cursor would then point
    /// past every new message, so when the whole inbox fits one page and its highest id is below the
    /// cursor, the cursor goes back to 0. Duplicates are recognised, so replaying is safe.
    /// </summary>
    private async Task CheckForIdRestartAsync(ISmsGatewayClient gateway, CancellationToken ct)
    {
        if (_lastId == 0 || DateTime.UtcNow - _lastIdRestartCheck < IdRestartCheckInterval) return;
        _lastIdRestartCheck = DateTime.UtcNow;

        var all = await gateway.GetInboxAsync(0, limit: InboxMaxLimit, ct).ConfigureAwait(false);
        if (all.Count == 0 || all.Count >= InboxMaxLimit) return;

        var highest = all.Max(x => x.Id);
        if (highest >= _lastId) return;

        _log.LogWarning(
            "SMS gateway ids restarted (highest {Highest} < cursor {Cursor}); the app was probably reinstalled. Reading the inbox again from the start.",
            highest, _lastId);
        _lastId = 0;
        await SaveCursorAsync(0, ct).ConfigureAwait(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    // Send and delivery results
    // ─────────────────────────────────────────────────────────────────────

    /// <summary>Reads GET /outbox; its failures are logged and never hold up the inbox.</summary>
    private async Task PollSendEventsSafeAsync(CancellationToken ct)
    {
        if (DateTime.UtcNow < _outboxUnsupportedUntil) return;
        try
        {
            await PollSendEventsAsync(ct).ConfigureAwait(false);
        }
        catch (SmsGatewayException notFound) when (notFound.StatusCode == 404)
        {
            _outboxUnsupportedUntil = DateTime.UtcNow + OutboxUnsupportedRecheck;
            _log.LogInformation(
                "The SMS gateway has no /outbox (an older app version), so send and delivery results are not read. Asking again in {Hours} h.",
                OutboxUnsupportedRecheck.TotalHours);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (SmsGatewayException ex)
        {
            _log.LogWarning("Reading SMS send results failed: {Error} Trying again next poll.", ex.Message);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Reading SMS send results failed (reason={Reason}); trying again next poll.", ClassifyReason(ex));
        }
    }

    private async Task PollSendEventsAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var sp = scope.ServiceProvider;
        var gateway = sp.GetRequiredService<ISmsGatewayClient>();
        var mediator = sp.GetRequiredService<IMediator>();

        if (!_outboxCursorLoaded)
        {
            _lastEventId = await LoadCursorAsync(OutboxCursorKey, ct).ConfigureAwait(false);
            _outboxCursorLoaded = true;
        }

        var batch = (await gateway.GetSendEventsAsync(_lastEventId, InboxBatchSize, ct).ConfigureAwait(false))
            .OrderBy(x => x.Id)
            .ToList();

        if (batch.Count == 0)
        {
            await CheckForEventIdRestartAsync(gateway, ct).ConfigureAwait(false);
            return;
        }

        var start = _lastEventId;
        int changed = 0;
        foreach (var e in batch)
        {
            if (ct.IsCancellationRequested) break;

            // A failed event (often a passing DB error) stops the batch and is read again next poll:
            // the phone sends each event to the webhook only once, so moving past it would lose it.
            // Applying is idempotent (statuses only move forward), so replaying is safe. After
            // MaxPoisonRetries failures the event is skipped, so one bad event cannot block the rest.
            bool applied;
            try
            {
                var result = await mediator.Send(new ApplySmsSendEventCommand(e), ct).ConfigureAwait(false);
                applied = result.Succeeded;
                if (!applied)
                    _log.LogWarning("Applying SMS send event {Id} ({Status}, ref={Reference}) failed: {Errors}.",
                        e.Id, e.Status, e.Reference, result.ErrorMessage);
                else if (result.Data)
                    changed++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Unexpected error applying SMS send event {Id} (ref={Reference}).", e.Id, e.Reference);
                applied = false;
            }

            if (applied)
                _eventPoisonCounters.Remove(e.Id);
            else if (!IsPoison(_eventPoisonCounters, e.Id, "SMS send event id"))
                break; // retry from this event on the next poll
            _lastEventId = e.Id;
        }

        if (_lastEventId > start)
            await SaveCursorAsync(OutboxCursorKey, _lastEventId, ct).ConfigureAwait(false);

        if (changed > 0)
            _log.LogInformation("SMS send results: fetched={Fetched} applied={Applied} cursor={Cursor}.",
                batch.Count, changed, _lastEventId);
    }

    /// <summary>Same as <see cref="CheckForIdRestartAsync"/>, for the ids of /outbox.</summary>
    private async Task CheckForEventIdRestartAsync(ISmsGatewayClient gateway, CancellationToken ct)
    {
        if (_lastEventId == 0 || DateTime.UtcNow - _lastEventIdRestartCheck < IdRestartCheckInterval) return;
        _lastEventIdRestartCheck = DateTime.UtcNow;

        var all = await gateway.GetSendEventsAsync(0, InboxMaxLimit, ct).ConfigureAwait(false);
        if (all.Count == 0 || all.Count >= InboxMaxLimit) return;

        var highest = all.Max(x => x.Id);
        if (highest >= _lastEventId) return;

        _log.LogWarning(
            "SMS gateway send-result ids restarted (highest {Highest} < cursor {Cursor}); reading them again from the start.",
            highest, _lastEventId);
        _lastEventId = 0;
        await SaveCursorAsync(OutboxCursorKey, 0, ct).ConfigureAwait(false);
    }

    // ─────────────────────────────────────────────────────────────────────
    // Sweep phase
    // ─────────────────────────────────────────────────────────────────────

    private async Task RunSweeperAsync(SmsGatewaySettingsDto cfg, CancellationToken ct)
    {
        var orphanThreshold = TimeSpan.FromMinutes(Math.Max(1, cfg.OrphanThresholdMinutes));
        var retention = TimeSpan.FromDays(Math.Max(1, cfg.RetentionDays));
        var maxGroups = Math.Clamp(cfg.MaxGroupsPerSweep, 1, 1000);

        await AssembleStrandedGroupsAsync(orphanThreshold, maxGroups, ct).ConfigureAwait(false);
        await DiscardOrphansAsync(orphanThreshold, ct).ConfigureAwait(false);
        await PruneAssembledPartsAsync(retention, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Groups of unassembled parts that are not orphans yet and have at least as many parts as the
    /// message needs. Assembly is retried around the newest part of each group.
    /// </summary>
    private async Task AssembleStrandedGroupsAsync(TimeSpan orphanThreshold, int maxGroups, CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow - orphanThreshold;

        var stranded = await WithDbAsync(async db =>
            await db.SmsInboundParts
                .Where(p => p.AssembledSmsMessageId == null && p.CreatedAt >= cutoff)
                .GroupBy(p => new { p.From, p.ConcatRef, p.TotalParts })
                .Where(g => g.Count() >= g.Key.TotalParts)
                .Select(g => new { g.Key.From, g.Key.ConcatRef, g.Key.TotalParts, AnchorTs = g.Max(p => p.Ts) })
                .Take(maxGroups)
                .ToListAsync(ct)
                .ConfigureAwait(false),
            ct).ConfigureAwait(false);

        if (stranded.Count == 0) return;

        _log.LogInformation("Sweeper found {N} multipart group(s) to retry.", stranded.Count);

        foreach (var k in stranded)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var result = await WithMediatorAsync(m =>
                    m.Send(new AssembleStrandedSmsCommand(k.From, k.ConcatRef, k.TotalParts, k.AnchorTs), ct))
                    .ConfigureAwait(false);

                if (!result.Succeeded)
                    _log.LogWarning("Sweeper could not assemble ref={Ref} from={From}: {Errors}.",
                        k.ConcatRef, k.From, result.ErrorMessage);
                else if (result.Data)
                    _log.LogWarning("Sweeper assembled stranded multipart ref={Ref} from={From} parts={N}.",
                        k.ConcatRef, k.From, k.TotalParts);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Sweeper threw while assembling ref={Ref} from={From}.", k.ConcatRef, k.From);
            }
        }
    }

    private async Task DiscardOrphansAsync(TimeSpan orphanThreshold, CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow - orphanThreshold;
        var deleted = await WithDbAsync(async db =>
            await db.SmsInboundParts
                .Where(p => p.AssembledSmsMessageId == null && p.CreatedAt < cutoff)
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false),
            ct).ConfigureAwait(false);

        if (deleted > 0)
            _log.LogWarning("Discarded {N} SMS part(s) whose message never completed within {Minutes} min.",
                deleted, orphanThreshold.TotalMinutes);
    }

    private async Task PruneAssembledPartsAsync(TimeSpan retention, CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow - retention;
        var deleted = await WithDbAsync(async db =>
            await db.SmsInboundParts
                .Where(p => p.AssembledSmsMessageId != null && p.CreatedAt < cutoff)
                .ExecuteDeleteAsync(ct)
                .ConfigureAwait(false),
            ct).ConfigureAwait(false);

        if (deleted > 0)
            _log.LogInformation("Pruned {N} assembled SMS part(s) older than {Days} day(s).", deleted, retention.TotalDays);
    }
}
