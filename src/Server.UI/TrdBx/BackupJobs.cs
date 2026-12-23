using CleanArchitecture.Blazor.Infrastructure.Configurations;
using Hangfire;
using Microsoft.Extensions.Options;

namespace CleanArchitecture.Blazor.Server.UI;

/// <summary>Schedules the daily database backup as a Hangfire recurring job (visible on /jobs).</summary>
public static partial class DependencyInjection
{
    public const string DailyBackupJobId = "daily-database-backup";

    public static WebApplication ScheduleDatabaseBackups(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<IOptions<DatabaseSettings>>().Value.BackupSettings;
        var jobs = app.Services.GetRequiredService<IRecurringJobManager>();
        var logger = app.Services.GetRequiredService<ILogger<Program>>();

        if (!settings.DailyBackupEnabled)
        {
            jobs.RemoveIfExists(DailyBackupJobId);
            logger.LogWarning("The daily database backup is turned off (DatabaseSettings:BackupSettings:DailyBackupEnabled).");
            return app;
        }

        jobs.AddOrUpdate<IBackupRestoreService>(
            DailyBackupJobId,
            service => service.CreateScheduledBackupAsync(),
            settings.DailyBackupCron,
            new RecurringJobOptions { TimeZone = TimeZoneInfo.Local });
        logger.LogInformation("Daily database backup scheduled: {Cron} (server local time)", settings.DailyBackupCron);
        return app;
    }
}
