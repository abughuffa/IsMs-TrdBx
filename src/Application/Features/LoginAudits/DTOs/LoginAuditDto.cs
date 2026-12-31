namespace CleanArchitecture.Blazor.Application.Features.LoginAudits.DTOs;

public class LoginAuditDto
{
    public int Id { get; set; }
    public DateTime LoginTimeUtc { get; set; }
    public string? UserName { get; set; }
    public string? IpAddress { get; set; }
    public string? BrowserInfo { get; set; }
    public string Provider { get; set; } = string.Empty;
    public bool Success { get; set; }
}
