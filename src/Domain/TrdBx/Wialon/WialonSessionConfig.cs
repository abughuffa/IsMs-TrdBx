namespace CleanArchitecture.Blazor.Domain;

/// <summary>
/// Configuration settings for Wialon session management
/// </summary>
public class WialonSessionConfig
{
    /// <summary>
    /// Base URL of the Wialon server (e.g., https://cms.eagleeye.ly)
    /// </summary>
    public string BaseUrl { get; set; } = "https://cms.eagleeye.ly";

    /// <summary>
    /// API token for authentication
    /// </summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>
    /// Interval in minutes between keep-alive requests to prevent session timeout
    /// </summary>
    public int KeepAliveIntervalMinutes { get; set; } = 3;

    /// <summary>
    /// Maximum session idle timeout in minutes before session is considered expired
    /// </summary>
    public int SessionTimeoutMinutes { get; set; } = 5;

    /// <summary>
    /// Maximum number of retry attempts for failed API calls
    /// </summary>
    public int MaxRetryAttempts { get; set; } = 3;

    /// <summary>
    /// Base delay in milliseconds between retry attempts (exponential backoff applied)
    /// </summary>
    public int RetryDelayMilliseconds { get; set; } = 1000;

    /// <summary>
    /// Whether to automatically reconnect when session expires
    /// </summary>
    public bool AutoReconnect { get; set; } = true;

    /// <summary>
    /// Interval in seconds between health check operations
    /// </summary>
    public int HealthCheckIntervalSeconds { get; set; } = 30;

    /// <summary>
    /// Buffer time in minutes before token expiry to trigger warning
    /// </summary>
    public int TokenExpiryBufferMinutes { get; set; } = 5;

    /// <summary>
    /// Optional CMS user name. When set together with <see cref="Password"/>, a new token is
    /// requested automatically if Wialon rejects the current one (e.g. INVALID_AUTH_TOKEN).
    /// Keep it in user secrets or environment variables, not in appsettings.json.
    /// </summary>
    public string? Username { get; set; }

    /// <summary>
    /// Optional CMS password used for automatic token renewal (see <see cref="Username"/>).
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Minimum minutes between automatic token renewal attempts, so a failing renewal
    /// does not hammer the CMS login endpoint.
    /// </summary>
    public int TokenRefreshCooldownMinutes { get; set; } = 10;

    /// <summary>
    /// Wialon billing plan name for each local <c>BillingPlan</c> value (key = enum name, e.g. "Basic",
    /// "Advanced"), used when a customer account is created. Plans are referred to by name in Wialon;
    /// when a value is missing the enum name itself is sent.
    /// </summary>
    public Dictionary<string, string> BillingPlans { get; set; } = new();

    /// <summary>
    /// Name of the Wialon resource holding the shared reports (BLogic AccessRightsPresets:
    /// "0-Major-SharedReportsRes"). Every customer user gets the "Shared reports resource" rule on it.
    /// </summary>
    public string SharedReportsResourceName { get; set; } = "0-Major-SharedReportsRes";

    /// <summary>
    /// Secret prefix of the initial password of new customer users: prefix + user name.
    /// Keep it in user secrets or environment variables, not in appsettings.json.
    /// </summary>
    public string CustomerPasswordPrefix { get; set; } = string.Empty;
}