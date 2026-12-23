namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup;

/// <summary>Naming rules for backup files.</summary>
public static class BackupNames
{
    /// <summary>Prefix of the backups the daily job creates.</summary>
    public const string DailyPrefix = "Daily";

    /// <summary>Prefix of the backup taken automatically before every restore.</summary>
    public const string SafetyPrefix = "PreRestore";

    public const int MaxLength = 100;

    /// <summary>Letters and digits, then letters, digits, '-' or '_'.</summary>
    public const string Pattern = @"^[\p{L}\p{N}][\p{L}\p{N}_-]*$";

    /// <summary>
    /// True for the names automatic backups use. Retention deletes only these, so people cannot
    /// give a manual backup such a name.
    /// </summary>
    public static bool IsAutomatic(string? name) =>
        name is not null &&
        (name.StartsWith(DailyPrefix + "-", StringComparison.OrdinalIgnoreCase) ||
         name.StartsWith(SafetyPrefix + "-", StringComparison.OrdinalIgnoreCase));
}
