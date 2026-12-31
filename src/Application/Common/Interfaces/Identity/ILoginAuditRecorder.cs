namespace CleanArchitecture.Blazor.Application.Common.Interfaces.Identity;

public interface ILoginAuditRecorder
{
    /// <summary>
    ///     Saves a sign-in or a failed attempt with the IP address and browser of the caller. It never throws, so a
    ///     problem here cannot stop anyone from signing in.
    /// </summary>
    /// <param name="userId">Null when the entered user name does not exist.</param>
    /// <param name="userName">
    ///     Null when the entered user name does not exist. Do not pass what was typed: people type their password there.
    /// </param>
    Task RecordAsync(string? userId, string? userName, bool success, string provider = "Local");
}
