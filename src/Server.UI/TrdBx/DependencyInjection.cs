using CleanArchitecture.Blazor.Application.Common.ExceptionHandlers;
using CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.DTOs;
using CleanArchitecture.Blazor.Server.UI.Endpoints;
using CleanArchitecture.Blazor.Server.UI.Services;

namespace CleanArchitecture.Blazor.Server.UI;

/// <summary>
/// SMS gateway wiring: the inbound background service, the webhook endpoint, and registering
/// the webhook with the gateway phone at startup, whenever the settings change, and every 10 minutes.
/// </summary>
public static partial class DependencyInjection
{
    public static IServiceCollection AddSmsGatewayServices(this IServiceCollection services)
    {
        services.AddHostedService<SmsInboundService>();
        return services;
    }

    public static WebApplication MapSmsGatewayEndpoints(this WebApplication app)
    {
        app.MapSmsWebhook();
        return app;
    }

    /// <summary>
    /// How often the webhook is registered again. The phone keeps it in its own database, so it is
    /// lost when the gateway app is reinstalled or its data is cleared, and it is never set when the
    /// phone was offline at startup. Registering is idempotent, so repeating it is harmless.
    /// </summary>
    private static readonly TimeSpan WebhookResyncInterval = TimeSpan.FromMinutes(10);

    public static WebApplication RegisterSmsWebhookOnStartup(this WebApplication app)
    {
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            _ = Task.Run(async () =>
            {
                var log = app.Services.GetRequiredService<ILogger<SmsInboundService>>();
                var stopping = app.Lifetime.ApplicationStopping;
                var sync = new WebhookSync(app.Services, log);
                try
                {
                    var cache = app.Services.GetRequiredService<ISmsGatewaySettingsCache>();
                    cache.Changed += (_, s) => _ = Task.Run(() => sync.RunAsync(s, settingsChanged: true));

                    using var timer = new PeriodicTimer(WebhookResyncInterval);
                    do
                    {
                        await sync.RunAsync(cache.Current, settingsChanged: false);
                    }
                    while (await timer.WaitForNextTickAsync(stopping));
                }
                catch (OperationCanceledException) when (stopping.IsCancellationRequested)
                {
                }
                catch (Exception ex)
                {
                    log.LogWarning(ex, "Could not set up SMS webhook registration.");
                }
            });
        });

        return app;
    }

    /// <summary>
    /// Registers the webhook when a URL and a secret are saved, and removes it otherwise, so the
    /// phone never pushes messages that this app would refuse, or to a URL that was cleared.
    /// One run at a time; logs only when the outcome changes, so the periodic re-sync stays quiet.
    /// </summary>
    private sealed class WebhookSync(IServiceProvider services, ILogger log)
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private bool? _lastOk;

        public async Task RunAsync(SmsGatewaySettingsDto? settings, bool settingsChanged)
        {
            await _gate.WaitAsync();
            try
            {
                using var scope = services.CreateScope();
                var s = settings ?? await scope.ServiceProvider.GetRequiredService<ISmsGatewaySettingsProvider>().GetAsync();
                if (s is null) return;
                var gw = scope.ServiceProvider.GetRequiredService<ISmsGatewayClient>();
                var report = settingsChanged || _lastOk != true;

                try
                {
                    if (string.IsNullOrWhiteSpace(s.WebhookPublicUrl) || string.IsNullOrWhiteSpace(s.WebhookSecret))
                    {
                        await gw.ClearWebhookAsync();
                        if (report)
                            log.LogInformation("SMS webhook not configured (URL or secret empty); removed it from the gateway. Inbound SMS arrive by polling.");
                    }
                    else
                    {
                        await gw.SetWebhookAsync(s.WebhookPublicUrl, s.WebhookSecret);
                        if (report)
                            log.LogInformation("SMS webhook registered on the gateway: {Url}", s.WebhookPublicUrl);
                    }
                    _lastOk = true;
                }
                catch (Exception ex)
                {
                    if (settingsChanged || _lastOk != false)
                    {
                        if (ex is SmsGatewayException)
                            // Phone offline or refusing: the message says it all, no stack trace.
                            log.LogWarning("Could not update the SMS webhook on the gateway at {BaseUrl}: {Error} Trying again every {Minutes} min.",
                                s.BaseUrl, ex.Message, WebhookResyncInterval.TotalMinutes);
                        else
                            log.LogWarning(ex, "Could not update the SMS webhook on the gateway at {BaseUrl} (phone offline?). Trying again every {Minutes} min.",
                                s.BaseUrl, WebhookResyncInterval.TotalMinutes);
                    }
                    _lastOk = false;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "SMS webhook sync failed.");
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
