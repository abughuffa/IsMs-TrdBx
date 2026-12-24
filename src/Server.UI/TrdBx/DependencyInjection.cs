using CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.DTOs;
using CleanArchitecture.Blazor.Server.UI.Endpoints;
using CleanArchitecture.Blazor.Server.UI.Services;

namespace CleanArchitecture.Blazor.Server.UI;

/// <summary>
/// SMS gateway wiring: the inbound background service, the webhook endpoint, and registering
/// the webhook with the gateway phone at startup and whenever the settings change.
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

    public static WebApplication RegisterSmsWebhookOnStartup(this WebApplication app)
    {
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            _ = Task.Run(async () =>
            {
                var log = app.Services.GetRequiredService<ILogger<SmsInboundService>>();
                try
                {
                    var cache = app.Services.GetRequiredService<ISmsGatewaySettingsCache>();

                    using (var scope = app.Services.CreateScope())
                    {
                        var settings = await scope.ServiceProvider.GetRequiredService<ISmsGatewaySettingsProvider>().GetAsync();
                        await SyncWebhookAsync(scope.ServiceProvider.GetRequiredService<ISmsGatewayClient>(), log, settings);
                    }

                    cache.Changed += (_, s) => _ = Task.Run(async () =>
                    {
                        using var scope = app.Services.CreateScope();
                        await SyncWebhookAsync(scope.ServiceProvider.GetRequiredService<ISmsGatewayClient>(), log, s);
                    });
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
    /// </summary>
    private static async Task SyncWebhookAsync(ISmsGatewayClient gw, ILogger log, SmsGatewaySettingsDto s)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(s.WebhookPublicUrl) || string.IsNullOrWhiteSpace(s.WebhookSecret))
            {
                await gw.ClearWebhookAsync();
                log.LogInformation("SMS webhook not configured (URL or secret empty); removed it from the gateway. Inbound SMS arrive by polling.");
                return;
            }

            await gw.SetWebhookAsync(s.WebhookPublicUrl, s.WebhookSecret);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not update the SMS webhook on the gateway at {BaseUrl} (phone offline?)", s.BaseUrl);
        }
    }
}
