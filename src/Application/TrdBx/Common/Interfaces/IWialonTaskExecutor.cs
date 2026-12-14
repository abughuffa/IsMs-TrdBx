namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

/// <summary>
/// Runs the pending <see cref="WialonTask"/> rows against the Wialon server, so Wialon reflects
/// the changes a daily task saved in the local database.
/// </summary>
public interface IWialonTaskExecutor
{
    /// <summary>
    /// Runs the pending tasks registered by one service log. Older pending tasks of the same units
    /// run first, so Wialon receives the changes in the order they happened. Stops at the first
    /// failure; the failed task and the ones after it stay pending and can be run again later.
    /// </summary>
    Task<WialonSyncReport> ExecuteServiceLogTasksAsync(int serviceLogId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs one pending task.
    /// </summary>
    Task<WialonSyncReport> ExecuteTaskAsync(int wialonTaskId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Outcome of a Wialon synchronization run.
/// </summary>
public sealed record WialonSyncReport(int Executed, int Pending, IReadOnlyList<string> Errors)
{
    public bool Succeeded => Errors.Count == 0;

    public static WialonSyncReport Nothing { get; } = new(0, 0, Array.Empty<string>());
}
