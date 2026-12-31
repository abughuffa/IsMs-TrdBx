using CleanArchitecture.Blazor.Infrastructure.Extensions;
using Microsoft.AspNetCore.Http;

namespace CleanArchitecture.Blazor.Infrastructure.Services.Identity;

public class LoginAuditRecorder(
    IApplicationDbContextFactory dbContextFactory,
    IClientInfoAccessor clientInfoAccessor,
    IHttpContextAccessor httpContextAccessor,
    ILogger<LoginAuditRecorder> logger) : ILoginAuditRecorder
{
    private const int MaxLength = 450;

    public async Task RecordAsync(string? userId, string? userName, bool success, string provider = "Local")
    {
        try
        {
            // The login form runs over SignalR, where the hub filter supplies the client; the endpoints have a request.
            var client = clientInfoAccessor.Current;
            var http = httpContextAccessor.HttpContext;
            await using var db = await dbContextFactory.CreateAsync();
            db.LoginAudits.Add(new LoginAudit
            {
                UserId = userId,
                UserName = userName,
                IpAddress = Shorten(client?.IpAddress ?? http?.GetClientIp()),
                BrowserInfo = Shorten(client?.UserAgent ?? http?.GetUserAgent()),
                Provider = provider,
                Success = success
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to save the login audit of user {UserId}", userId);
        }
    }

    private static string? Shorten(string? text) => text?.Length > MaxLength ? text[..MaxLength] : text;
}
