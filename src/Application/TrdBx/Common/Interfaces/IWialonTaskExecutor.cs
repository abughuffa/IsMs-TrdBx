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

public static class WialonSyncReportExtensions
{
    /// <summary>
    /// The command's result after its Wialon tasks ran: success, plus a warning when some tasks
    /// failed. The local change is already saved, and the failed tasks stay pending so they can be
    /// run again from "View Wialon Tasks".
    /// </summary>
    public static Result<int> ToResult(this WialonSyncReport report, int id) =>
        report.Succeeded
            ? Result<int>.Success(id)
            : Result<int>.SuccessWithWarnings(id,
                [AppText.Get("Saved, but Wialon was not fully updated ({0} task(s) still pending): {1}", report.Pending, string.Join("; ", report.Errors))]);
}
