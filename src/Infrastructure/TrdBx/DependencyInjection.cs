using CleanArchitecture.Blazor.Application.Common.Constants;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Infrastructure.Configurations;
//using CleanArchitecture.Blazor.Infrastructure.Constants.Database;
using CleanArchitecture.Blazor.Infrastructure.Services.RestoreBackupStrategies;
using CleanArchitecture.Blazor.Infrastructure.TrdBx.Services;

// using CleanArchitecture.Blazor.Infrastructure.Services.TpLink;

using Microsoft.Extensions.Configuration;
using QuestPDF.Drawing;
namespace CleanArchitecture.Blazor.Infrastructure;

/// <summary>
/// Dependency injection configuration for infrastructure services
/// </summary>
public static partial class DependencyInjection
{

    /// <summary>
    /// Adds all infrastructure services to the DI container
    /// </summary>
    public static IServiceCollection AddTrdBxInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        AddFonts();
        services.AddWialonServices(configuration);
        services.AddBackupRestoreServices(configuration);
        services.AddSmsServices(configuration);
        return services;
    }

    /// <summary>
    /// Adds Wialon-specific services to the DI container
    /// </summary>
    public static IServiceCollection AddWialonServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Validate configuration
        var wialonConfig = configuration.GetSection("Wialon").Get<WialonSessionConfig>();
        if (wialonConfig == null)
        {
            throw new InvalidOperationException("Wialon configuration section is missing from appsettings.json");
        }
        
        if (string.IsNullOrWhiteSpace(wialonConfig.Token))
        {
            throw new InvalidOperationException(
                "Wialon token is not configured. Please set it in appsettings.json, user secrets, or environment variables.");
        }

        // Register configuration for IOptions injection
        services.Configure<WialonSessionConfig>(configuration.GetSection("Wialon"));
        
        // Named HttpClient for the Wialon service. BaseAddress, timeout and User-Agent are
        // applied by the WialonService constructor. Pooled connections are recycled so the
        // long-lived (singleton) client still picks up DNS changes.
        services.AddHttpClient(WialonService.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5)
            })
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        // WialonService holds the session state (session id, keep-alive timers, API metrics),
        // so it must be a singleton: the background service, command handlers and the
        // Wialon settings/health page all need to share the same session.
        services.AddSingleton<IWialonService>(sp => new WialonService(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(WialonService.HttpClientName),
            sp.GetRequiredService<IOptions<WialonSessionConfig>>(),
            sp.GetRequiredService<ILogger<WialonService>>()));
        
        // Register background service for automatic session management
        services.AddHostedService<WialonSessionBackgroundService>();

        return services;
    }

    private static IServiceCollection AddBackupRestoreServices(this IServiceCollection services, IConfiguration configuration)
    {
        var databaseSettings = configuration.GetSection("DatabaseSettings").Get<DatabaseSettings>();

        // The connection string holds the database password, so it is kept out of appsettings.json.
        if (string.IsNullOrWhiteSpace(databaseSettings?.ConnectionString))
            throw new InvalidOperationException(
                "DatabaseSettings:ConnectionString is not configured. Set it in user secrets " +
                "(dotnet user-secrets set \"DatabaseSettings:ConnectionString\" \"...\" --project src/Server.UI) " +
                "or in the environment variable DatabaseSettings__ConnectionString.");

        // Register the appropriate strategy based on DBProvider
        switch (databaseSettings!.DBProvider.ToLowerInvariant())
        {
            case DbProviderKeys.SqLite:
                services.AddScoped<IDatabaseBackupRestoreStrategy, SqliteBackupRestoreStrategy>();
                break;
            case DbProviderKeys.SqlServer:
                services.AddScoped<IDatabaseBackupRestoreStrategy, SqlServerBackupRestoreStrategy>();
                break;
            case DbProviderKeys.Npgsql:
                services.AddScoped<IDatabaseBackupRestoreStrategy, PostgresBackupRestoreStrategy>();
                break;
            default:
                throw new InvalidOperationException($"DB Provider {databaseSettings.DBProvider} is not supported.");
        }

        services.AddScoped<IBackupRestoreService, BackupRestoreService>();
        return services;
    }


    // Register based on configuration selection
    private static IServiceCollection AddSmsServices(this IServiceCollection services, IConfiguration configuration)
    {
        //SMS Gateway ─────────────────────────────────────────────
        services.Configure<SmsGatewayOptions>(
        configuration.GetSection(SmsGatewayOptions.SectionName));

        // Singleton cache holds the current values + Changed event.
        services.AddSingleton<ISmsGatewaySettingsCache, SmsGatewaySettingsCache>();

        // Scoped provider does DB reads/writes and publishes to the cache.
        services.AddScoped<ISmsGatewaySettingsProvider, SmsGatewaySettingsProvider>();

        // Typed HTTP client; it reads its settings from the cache on every call.
        // The client applies the configured timeout per request; HttpClient.Timeout must not cut it short.
        services.AddHttpClient<ISmsGatewayClient, SmsGatewayClient>(c => c.Timeout = Timeout.InfiniteTimeSpan);

        services.AddScoped<ISmsCursorStore, EfSmsCursorStore>();

    return services;

    }



    private static void AddFonts()
    {
        // Register fonts before building the app

       var fontsDir = Path.Combine(AppContext.BaseDirectory, "TrdBx/Resources/Fonts");
        if (Directory.Exists(fontsDir))
        {
            foreach (var ttf in Directory.GetFiles(fontsDir, "*.ttf"))
            {
                FontManager.RegisterFontFromFile(ttf);
            }
        }

    }


}
