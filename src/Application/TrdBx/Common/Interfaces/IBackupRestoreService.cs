
using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.DTOs;

namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

/// <summary>
/// Backup and restore of the application database. Every method throws when the operation fails,
/// with a message that can be shown to the user.
/// </summary>
public interface IBackupRestoreService
{
    Task<List<RestoreBackupFileDto>> GetBackupsAsync();

    /// <summary>Creates a backup and returns its file name.</summary>
    Task<string> CreateBackupAsync(string backupName);

    /// <summary>
    /// The daily backup: creates a "Daily-" backup, copies it to the second location when one is set,
    /// then deletes automatic backups older than the retention period. Returns the backup's file name.
    /// </summary>
    Task<string> CreateScheduledBackupAsync();

    /// <summary>
    /// Checks the backup file, saves a safety backup of the current database, then restores the file.
    /// Returns the safety backup's file name. When the restore fails the database keeps its current data.
    /// </summary>
    Task<string> RestoreBackupAsync(string backupName);

    /// <summary>Deletes a backup file. Throws when it does not exist or cannot be deleted.</summary>
    Task DeleteBackupAsync(string backupName);
}
