// Infrastructure.Services
using System.Globalization;
using System.Text.RegularExpressions;
using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup;
using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.DTOs;
using CleanArchitecture.Blazor.Infrastructure.Configurations;
using Microsoft.AspNetCore.Hosting;
using ZiggyCreatures.Caching.Fusion;

public class BackupRestoreService : IBackupRestoreService
{
    private const string TimestampFormat = "yyyyMMdd-HHmmss";

    // One backup, restore or delete at a time across the whole app (pages and the daily job):
    // a restore must never overlap another operation.
    private static readonly SemaphoreSlim OperationLock = new(1, 1);

    private static readonly Regex NamePattern = new(BackupNames.Pattern, RegexOptions.Compiled);

    private readonly IDatabaseBackupRestoreStrategy _strategy;
    private readonly IWebHostEnvironment _environment;
    private readonly DatabaseSettings _databaseSettings;
    private readonly IFusionCache _cache;
    private readonly ILogger<BackupRestoreService> _logger;

    public BackupRestoreService(
        IDatabaseBackupRestoreStrategy strategy,
        IWebHostEnvironment environment,
        IOptions<DatabaseSettings> databaseSettings,
        IFusionCache cache,
        ILogger<BackupRestoreService> logger)
    {
        _strategy = strategy;
        _environment = environment;
        _databaseSettings = databaseSettings.Value;
        _cache = cache;
        _logger = logger;
    }

    private BackupSettings Settings => _databaseSettings.BackupSettings;

    public async Task<List<RestoreBackupFileDto>> GetBackupsAsync()
    {
        try
        {
            return await _strategy.GetBackupsAsync(GetBackupPath());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving backups");
            throw;
        }
    }

    public async Task<string> CreateBackupAsync(string backupName)
    {
        backupName = (backupName ?? string.Empty).Trim();
        if (backupName.Length == 0 || backupName.Length > BackupNames.MaxLength || !NamePattern.IsMatch(backupName))
            throw new ArgumentException("Use only letters, digits, '-' and '_' in the backup name, and start it with a letter or digit.");
        if (BackupNames.IsAutomatic(backupName))
            throw new ArgumentException($"Names starting with '{BackupNames.DailyPrefix}-' or '{BackupNames.SafetyPrefix}-' are kept for automatic backups.");

        await EnterAsync("create a backup");
        try
        {
            if (File.Exists(Path.Combine(GetBackupPath(), backupName + _strategy.BackupFileExtension)))
                throw new InvalidOperationException($"A backup named {backupName} already exists. Choose another name.");

            var fileName = await CreateBackupCoreAsync(backupName);
            _logger.LogInformation("Backup created: {BackupFile}", fileName);

            var copyError = CopyToSecondLocation(fileName);
            if (copyError is not null)
                throw new InvalidOperationException($"Backup {fileName} was created, but copying it to the second location failed: {copyError}");

            return fileName;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating backup: {BackupName}", backupName);
            throw;
        }
        finally
        {
            OperationLock.Release();
        }
    }

    public async Task<string> CreateScheduledBackupAsync()
    {
        await EnterAsync("run the daily backup");
        try
        {
            var fileName = await CreateBackupCoreAsync($"{BackupNames.DailyPrefix}-{DateTime.Now.ToString(TimestampFormat, CultureInfo.InvariantCulture)}");
            _logger.LogInformation("Daily backup created: {BackupFile}", fileName);

            // The backup itself succeeded; a failed copy is logged rather than failing the job, since a retry
            // would only create another backup.
            CopyToSecondLocation(fileName);
            DeleteExpiredBackups();
            return fileName;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The daily backup failed");
            throw;
        }
        finally
        {
            OperationLock.Release();
        }
    }

    public async Task<string> RestoreBackupAsync(string backupName)
    {
        await EnterAsync("restore a backup");
        try
        {
            var backupPath = GetBackupPath();
            ResolveExistingBackup(backupName);

            // 1. Check the file can be read before touching anything.
            await _strategy.VerifyBackupAsync(backupPath, backupName);

            // 2. Keep a copy of the current data, so the restore can be undone.
            string safetyBackup;
            try
            {
                safetyBackup = await CreateBackupCoreAsync($"{BackupNames.SafetyPrefix}-{DateTime.Now.ToString(TimestampFormat, CultureInfo.InvariantCulture)}");
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"The safety backup of the current database failed, so nothing was restored. {ex.Message}", ex);
            }
            _logger.LogInformation("Safety backup {SafetyBackup} created before restoring {BackupName}", safetyBackup, backupName);
            CopyToSecondLocation(safetyBackup);

            // 3. Restore. The strategy restores in a single transaction: on failure the current data stays.
            if (!await _strategy.RestoreBackupAsync(_databaseSettings.ConnectionString, backupPath, backupName))
                throw new NotSupportedException("Restore is not supported for this database provider.");

            // 4. Drop cached data read before the restore. Fail-safe is off so old values are not served again.
            await _cache.ClearAsync(allowFailSafe: false);

            _logger.LogWarning("Database restored from {BackupName}; safety backup {SafetyBackup}", backupName, safetyBackup);
            return safetyBackup;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restoring backup: {BackupName}", backupName);
            throw;
        }
        finally
        {
            OperationLock.Release();
        }
    }

    public async Task DeleteBackupAsync(string backupName)
    {
        await EnterAsync("delete a backup");
        try
        {
            // Only the file in the backup folder; its copy in the second location is kept on purpose.
            File.Delete(ResolveExistingBackup(backupName));
            _logger.LogInformation("Backup deleted: {BackupName}", backupName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting backup: {BackupName}", backupName);
            throw;
        }
        finally
        {
            OperationLock.Release();
        }
    }

    /// <summary>Creates a backup; the caller holds <see cref="OperationLock"/>.</summary>
    private async Task<string> CreateBackupCoreAsync(string backupName)
    {
        if (!await _strategy.CreateBackupAsync(_databaseSettings.ConnectionString, GetBackupPath(), backupName))
            throw new NotSupportedException("Backup is not supported for this database provider.");
        return $"{backupName}{_strategy.BackupFileExtension}";
    }

    /// <summary>
    /// The full path of an existing backup file. The name must be a plain file name of a backup in the
    /// backup folder: no folders, no "..", the backup extension.
    /// </summary>
    private string ResolveExistingBackup(string backupName)
    {
        var folder = Path.GetFullPath(GetBackupPath());
        if (string.IsNullOrWhiteSpace(backupName)
            || backupName != Path.GetFileName(backupName)
            || backupName.Contains("..", StringComparison.Ordinal)
            || backupName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !backupName.EndsWith(_strategy.BackupFileExtension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"{backupName} is not a valid backup file name.");

        var fullPath = Path.GetFullPath(Path.Combine(folder, backupName));
        if (!fullPath.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException($"{backupName} is not a valid backup file name.");
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Backup file not found: {backupName}");
        return fullPath;
    }

    /// <summary>Copies a new backup to <see cref="BackupSettings.CopyToPath"/>. Returns the error, or null.</summary>
    private string? CopyToSecondLocation(string fileName)
    {
        var copyFolder = GetCopyPath();
        if (copyFolder is null)
            return null;

        try
        {
            Directory.CreateDirectory(copyFolder);
            var target = Path.Combine(copyFolder, fileName);
            var partial = target + ".partial";
            // Copy under a temporary name first, so an interrupted copy never looks like a complete backup.
            File.Copy(Path.Combine(GetBackupPath(), fileName), partial, overwrite: true);
            File.Move(partial, target, overwrite: false);
            _logger.LogInformation("Backup {BackupFile} copied to {CopyFolder}", fileName, copyFolder);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Copying backup {BackupFile} to {CopyFolder} failed", fileName, copyFolder);
            return ex.Message;
        }
    }

    /// <summary>
    /// Deletes automatic backups older than <see cref="BackupSettings.RetentionDays"/> in both folders,
    /// always keeping the newest <see cref="BackupSettings.KeepAtLeast"/>. Manual backups are never touched.
    /// </summary>
    private void DeleteExpiredBackups()
    {
        if (Settings.RetentionDays <= 0)
            return;

        var cutoff = DateTime.Now.AddDays(-Settings.RetentionDays);
        foreach (var folder in new[] { GetBackupPath(), GetCopyPath() }.OfType<string>().Where(Directory.Exists))
        {
            var automatic = Directory.GetFiles(folder, "*" + _strategy.BackupFileExtension)
                .Select(path => new { Path = path, Name = Path.GetFileNameWithoutExtension(path) })
                .Where(f => BackupNames.IsAutomatic(f.Name))
                .Select(f => new { f.Path, Taken = TakenAt(f.Name, f.Path) })
                .OrderByDescending(f => f.Taken)
                .ToList();

            foreach (var file in automatic.Skip(Math.Max(0, Settings.KeepAtLeast)).Where(f => f.Taken < cutoff))
            {
                try
                {
                    File.Delete(file.Path);
                    _logger.LogInformation("Expired backup deleted: {BackupFile}", file.Path);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not delete expired backup {BackupFile}", file.Path);
                }
            }
        }
    }

    /// <summary>When an automatic backup was taken: the timestamp in its name, else the file's write time.</summary>
    private static DateTime TakenAt(string name, string path)
    {
        var stamp = name[(name.IndexOf('-') + 1)..];
        return DateTime.TryParseExact(stamp, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken)
            ? taken
            : File.GetLastWriteTime(path);
    }

    private static async Task EnterAsync(string action)
    {
        if (!await OperationLock.WaitAsync(TimeSpan.Zero))
            throw new InvalidOperationException($"Another backup or restore is running. Wait for it to finish, then {action} again.");
    }

    private string GetBackupPath() => ToFullPath(Settings.Path is { Length: > 0 } path ? path : "Backups");

    private string? GetCopyPath() => string.IsNullOrWhiteSpace(Settings.CopyToPath) ? null : ToFullPath(Settings.CopyToPath);

    // A relative path is under the content root.
    private string ToFullPath(string path) => Path.IsPathRooted(path) ? path : Path.Combine(_environment.ContentRootPath, path);
}
