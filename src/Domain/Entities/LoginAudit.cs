using CleanArchitecture.Blazor.Domain.Common.Entities;
using CleanArchitecture.Blazor.Domain.Identity;

namespace CleanArchitecture.Blazor.Domain.Entities;

/// <summary>One sign-in, or one failed attempt to sign in.</summary>
public class LoginAudit : IEntity<int>
{
    public int Id { get; set; }
    public DateTime LoginTimeUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Null when the attempt was made with a user name that does not exist, or the user was deleted since.</summary>
    public string? UserId { get; set; }

    public virtual ApplicationUser? User { get; set; }

    /// <summary>The user name at that time. Null for a user name that does not exist.</summary>
    public string? UserName { get; set; }

    public string? IpAddress { get; set; }
    public string? BrowserInfo { get; set; }

    /// <summary>"Local", "Passkey", or the name of the external provider.</summary>
    public string Provider { get; set; } = "Local";

    public bool Success { get; set; }
}
