// Application.Common.Interfaces
using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.DTOs;

namespace CleanArchitecture.Blazor.Application.Common.Interfaces;
public interface IDatabaseBackupRestoreStrategy
{
    Task<bool> CreateBackupAsync(string connectionString, string backupPath, string backupName);

    /// <summary>Throws when the backup file is missing or cannot be read. Does not touch the database.</summary>
    Task VerifyBackupAsync(string backupPath, string backupName);

    Task<bool> RestoreBackupAsync(string connectionString, string backupPath, string backupName);
    Task<List<RestoreBackupFileDto>> GetBackupsAsync(string backupPath);
    string BackupFileExtension { get; }
}
