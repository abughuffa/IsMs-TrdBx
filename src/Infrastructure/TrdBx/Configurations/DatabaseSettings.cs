namespace CleanArchitecture.Blazor.Infrastructure.Configurations;

public partial class DatabaseSettings
{
    /// <summary>
    ///     The "BackupSettings" subsection: backup folder, retention and the daily backup job.
    /// </summary>
    public BackupSettings BackupSettings { get; set; } = new();
}
