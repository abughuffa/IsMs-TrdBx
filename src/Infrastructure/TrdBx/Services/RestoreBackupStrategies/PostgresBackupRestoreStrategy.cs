using System.Diagnostics;
using System.Text;
using System.Runtime.InteropServices;
using CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.DTOs;
using Npgsql;

namespace CleanArchitecture.Blazor.Infrastructure.Services.RestoreBackupStrategies;

public class PostgresBackupRestoreStrategy : IDatabaseBackupRestoreStrategy
{
    private readonly ILogger<PostgresBackupRestoreStrategy> _logger;

    public PostgresBackupRestoreStrategy(ILogger<PostgresBackupRestoreStrategy> logger)
    {
        _logger = logger;
    }

    public string BackupFileExtension => ".backup";

    public async Task<bool> CreateBackupAsync(string connectionString, string backupPath, string backupName)
    {
        var backupFile = Path.Combine(backupPath, $"{backupName}{BackupFileExtension}");
        // pg_dump writes under a temporary name; the file gets its real name only when the dump is complete,
        // so a failed or interrupted backup never appears in the list.
        var partialFile = backupFile + ".partial";
        Directory.CreateDirectory(backupPath);

        var builder = new NpgsqlConnectionStringBuilder(connectionString);

        var pgDumpPath = FindExecutable("pg_dump");
        if (string.IsNullOrEmpty(pgDumpPath))
            throw new InvalidOperationException("pg_dump utility not found. Please ensure PostgreSQL client tools are installed.");
        _logger.LogInformation("Using {Tool} from {Path}", await GetToolVersion(pgDumpPath), pgDumpPath);

        // Custom format (single file, compressed, restorable with pg_restore), including large objects.
        var arguments = new StringBuilder();
        arguments.Append($"-h {EscapeArgument(builder.Host)} ");
        arguments.Append($"-p {builder.Port} ");
        arguments.Append($"-U {EscapeArgument(builder.Username)} ");
        arguments.Append("-F c -b ");
        arguments.Append($"-f {EscapeArgument(partialFile)} ");
        arguments.Append(EscapeArgument(builder.Database));

        try
        {
            var (exitCode, error) = await RunAsync(pgDumpPath, arguments.ToString(), builder.Password);
            if (exitCode != 0)
                throw new InvalidOperationException($"PostgreSQL backup failed with exit code {exitCode}: {LastLines(error)}");

            File.Move(partialFile, backupFile, overwrite: false);
            return true;
        }
        finally
        {
            if (File.Exists(partialFile))
                File.Delete(partialFile);
        }
    }

    public async Task VerifyBackupAsync(string backupPath, string backupName)
    {
        var backupFile = Path.Combine(backupPath, backupName);
        if (!File.Exists(backupFile))
            throw new FileNotFoundException($"Backup file not found: {backupName}");

        var pgRestorePath = FindExecutable("pg_restore");
        if (string.IsNullOrEmpty(pgRestorePath))
            throw new InvalidOperationException("pg_restore utility not found. Please ensure PostgreSQL client tools are installed.");

        // Reads the file's table of contents only; the database is not touched.
        var (exitCode, error) = await RunAsync(pgRestorePath, $"--list {EscapeArgument(backupFile)}", password: null);
        if (exitCode != 0)
            throw new InvalidOperationException($"The backup file {backupName} cannot be read, so nothing was restored. {LastLines(error)}");
    }

    public async Task<bool> RestoreBackupAsync(string connectionString, string backupPath, string backupName)
    {
        var backupFile = Path.Combine(backupPath, backupName);
        if (!File.Exists(backupFile))
            throw new FileNotFoundException($"Backup file not found: {backupName}");

        var builder = new NpgsqlConnectionStringBuilder(connectionString);

        var pgRestorePath = FindExecutable("pg_restore");
        if (string.IsNullOrEmpty(pgRestorePath))
            throw new InvalidOperationException("pg_restore utility not found. Please ensure PostgreSQL client tools are installed.");

        // Disconnect other sessions so their locks do not block the restore.
        await TerminateConnections(connectionString, builder.Database);

        // --clean --if-exists drops each object before recreating it from the backup, so tables do not need
        // emptying first. --single-transaction with --exit-on-error makes the restore all or nothing: on any
        // error PostgreSQL rolls everything back and the database keeps its current data.
        var arguments = new StringBuilder();
        arguments.Append("--no-owner --no-privileges --clean --if-exists --single-transaction --exit-on-error ");
        arguments.Append($"-h {EscapeArgument(builder.Host)} ");
        arguments.Append($"-p {builder.Port} ");
        arguments.Append($"-U {EscapeArgument(builder.Username)} ");
        arguments.Append($"-d {EscapeArgument(builder.Database)} ");
        arguments.Append(EscapeArgument(backupFile));

        var (exitCode, error) = await RunAsync(pgRestorePath, arguments.ToString(), builder.Password);

        // The app's pooled connections were cut off above; drop them so the next requests open fresh ones.
        NpgsqlConnection.ClearAllPools();

        if (exitCode != 0)
            throw new InvalidOperationException(
                $"The restore failed and was rolled back; the database keeps its current data. pg_restore exit code {exitCode}: {LastLines(error)}");

        return true;
    }

    /// <summary>Runs a PostgreSQL client tool and returns its exit code and error output.</summary>
    private static async Task<(int ExitCode, string Error)> RunAsync(string fileName, string arguments, string? password)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath()
        };
        if (!string.IsNullOrEmpty(password))
            startInfo.EnvironmentVariables["PGPASSWORD"] = password;

        using var process = new Process { StartInfo = startInfo };
        var errorBuilder = new StringBuilder();
        // Read both streams so a large output cannot fill the pipe and stall the tool.
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
                lock (errorBuilder) errorBuilder.AppendLine(e.Data);
        };

        if (!process.Start())
            throw new InvalidOperationException($"Failed to start {Path.GetFileName(fileName)}.");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();

        lock (errorBuilder) return (process.ExitCode, errorBuilder.ToString());
    }

    /// <summary>The last lines of a tool's error output: where the reason for a failure is.</summary>
    private static string LastLines(string text, int count = 8)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(Environment.NewLine, lines.TakeLast(count));
    }

    private async Task<string> GetToolVersion(string toolPath)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = toolPath,
                Arguments = "--version",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var process = new Process { StartInfo = startInfo };
            process.Start();
            string output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            return output.Trim();
        }
        catch
        {
            return "Unknown version";
        }
    }

    public Task<List<RestoreBackupFileDto>> GetBackupsAsync(string backupPath)
    {
        Directory.CreateDirectory(backupPath);

        var backups = new DirectoryInfo(backupPath)
            .GetFiles("*" + BackupFileExtension)
            .Select(file => new RestoreBackupFileDto
            {
                Name = file.Name,
                Path = file.FullName,
                Size = file.Length,
                Created = file.CreationTime
            })
            .OrderByDescending(f => f.Created)
            .ToList();

        return Task.FromResult(backups);
    }

    private async Task TerminateConnections(string connectionString, string databaseName)
    {
        // Connect to template1 or postgres database
        var masterBuilder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Database = "template1",
            Pooling = false,
            ConnectionLifetime = 0
        };

        await using var connection = new NpgsqlConnection(masterBuilder.ToString());
        await connection.OpenAsync();

        // Terminate all connections to the target database except our own
        var terminateCommandText = @"
            SELECT pg_terminate_backend(pid) 
            FROM pg_stat_activity 
            WHERE datname = @databaseName 
            AND pid <> pg_backend_pid();";

        await using var command = new NpgsqlCommand(terminateCommandText, connection);
        command.Parameters.AddWithValue("@databaseName", databaseName);

        var terminatedCount = await command.ExecuteNonQueryAsync();
        _logger.LogInformation("Terminated {Count} connections to database {Database}", terminatedCount, databaseName);
    }

    private string EscapeArgument(string argument)
    {
        if (string.IsNullOrEmpty(argument))
            return argument;

        // For Windows, we need different escaping
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            // Windows command line escaping
            if (argument.Contains(" ") || argument.Contains("\""))
            {
                argument = argument.Replace("\"", "\\\"");
                return $"\"{argument}\"";
            }
            return argument;
        }
        else
        {
            // Linux/Unix escaping
            if (argument.Contains(" ") || argument.Contains("\"") || argument.Contains("'"))
            {
                argument = argument.Replace("'", "'\\''");
                return $"'{argument}'";
            }
            return argument;
        }
    }

    private string? FindExecutable(string executableName)
    {
        // Remove any extension for consistency
        string baseExecutableName = Path.GetFileNameWithoutExtension(executableName);
        
        // Platform-specific executable extensions
        bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        
        // First, check PATH
        var pathDirs = Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator);
        
        if (pathDirs != null)
        {
            var extensions = isWindows
                ? new[] { ".exe", ".cmd", ".bat", "" }
                : new[] { "" };

            foreach (var dir in pathDirs)
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                
                foreach (var ext in extensions)
                {
                    try
                    {
                        var potentialPath = Path.Combine(dir.Trim(), baseExecutableName + ext);
                        if (File.Exists(potentialPath))
                            return potentialPath;
                    }
                    catch
                    {
                        continue;
                    }
                }
            }
        }

        // Platform-specific locations
        if (isWindows)
        {
            return FindExecutableOnWindows(baseExecutableName);
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            return FindExecutableOnLinux(baseExecutableName);
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return FindExecutableOnMacOS(baseExecutableName);
        }

        return null;
    }

    private string? FindExecutableOnWindows(string baseExecutableName)
    {
        var programFilesPaths = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        };

        var versions = new[] { "18", "17", "16", "15", "14", "13", "12", "11", "10" };

        foreach (var programFiles in programFilesPaths)
        {
            if (string.IsNullOrEmpty(programFiles)) continue;
            
            foreach (var version in versions)
            {
                var paths = new[]
                {
                    Path.Combine(programFiles, "PostgreSQL", version, "bin", baseExecutableName + ".exe"),
                    Path.Combine(programFiles, "edb", "postgresql" + version, "bin", baseExecutableName + ".exe")
                };

                foreach (var path in paths)
                {
                    if (File.Exists(path))
                        return path;
                }
            }
        }

        return null;
    }

    private string? FindExecutableOnLinux(string baseExecutableName)
    {
        var linuxPaths = new[]
        {
            $"/usr/bin/{baseExecutableName}",
            $"/usr/local/bin/{baseExecutableName}",
            $"/usr/lib/postgresql/16/bin/{baseExecutableName}",
            $"/usr/lib/postgresql/15/bin/{baseExecutableName}",
            $"/usr/lib/postgresql/14/bin/{baseExecutableName}",
            $"/usr/lib/postgresql/13/bin/{baseExecutableName}",
            $"/usr/lib/postgresql/12/bin/{baseExecutableName}",
            $"/usr/pgsql-16/bin/{baseExecutableName}",
            $"/usr/pgsql-15/bin/{baseExecutableName}",
            $"/usr/pgsql-14/bin/{baseExecutableName}",
            $"/opt/postgresql/bin/{baseExecutableName}"
        };

        foreach (var path in linuxPaths)
        {
            if (File.Exists(path))
                return path;
        }

        // Try using 'which' command
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "which",
                    Arguments = baseExecutableName,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(1000);
            
            if (process.ExitCode == 0 && !string.IsNullOrEmpty(output) && File.Exists(output))
                return output;
        }
        catch
        {
            // Ignore errors
        }

        return null;
    }

    private string? FindExecutableOnMacOS(string baseExecutableName)
    {
        var macPaths = new[]
        {
            $"/usr/local/bin/{baseExecutableName}",
            $"/opt/homebrew/bin/{baseExecutableName}",
            $"/Applications/Postgres.app/Contents/Versions/latest/bin/{baseExecutableName}",
            $"/Library/PostgreSQL/16/bin/{baseExecutableName}",
            $"/Library/PostgreSQL/15/bin/{baseExecutableName}",
            $"/Library/PostgreSQL/14/bin/{baseExecutableName}"
        };

        foreach (var path in macPaths)
        {
            if (File.Exists(path))
                return path;
        }

        // Try 'which' on macOS
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "which",
                    Arguments = baseExecutableName,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(1000);
            
            if (process.ExitCode == 0 && !string.IsNullOrEmpty(output) && File.Exists(output))
                return output;
        }
        catch
        {
            // Ignore errors
        }

        return null;
    }
}
