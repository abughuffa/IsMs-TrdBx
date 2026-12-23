namespace CleanArchitecture.Blazor.Infrastructure.Configurations;

/// <summary>The "DatabaseSettings:BackupSettings" section: where backups go and the daily backup job.</summary>
public class BackupSettings
{
    /// <summary>Folder of the backup files. A relative path is under the app's content root.</summary>
    public string Path { get; set; } = "Backups";

    /// <summary>
    /// Automatic backups (daily and pre-restore) older than this many days are deleted, in both folders.
    /// Manual backups are never deleted automatically.
    /// </summary>
    public int RetentionDays { get; set; } = 30;

    /// <summary>The newest automatic backups always kept, however old, so a long outage cannot remove them all.</summary>
    public int KeepAtLeast { get; set; } = 3;

    /// <summary>
    /// Optional second folder every new backup is copied to, ideally on another disk or machine
    /// (a mounted network share or USB drive). Empty: no copy.
    /// </summary>
    public string CopyToPath { get; set; } = string.Empty;

    public bool DailyBackupEnabled { get; set; } = true;

    /// <summary>When the daily backup runs: a cron expression in the server's local time. Default 02:00.</summary>
    public string DailyBackupCron { get; set; } = "0 2 * * *";
}
