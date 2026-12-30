using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Enums;


namespace CleanArchitecture.Blazor.Infrastructure.Services;

/// <summary>
/// Service implementation for Wialon API integration
/// Manages session lifecycle and executes API calls
/// </summary>
public class WialonService : IWialonService, IDisposable
{
    /// <summary>
    /// Name of the HttpClient registered for this service
    /// </summary>
    public const string HttpClientName = "Wialon";

    // ========== FIELDS ==========
    
    private readonly HttpClient _httpClient;
    private readonly WialonSessionConfig _config;
    private readonly ILogger<WialonService> _logger;
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    
    // Session state
    private string? _sessionId;
    private long? _sessionUserId; // Wialon user the token belongs to
    private Timer? _keepAliveTimer;
    private Timer? _healthCheckTimer;
    private bool _isSessionActive;
    private DateTime _lastActivity;
    private DateTime _sessionStartTime;
    private CancellationTokenSource? _cts;
    private bool _disposed;
    private string _currentToken;
    
    // Metrics and logging
    private readonly List<WialonApiCall> _apiCalls = new();
    private int _totalApiCalls;
    private int _failedApiCalls;
    private string? _lastErrorMessage;

    // Token rejection state: once Wialon rejects the token, stop logging in with it
    private volatile bool _tokenRejected;
    private string? _tokenRejectedReason;
    private DateTime _lastTokenRefreshAttempt = DateTime.MinValue;
    
    // Wialon specific error codes
    private const int ERROR_SESSION_EXPIRED = 1;      // Session not found or expired
    private const int ERROR_INVALID_SESSION = 6;       // Invalid session
    private const int ERROR_TOKEN_EXPIRED = 7;         // Token expired
    private const int ERROR_ACCESS_DENIED = 3;         // Access denied
    private const int ERROR_INVALID_PARAMS = 4;        // Invalid parameters
    private const int ERROR_INVALID_AUTH_TOKEN = 8;    // INVALID_AUTH_TOKEN (wrong or revoked token)
    
    // ========== EVENTS ==========
    
    public event EventHandler<WialonSessionEventArgs>? SessionStatusChanged;
    public event EventHandler<WialonSessionEventArgs>? SessionExpired;
    public event EventHandler<WialonSessionEventArgs>? TokenExpiring;

    // ========== CONSTRUCTOR ==========
    
    public WialonService(
        HttpClient httpClient,
        IOptions<WialonSessionConfig> config,
        ILogger<WialonService> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _config = config?.Value ?? throw new ArgumentNullException(nameof(config));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _currentToken = _config.Token;
        
        // Configure HTTP client
        _httpClient.BaseAddress = new Uri(_config.BaseUrl);
        _httpClient.Timeout = TimeSpan.FromSeconds(30);
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "BlazorServer-WialonClient/1.0");
    }

    // ========== SESSION MANAGEMENT ==========

    
    /// <summary>
    /// Logs into Wialon using the configured token
    /// </summary>
    public async Task<WialonLoginResult> LoginAsync(CancellationToken cancellationToken = default)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            // If session is active, log out first
            if (_isSessionActive)
            {
                _logger.LogInformation("Session already active, logging out first");
                await LogoutInternalAsync(cancellationToken);
            }

            return await PerformLoginAsync(cancellationToken);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Performs the actual login operation to Wialon
    /// </summary>
    private async Task<WialonLoginResult> PerformLoginAsync(CancellationToken cancellationToken, bool allowTokenRefresh = true)
    {
        // The current token is already known to be rejected: don't send it again,
        // get a new one first if CMS credentials are configured.
        if (_tokenRejected && allowTokenRefresh && CanRefreshToken())
        {
            if (await TryRefreshTokenAsync(cancellationToken))
                return await PerformLoginAsync(cancellationToken, allowTokenRefresh: false);

            return new WialonLoginResult
            {
                ErrorMessage = $"Wialon token is rejected ({_tokenRejectedReason}) and automatic renewal failed. Please update the API token."
            };
        }

        _logger.LogInformation("Attempting Wialon login with token");
        
        var loginResult = new WialonLoginResult();

        try
        {
            var attemptCount = 0;
            var success = false;

            // Retry logic with exponential backoff
            while (!success && attemptCount < _config.MaxRetryAttempts)
            {
                attemptCount++;
                try
                {
                    // Build login URL with token parameter (URL encoded for safety)
                    var tokenParam = Uri.EscapeDataString(_currentToken);
                    var url = $"/wialon/ajax.html?svc=token/login&params={{\"token\":\"{tokenParam}\"}}";
                    
                    _logger.LogDebug("Login attempt {Attempt} to {BaseUrl}", attemptCount, _config.BaseUrl);
                    
                    // Execute login request
                    var response = await _httpClient.GetAsync(url, cancellationToken);
                    response.EnsureSuccessStatusCode();

                    var content = await response.Content.ReadAsStringAsync(cancellationToken);
                    _logger.LogDebug("Login response received");
                    
                    // Deserialize response
                    var loginResponse = JsonSerializer.Deserialize<WialonLoginResponse>(content);

                    if (loginResponse?.IsSuccess == true && !string.IsNullOrEmpty(loginResponse.SessionId))
                    {
                        // Login successful - store session info
                        _sessionId = loginResponse.SessionId;
                        _sessionUserId = loginResponse.User?.Id;
                        _isSessionActive = true;
                        _lastActivity = DateTime.UtcNow;
                        _sessionStartTime = DateTime.UtcNow;
                        _tokenRejected = false;
                        _tokenRejectedReason = null;

                        loginResult.Success = true;
                        loginResult.SessionId = loginResponse.SessionId;
                        loginResult.Host = loginResponse.Host;
                        loginResult.User = loginResponse.User;

                        // Start background timers
                        StartKeepAlive();
                        StartHealthCheck();
                        
                        // Raise event
                        OnSessionStatusChanged(new WialonSessionEventArgs
                        {
                            SessionId = _sessionId,
                            IsActive = true,
                            Message = "Login successful",
                            Timestamp = DateTime.UtcNow
                        });

                        _logger.LogInformation("Wialon login successful. Session ID: {SessionId}, User: {UserName}", 
                            _sessionId, loginResponse.User?.Name);
                        success = true;
                    }
                    else
                    {
                        // Login failed
                        var errorMsg = $"Login failed - Error Code: {loginResponse?.ErrorCode}, Reason: {loginResponse?.ErrorReason}";
                        _logger.LogWarning(errorMsg);
                        
                        // Token is invalid/expired - retrying with the same token cannot succeed
                        if (loginResponse is not null && IsTokenError(loginResponse.ErrorCode))
                        {
                            loginResult.ErrorMessage = $"Token is invalid or expired: {errorMsg}";
                            MarkTokenRejected(loginResponse.ErrorCode, loginResponse.ErrorReason);
                            break; // Exit retry loop
                        }
                        
                        // Retry if attempts remain
                        if (attemptCount >= _config.MaxRetryAttempts)
                        {
                            loginResult.ErrorMessage = errorMsg;
                        }
                        else
                        {
                            var delay = _config.RetryDelayMilliseconds * attemptCount;
                            _logger.LogDebug("Retrying login in {Delay}ms", delay);
                            await Task.Delay(delay, cancellationToken);
                        }
                    }
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogError(ex, "HTTP error during login attempt {Attempt}", attemptCount);
                    
                    if (attemptCount >= _config.MaxRetryAttempts)
                    {
                        loginResult.ErrorMessage = $"Network error after {attemptCount} attempts: {ex.Message}";
                    }
                    else
                    {
                        var delay = _config.RetryDelayMilliseconds * attemptCount;
                        await Task.Delay(delay, cancellationToken);
                    }
                }
                catch (JsonException ex)
                {
                    _logger.LogError(ex, "JSON deserialization error during login");
                    loginResult.ErrorMessage = $"Invalid response format: {ex.Message}";
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            loginResult.ErrorMessage = "Login operation was cancelled";
            _logger.LogWarning("Login operation cancelled");
        }
        catch (Exception ex)
        {
            loginResult.ErrorMessage = $"Unexpected error during login: {ex.Message}";
            _logger.LogError(ex, "Unexpected error during login");
        }

        _lastErrorMessage = loginResult.Success ? null : loginResult.ErrorMessage;

        // Token was rejected during this attempt: try to get a new one once.
        // (On failure TryRefreshTokenAsync replaces _lastErrorMessage with the renewal error.)
        if (!loginResult.Success && _tokenRejected && allowTokenRefresh && CanRefreshToken())
        {
            if (await TryRefreshTokenAsync(cancellationToken))
                return await PerformLoginAsync(cancellationToken, allowTokenRefresh: false);
        }

        return loginResult;
    }

    /// <summary>
    /// Logs out from the current Wialon session
    /// </summary>
    public async Task<bool> LogoutAsync(CancellationToken cancellationToken = default)
    {
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            return await LogoutInternalAsync(cancellationToken);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Internal logout implementation
    /// </summary>
    private async Task<bool> LogoutInternalAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Logging out from Wialon session");

        try
        {
            // Stop background tasks
            StopKeepAlive();
            StopHealthCheck();

            // Call Wialon logout API if session exists
            if (!string.IsNullOrEmpty(_sessionId))
            {
                var url = $"/wialon/ajax.html?svc=core/logout&sid={_sessionId}";
                var response = await _httpClient.GetAsync(url, cancellationToken);
                
                if (response.IsSuccessStatusCode)
                {
                    _logger.LogInformation("Successfully logged out session: {SessionId}", _sessionId);
                }
                else
                {
                    _logger.LogWarning("Logout request failed with status: {StatusCode}", response.StatusCode);
                }
            }

            // Clear session state
            _sessionId = null;
            _isSessionActive = false;

            // Raise event
            OnSessionStatusChanged(new WialonSessionEventArgs
            {
                SessionId = null,
                IsActive = false,
                Message = "Logged out successfully",
                Timestamp = DateTime.UtcNow
            });

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during logout");
            return false;
        }
    }

    /// <summary>
    /// Attempts to retrieve a new API token by submitting credentials to the CMS login endpoint.
    /// The CMS login endpoint issues an access_token as a query parameter on redirect when login succeeds.
    /// This method performs a POST with form data (password) and inspects the Location header for access_token.
    /// </summary>
    public async Task<string?> RetrieveTokenAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return null;

        try
        {
            var loginPath = $"/login.html?client_id=TrdBx&access_type=-1&activation_time=0&duration=2592000&flags=1&user={Uri.EscapeDataString(username)}";

            using var handler = new HttpClientHandler { AllowAutoRedirect = false };
            using var client = new HttpClient(handler)
            {
                BaseAddress = new Uri(_config.BaseUrl),
                Timeout = TimeSpan.FromSeconds(30)
            };

            var form = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("password", password)
            });

            var response = await client.PostAsync(loginPath, form, cancellationToken);

            if (response.Headers.Location != null)
            {
                var location = response.Headers.Location;
                var query = location.Query;
                var parsed = QueryHelpers.ParseQuery(query);

                if (parsed.TryGetValue("access_token", out var tokenValues))
                {
                    var token = tokenValues.FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(token))
                        return token;
                }

                var abs = location.IsAbsoluteUri
                    ? location.AbsoluteUri
                    : new Uri(client.BaseAddress!, location.ToString()).AbsoluteUri;

                var fragIndex = abs.IndexOf('#');
                if (fragIndex >= 0)
                {
                    var frag = abs[(fragIndex + 1)..];
                    var fragParsed = QueryHelpers.ParseQuery("?" + frag);
                    if (fragParsed.TryGetValue("access_token", out var fragToken))
                        return fragToken.FirstOrDefault();
                }
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!string.IsNullOrEmpty(body))
            {
                var m = Regex.Match(body, "access_token=([^&\"']+)", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    return Uri.UnescapeDataString(m.Groups[1].Value);
                }

                m = Regex.Match(body, "\"access_token\"\\s*:\\s*\"(?<tok>[^\"]+)\"",
                    RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    return m.Groups["tok"].Value;
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving token from CMS login endpoint");
            return null;
        }
    }

    /// <summary>
    /// Gets the current session ID if session is active
    /// </summary>
    public async Task<string?> GetSessionIdAsync()
    {
        await _semaphore.WaitAsync();
        try
        {
            return (_isSessionActive && !string.IsNullOrEmpty(_sessionId)) ? _sessionId : null;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Checks if the current session is still valid
    /// </summary>
    public async Task<bool> IsSessionValidAsync()
    {
        await _semaphore.WaitAsync();
        try
        {
            // Basic session existence check
            if (!_isSessionActive || string.IsNullOrEmpty(_sessionId))
            {
                _logger.LogDebug("Session invalid: Active={IsActive}, HasSessionId={HasSessionId}", 
                    _isSessionActive, !string.IsNullOrEmpty(_sessionId));
                return false;
            }

            // Check inactivity timeout
            var inactivityTime = DateTime.UtcNow - _lastActivity;
            if (inactivityTime.TotalMinutes >= _config.SessionTimeoutMinutes)
            {
                _logger.LogWarning("Session inactive for {InactivityMinutes:F1} minutes (limit: {TimeoutMinutes})", 
                    inactivityTime.TotalMinutes, _config.SessionTimeoutMinutes);
                return false;
            }
            
            // Check session age - Wialon sessions typically last up to 24 hours
            var sessionAge = DateTime.UtcNow - _sessionStartTime;
            if (sessionAge.TotalHours >= 23)
            {
                _logger.LogWarning("Session age is {SessionAgeHours:F1} hours, approaching limit", sessionAge.TotalHours);
                // Still return true but log warning for monitoring
            }
            
            return true;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Ensures a valid session exists, reconnecting if necessary
    /// </summary>
    public async Task<bool> EnsureSessionAsync(CancellationToken cancellationToken = default)
    {
        if (!await IsSessionValidAsync())
        {
            if (_tokenRejected && !CanRefreshToken())
            {
                // Don't keep sending a token Wialon has already rejected.
                _logger.LogDebug("Skipping Wialon reconnect: API token was rejected ({Reason}) and must be updated",
                    _tokenRejectedReason);
                return false;
            }

            _logger.LogWarning("Session invalid or expired, attempting to reconnect");
            var loginResult = await LoginAsync(cancellationToken);
            return loginResult.Success;
        }
        
        _logger.LogDebug("Session is valid");
        return true;
    }

    /// <summary>
    /// Updates the API token and re-establishes session
    /// </summary>
    public async Task<bool> UpdateTokenAsync(string newToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(newToken))
        {
            throw new ArgumentException("Token cannot be empty", nameof(newToken));
        }
        
        await _semaphore.WaitAsync(cancellationToken);
        try
        {
            _logger.LogInformation("Updating Wialon API token");
            _currentToken = newToken;
            var wasRejected = _tokenRejected;
            _tokenRejected = false;
            _tokenRejectedReason = null;
            
            // Re-login with new token if session was active, or if the old token had been rejected
            if (_isSessionActive || wasRejected)
            {
                if (_isSessionActive)
                    await LogoutInternalAsync(cancellationToken);
                var loginResult = await PerformLoginAsync(cancellationToken, allowTokenRefresh: false);
                return loginResult.Success;
            }
            
            return true;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Validates if the current token is still valid
    /// </summary>
    public async Task<bool> ValidateCurrentTokenAsync(CancellationToken cancellationToken = default)
    {
        // Test token by attempting a login (but don't keep the session)
        try
        {
            var tokenParam = Uri.EscapeDataString(_currentToken);
            var url = $"/wialon/ajax.html?svc=token/login&params={{\"token\":\"{tokenParam}\"}}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            
            if (!response.IsSuccessStatusCode)
                return false;
                
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            var loginResponse = JsonSerializer.Deserialize<WialonLoginResponse>(content);
            
            // If we got a session, immediately log it out
            if (loginResponse?.IsSuccess == true && !string.IsNullOrEmpty(loginResponse.SessionId))
            {
                var logoutUrl = $"/wialon/ajax.html?svc=core/logout&sid={loginResponse.SessionId}";
                await _httpClient.GetAsync(logoutUrl, cancellationToken);
                return true;
            }
            
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Token validation failed");
            return false;
        }
    }

    /// <summary>
    /// Gets detailed health status
    /// </summary>
    public async Task<WialonHealthStatus> GetHealthStatusAsync()
    {
        List<WialonApiCall> recentCalls;
        lock (_apiCalls)
        {
            // Snapshot under the same lock RecordApiCall uses, so concurrent API calls
            // cannot modify the list while it is being copied.
            recentCalls = _apiCalls.TakeLast(50).ToList();
        }

        var totalCalls = _totalApiCalls;
        var failedCalls = _failedApiCalls;

        return new WialonHealthStatus
        {
            IsHealthy = _isSessionActive && await IsSessionValidAsync(),
            IsSessionActive = _isSessionActive,
            SessionId = _sessionId,
            LastActivity = _lastActivity,
            LastHealthCheck = DateTime.UtcNow,
            LastErrorMessage = _lastErrorMessage,
            IsTokenRejected = _tokenRejected,
            TokenRejectedReason = _tokenRejectedReason,
            CanAutoRenewToken = HasRenewalCredentials,
            RecentApiCalls = recentCalls,
            TotalApiCalls = totalCalls,
            FailedApiCalls = failedCalls,
            SuccessRate = totalCalls > 0 
                ? (double)(totalCalls - failedCalls) / totalCalls * 100 
                : 100
        };
    }

    // ========== API REQUEST EXECUTION ==========
    
    /// <summary>
    /// Executes a Wialon API request with retry logic
    /// </summary>
    private async Task<WialonResponse?> ExecuteRequestAsync(
        string serviceName,
        object? parameters = null,
        CancellationToken cancellationToken = default)
        => (await ExecuteCoreAsync(serviceName, parameters, cancellationToken)).Result;

    /// <summary>
    /// Executes a Wialon API request and returns the response body as JSON, for requests
    /// whose payload is needed (search results, created item id, group members...).
    /// </summary>
    private async Task<JsonElement> ExecuteJsonAsync(
        string serviceName,
        object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        var (_, content) = await ExecuteCoreAsync(serviceName, parameters, cancellationToken);
        using var doc = JsonDocument.Parse(content);
        return doc.RootElement.Clone();
    }

    /// <summary>
    /// Wialon errors worth retrying: 5 = error performing request, 10 = limit of concurrent
    /// requests. Anything else (invalid input, access denied, duplicate unique id ...) fails the
    /// same way on every attempt. 6 ("unknown error") is not retried either: Wialon also returns
    /// it for rejected input (e.g. a password it does not accept), and repeating a create
    /// request that may have been half done is not safe.
    /// </summary>
    private static bool IsTransientApiError(int errorCode) => errorCode is 5 or 10;

    private async Task<(WialonResponse Result, string Content)> ExecuteCoreAsync(
        string serviceName,
        object? parameters,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var apiCall = new WialonApiCall { ServiceName = serviceName, Timestamp = DateTime.UtcNow };
        
        var attemptCount = 0;
        
        while (attemptCount < _config.MaxRetryAttempts)
        {
            attemptCount++;
            try
            {
                // Ensure we have a valid session before making the call
                if (!await EnsureSessionAsync(cancellationToken))
                {
                    throw new InvalidOperationException(_tokenRejected
                        ? $"Wialon API token was rejected ({_tokenRejectedReason}). Update the token on the Wialon Settings page."
                        : "Cannot establish valid session for API call");
                }
                
                var sessionId = await GetSessionIdAsync();
                if (string.IsNullOrEmpty(sessionId))
                {
                    throw new InvalidOperationException("No valid session available for API call");
                }

                // Build request URL
                var paramsJson = parameters != null ? JsonSerializer.Serialize(parameters) : "{}";
                var url = $"/wialon/ajax.html?svc={serviceName}&sid={sessionId}&params={Uri.EscapeDataString(paramsJson)}";

                _logger.LogDebug("Executing Wialon API call: {Service} (Attempt {Attempt})", serviceName, attemptCount);

                // Execute request
                var response = await _httpClient.GetAsync(url, cancellationToken);
                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var result = JsonSerializer.Deserialize<WialonResponse>(content);

                if (result == null)
                {
                    throw new InvalidOperationException($"Failed to deserialize response for service {serviceName}");
                }

                // Error 1 = invalid session: log in again and retry.
                // (Error 6 is "unknown error" and 7 is "access denied" on the requested item,
                // see https://sdk.wialon.com/wiki/en/local/remoteapi2404/apiref/errors/errors,
                // so neither means the session or the token is gone.)
                if (result.ErrorCode == ERROR_SESSION_EXPIRED)
                {
                    _logger.LogWarning("Session error detected (Code: {ErrorCode}), invalidating session...", result.ErrorCode);
                    _isSessionActive = false;
                    _sessionId = null;
                    
                    if (attemptCount < _config.MaxRetryAttempts)
                    {
                        _logger.LogInformation("Retrying after session invalidation (Attempt {Attempt}/{Max})", 
                            attemptCount + 1, _config.MaxRetryAttempts);
                        continue; // Retry with new session
                    }
                }
                
                // Update last activity timestamp
                _lastActivity = DateTime.UtcNow;
                if (!result.IsSuccess)
                {
                    // Wialon usually sends only the code; keep the raw answer for diagnosis.
                    _logger.LogDebug("Wialon {Service} returned error {Code}: {Content}", serviceName, result.ErrorCode, content);
                    throw new WialonApiException(result.ErrorCode,
                        $"{serviceName}: {result.ErrorReason ?? DescribeError(result.ErrorCode)}");
                }
                
                // Record successful API call metrics
                stopwatch.Stop();
                apiCall.IsSuccess = true;
                apiCall.DurationMs = stopwatch.ElapsedMilliseconds;
                Interlocked.Increment(ref _totalApiCalls);
                RecordApiCall(apiCall);
                
                _logger.LogDebug("API call {Service} completed in {Duration}ms", serviceName, stopwatch.ElapsedMilliseconds);

                // What was sent and answered, to see why a change does not show on Wialon.
                if (serviceName is "unit_group/update_units" or "user/update_item_access" or "core/check_accessors")
                    _logger.LogDebug("Wialon {Service} {Params} answered: {Content}", serviceName, paramsJson, content);

                return (result, content);
            }
            catch (HttpRequestException ex) when (attemptCount < _config.MaxRetryAttempts)
            {
                stopwatch.Stop();
                _logger.LogWarning(ex, "HTTP request failed, attempt {Attempt} of {Max}", 
                    attemptCount, _config.MaxRetryAttempts);
                    
                apiCall.IsSuccess = false;
                apiCall.ErrorCode = -1;
                apiCall.DurationMs = stopwatch.ElapsedMilliseconds;
                RecordApiCall(apiCall);
                
                // Exponential backoff
                var delay = _config.RetryDelayMilliseconds * attemptCount;
                await Task.Delay(delay, cancellationToken);
                stopwatch.Restart();
            }
            catch (WialonApiException ex)
            {
                apiCall.IsSuccess = false;
                apiCall.ErrorCode = ex.ErrorCode;
                apiCall.DurationMs = stopwatch.ElapsedMilliseconds;

                if (!IsTransientApiError(ex.ErrorCode) || attemptCount >= _config.MaxRetryAttempts)
                {
                    Interlocked.Increment(ref _totalApiCalls);
                    Interlocked.Increment(ref _failedApiCalls);
                    RecordApiCall(apiCall);
                    _lastErrorMessage = $"{serviceName}: {ex.Message}";
                    _logger.LogWarning("Wialon API call {Service} failed: {Message}", serviceName, ex.Message);
                    throw;
                }

                _logger.LogWarning("Wialon API error {Code}, attempt {Attempt} of {Max}", 
                    ex.ErrorCode, attemptCount, _config.MaxRetryAttempts);
                RecordApiCall(apiCall);
                
                var delay = _config.RetryDelayMilliseconds * attemptCount;
                await Task.Delay(delay, cancellationToken);
                stopwatch.Restart();
            }
        }
        
        // Record failed API call (counted in the total as well, so SuccessRate stays in 0..100)
        apiCall.IsSuccess = false;
        Interlocked.Increment(ref _totalApiCalls);
        Interlocked.Increment(ref _failedApiCalls);
        RecordApiCall(apiCall);

        _lastErrorMessage = $"{serviceName}: request failed after {_config.MaxRetryAttempts} attempts";
        throw new WialonApiException(-1, $"Request failed after {_config.MaxRetryAttempts} attempts");
    }

    /// <summary>
    /// Executes a batch request to Wialon (multiple API calls in one HTTP request)
    /// </summary>
    private async Task<List<WialonResponse>?> ExecuteBatchRequestAsync(
        object[] requests,
        CancellationToken cancellationToken = default)
    {
        await EnsureSessionAsync(cancellationToken);
        
        var sessionId = await GetSessionIdAsync();
        if (string.IsNullOrEmpty(sessionId))
        {
            throw new InvalidOperationException("No valid session available for batch request");
        }

        var jsonContent = JsonSerializer.Serialize(requests);
        var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");
        
        var url = $"/wialon/ajax.html?svc=core/batch&sid={sessionId}";
        var response = await _httpClient.PostAsync(url, content, cancellationToken);
        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);
        
        // Batch returns an array of responses
        var results = JsonSerializer.Deserialize<List<WialonResponse>>(responseContent);

        if (results == null)
        {
            throw new InvalidOperationException("Failed to deserialize batch response");
        }

        _lastActivity = DateTime.UtcNow;
        return results;
    }

    /// <summary>
    /// Records an API call for health monitoring
    /// </summary>
    private void RecordApiCall(WialonApiCall apiCall)
    {
        lock (_apiCalls)
        {
            _apiCalls.Add(apiCall);
            // Keep only last 100 calls
            while (_apiCalls.Count > 100)
            {
                _apiCalls.RemoveAt(0);
            }
        }
    }

    // ========== KEEP ALIVE & HEALTH CHECK ==========
    
    /// <summary>
    /// Sends a keep-alive request to prevent session timeout
    /// </summary>
    private async Task SendKeepAliveAsync()
    {
        try
        {
            if (!_isSessionActive || string.IsNullOrEmpty(_sessionId))
                return;

            // Use a lightweight API call to keep session alive
            var url = $"/wialon/ajax.html?svc=core/update_data_flags&sid={_sessionId}&params={{\"spec\":{{\"type\":\"user\"}},\"flags\":1}}";
            var response = await _httpClient.GetAsync(url);
            
            if (response.IsSuccessStatusCode)
            {
                _lastActivity = DateTime.UtcNow;
                _logger.LogTrace("Keep-alive sent successfully");
            }
            else
            {
                _logger.LogWarning("Keep-alive failed with status: {StatusCode}", response.StatusCode);
                await HandleSessionExpiry();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending keep-alive");
            await HandleSessionExpiry();
        }
    }

    /// <summary>
    /// Performs periodic health check on the session
    /// </summary>
    private async Task PerformHealthCheckAsync()
    {
        try
        {
            var isValid = await IsSessionValidAsync();
            if (!isValid && _isSessionActive)
            {
                _logger.LogWarning("Health check failed - session invalid");
                await HandleSessionExpiry();
            }
            else if (isValid && _isSessionActive)
            {
                // Check session age and log warning if approaching limit
                var sessionAge = DateTime.UtcNow - _sessionStartTime;
                if (sessionAge.TotalHours >= 23)
                {
                    _logger.LogWarning("Session is old ({AgeHours:F1} hours), consider reconnecting", sessionAge.TotalHours);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Health check error");
        }
    }

    /// <summary>
    /// Handles session expiry by cleaning up and attempting reconnect if configured
    /// </summary>
    private async Task HandleSessionExpiry()
    {
        var oldSessionId = _sessionId;
        _isSessionActive = false;
        _sessionId = null;
        StopKeepAlive();

        OnSessionExpired(new WialonSessionEventArgs
        {
            SessionId = oldSessionId,
            IsActive = false,
            Message = "Session expired due to inactivity or connection error",
            Timestamp = DateTime.UtcNow
        });

        if (_config.AutoReconnect && _tokenRejected && !CanRefreshToken())
        {
            _logger.LogWarning("Auto-reconnect skipped: API token was rejected and must be updated");
        }
        else if (_config.AutoReconnect)
        {
            _logger.LogInformation("Auto-reconnect enabled, attempting to re-login");
            try
            {
                // Small delay before reconnecting to avoid rapid reconnection attempts
                await Task.Delay(1000);
                await LoginAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auto-reconnect failed");
            }
        }
    }

    /// <summary>
    /// Starts the keep-alive timer
    /// </summary>
    private void StartKeepAlive()
    {
        StopKeepAlive();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        
        _keepAliveTimer = new Timer(
            async _ => 
            {
                if (!token.IsCancellationRequested)
                {
                    await SendKeepAliveAsync();
                }
            },
            null,
            TimeSpan.FromMinutes(_config.KeepAliveIntervalMinutes),
            TimeSpan.FromMinutes(_config.KeepAliveIntervalMinutes));
        
        _logger.LogInformation("Keep-alive timer started with {Interval} minute interval", 
            _config.KeepAliveIntervalMinutes);
    }

    /// <summary>
    /// Starts the health check timer
    /// </summary>
    private void StartHealthCheck()
    {
        StopHealthCheck();
        
        _healthCheckTimer = new Timer(
            async _ => await PerformHealthCheckAsync(),
            null,
            TimeSpan.FromSeconds(_config.HealthCheckIntervalSeconds),
            TimeSpan.FromSeconds(_config.HealthCheckIntervalSeconds));
        
        _logger.LogDebug("Health check timer started with {Interval} second interval", 
            _config.HealthCheckIntervalSeconds);
    }

    /// <summary>
    /// Stops the keep-alive timer
    /// </summary>
    private void StopKeepAlive()
    {
        if (_keepAliveTimer != null)
        {
            _keepAliveTimer.Dispose();
            _keepAliveTimer = null;
        }
        
        if (_cts != null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }
    }

    /// <summary>
    /// Stops the health check timer
    /// </summary>
    private void StopHealthCheck()
    {
        if (_healthCheckTimer != null)
        {
            _healthCheckTimer.Dispose();
            _healthCheckTimer = null;
        }
    }

    // ========== TOKEN REJECTION & RENEWAL ==========

    private static bool IsTokenError(int errorCode) =>
        errorCode == ERROR_TOKEN_EXPIRED ||
        errorCode == ERROR_ACCESS_DENIED ||
        errorCode == ERROR_INVALID_AUTH_TOKEN;

    private bool HasRenewalCredentials =>
        !string.IsNullOrWhiteSpace(_config.Username) && !string.IsNullOrWhiteSpace(_config.Password);

    /// <summary>
    /// True when CMS credentials are configured and the renewal cooldown has passed
    /// </summary>
    private bool CanRefreshToken() =>
        HasRenewalCredentials &&
        DateTime.UtcNow - _lastTokenRefreshAttempt >= TimeSpan.FromMinutes(Math.Max(1, _config.TokenRefreshCooldownMinutes));

    /// <summary>
    /// Records that Wialon rejected the current token, clears the session and notifies
    /// subscribers once (on the transition), so users can be told to update the token.
    /// </summary>
    private void MarkTokenRejected(int errorCode, string? reason)
    {
        var firstTime = !_tokenRejected;
        _tokenRejected = true;
        _tokenRejectedReason = string.IsNullOrWhiteSpace(reason) ? $"error {errorCode}" : $"{reason} (error {errorCode})";
        _lastErrorMessage = $"Wialon rejected the API token: {_tokenRejectedReason}";
        _isSessionActive = false;
        _sessionId = null;
        StopKeepAlive();

        if (!firstTime) return;

        _logger.LogError(
            "Wialon rejected the API token: {Reason}. Login retries stopped. {Action}",
            _tokenRejectedReason,
            HasRenewalCredentials
                ? "Trying to get a new token with the configured CMS credentials."
                : "Update the token on the Wialon Settings page or in configuration (Wialon:Token).");

        OnTokenExpiring(new WialonSessionEventArgs
        {
            SessionId = null,
            IsActive = false,
            Message = $"Wialon rejected the API token ({_tokenRejectedReason}). " +
                      (HasRenewalCredentials
                          ? "Trying to get a new token automatically."
                          : "Please update the API token."),
            Timestamp = DateTime.UtcNow
        });
    }

    /// <summary>
    /// Requests a new token from the CMS login endpoint with the configured credentials.
    /// Called with the session semaphore held.
    /// </summary>
    private async Task<bool> TryRefreshTokenAsync(CancellationToken cancellationToken)
    {
        _lastTokenRefreshAttempt = DateTime.UtcNow;
        _logger.LogInformation("Requesting a new Wialon token for CMS user {User}", _config.Username);

        var token = await RetrieveTokenAsync(_config.Username!, _config.Password!, cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            _lastErrorMessage = "Automatic token renewal failed: the CMS did not return a token. Please update the API token.";
            _logger.LogWarning("Automatic Wialon token renewal failed; next attempt in {Minutes} min",
                Math.Max(1, _config.TokenRefreshCooldownMinutes));
            return false;
        }

        _currentToken = token;
        _tokenRejected = false;
        _tokenRejectedReason = null;
        _logger.LogWarning(
            "Obtained a new Wialon token automatically. It is used until restart; update Wialon:Token in configuration to keep it.");

        OnSessionStatusChanged(new WialonSessionEventArgs
        {
            SessionId = null,
            IsActive = false,
            Message = "A new API token was obtained automatically",
            Timestamp = DateTime.UtcNow
        });
        return true;
    }

    // ========== EVENT HANDLERS ==========
    
    protected virtual void OnSessionStatusChanged(WialonSessionEventArgs e)
    {
        SessionStatusChanged?.Invoke(this, e);
    }

    protected virtual void OnSessionExpired(WialonSessionEventArgs e)
    {
        SessionExpired?.Invoke(this, e);
    }

    protected virtual void OnTokenExpiring(WialonSessionEventArgs e)
    {
        TokenExpiring?.Invoke(this, e);
    }

    // /// <summary>
    // /// Attempts to retrieve a new API token by submitting credentials to the CMS login endpoint.
    // /// The CMS login endpoint issues an access_token as a query parameter on redirect when login succeeds.
    // /// This method performs a POST with form data (password) and inspects the Location header for access_token.
    // /// </summary>
    // public async Task<string?> RetrieveTokenAsync(string username, string password, CancellationToken cancellationToken = default)
    // {
    //     if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
    //         return null;

    //     try
    //     {
    //         // Build login endpoint path (leave host to BaseAddress)
    //         var loginPath = $"/login.html?client_id=TrdBx&access_type=-1&activation_time=0&duration=2592000&flags=1&user={Uri.EscapeDataString(username)}";

    //         // Use a client that does NOT follow redirects so Location header can be inspected
    //         using var handler = new HttpClientHandler { AllowAutoRedirect = false };
    //         using var client = new HttpClient(handler) { BaseAddress = new Uri(_config.BaseUrl), Timeout = TimeSpan.FromSeconds(30) };

    //         var form = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("password", password) });

    //         var response = await client.PostAsync(loginPath, form, cancellationToken);

    //         // If the server responded with a redirect, check Location header for access_token
    //         if (response.Headers.Location != null)
    //         {
    //             var location = response.Headers.Location;

    //             // Location may be relative or absolute. Ensure we have a query to parse.
    //             var query = location.Query;

    //             // Use QueryHelpers to parse querystring into dictionary
    //             var parsed = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query);
    //             if (parsed.TryGetValue("access_token", out var tokenValues))
    //             {
    //                 var token = tokenValues.FirstOrDefault();
    //                 if (!string.IsNullOrWhiteSpace(token))
    //                     return token;
    //             }

    //             // Sometimes access_token appears as fragment (#) - try to extract from AbsoluteUri
    //             var abs = location.IsAbsoluteUri ? location.AbsoluteUri : new Uri(client.BaseAddress!, location.ToString()).AbsoluteUri;
    //             var fragIndex = abs.IndexOf('#');
    //             if (fragIndex >= 0)
    //             {
    //                 var frag = abs[(fragIndex + 1)..];
    //                 var fragParsed = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery("?" + frag);
    //                 if (fragParsed.TryGetValue("access_token", out var fragToken))
    //                     return fragToken.FirstOrDefault();
    //             }
    //         }

    //         // If no Location header with token, fallback to scanning response body for token
    //         var body = await response.Content.ReadAsStringAsync(cancellationToken);
    //         if (!string.IsNullOrEmpty(body))
    //         {
    //             var m = System.Text.RegularExpressions.Regex.Match(body, "access_token=([^&\"']+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    //             if (m.Success)
    //             {
    //                 return Uri.UnescapeDataString(m.Groups[1].Value);
    //             }

    //             // Another fallback: search for JSON containing access_token
    //             m = System.Text.RegularExpressions.Regex.Match(body, "\"access_token\"\\s*:\\s*\"(?<tok>[^\"]+)\"",
    //                 System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    //             if (m.Success)
    //             {
    //                 return m.Groups["tok"].Value;
    //             }
    //         }

    //         return null;
    //     }
    //     catch (Exception ex)
    //     {
    //         _logger.LogError(ex, "Error retrieving token from CMS login endpoint");
    //         return null;
    //     }
    // }

    // ========== WIALON API METHODS ==========
    
    /// <summary>
    /// Creates a new resource in Wialon
    /// </summary>
    public async Task<WialonResponse?> CreateResource(int creatorId, string name, string dataFlags, bool skipCreatorCheck, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            creatorId = creatorId,
            name = name,
            dataFlags = ParseFlags(dataFlags),
            skipCreatorCheck = skipCreatorCheck ? 1 : 0
        };

        return await ExecuteRequestAsync("core/create_resource", param, cancellationToken);
    }

    /// <summary>
    /// Creates a new account under a resource
    /// </summary>
    public async Task<WialonResponse?> CreateAccount(int itemId, string plan, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            itemId = itemId,
            plan = plan
        };

        return await ExecuteRequestAsync("account/create_account", param, cancellationToken);
    }

    /// <summary>
    /// Creates a new unit group
    /// </summary>
    public async Task<WialonResponse?> CreateUnitGroup(int creatorId, string name, string dataFlags, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            creatorId = creatorId,
            name = name,
            dataFlags = ParseFlags(dataFlags)
        };

        return await ExecuteRequestAsync("core/create_unit_group", param, cancellationToken);
    }

    /// <summary>
    /// Creates a new user
    /// </summary>
    public async Task<WialonResponse?> CreateUser(int creatorId, string name, string password, string dataFlags, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            creatorId = creatorId,
            name = name,
            password = password,
            dataFlags = ParseFlags(dataFlags)
        };

        return await ExecuteRequestAsync("core/create_user", param, cancellationToken);
    }

    /// <summary>
    /// Creates a new tracking unit
    /// </summary>
    public async Task<WialonResponse?> CreateUnit(int creatorId, string name, int hwTypeId, string dataFlags, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            creatorId = creatorId,
            name = name,
            hwTypeId = hwTypeId,
            dataFlags = ParseFlags(dataFlags)
        };

        return await ExecuteRequestAsync("core/create_unit", param, cancellationToken);
    }

    /// <summary>
    /// Activates or deactivates a unit
    /// </summary>
    public async Task<WialonResponse?> ActivateUnit(int itemId, string active, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            itemId = itemId,
            // Wialon expects 1 (activate) or 0 (deactivate), not a string
            active = active.Trim() is "1" || active.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) ? 1 : 0
        };

        return await ExecuteRequestAsync("unit/set_active", param, cancellationToken);
    }

    /// <summary>
    /// Deletes an item by ID
    /// </summary>
    public async Task<WialonResponse?> DeleteItem(int itemId, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            itemId = itemId
        };

        return await ExecuteRequestAsync("item/delete_item", param, cancellationToken);
    }

    /// <summary>
    /// Updates a unit's device type and unique identifier
    /// </summary>
    public async Task<WialonResponse?> UpdateUnitDeviceTypeUniqueId(int itemId, int deviceTypeId, string uniqueId, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            itemId = itemId,
            deviceTypeId = deviceTypeId,
            uniqueId = uniqueId
        };

        return await ExecuteRequestAsync("unit/update_device_type", param, cancellationToken);
    }

    /// <summary>
    /// Updates hardware parameters for a unit
    /// </summary>
    public async Task<WialonResponse?> UpdateHardwareParameters(string hwId, string action, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            hwId = hwId,
            action = action
        };

        return await ExecuteRequestAsync("unit/update_hw_params", param, cancellationToken);
    }

    /// <summary>
    /// Updates a unit's phone number
    /// </summary>
    public async Task<WialonResponse?> UpdateUnitPhoneNumber(int itemId, string phoneNumber, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            itemId = itemId,
            phoneNumber = phoneNumber
        };

        return await ExecuteRequestAsync("unit/update_phone", param, cancellationToken);
    }

    /// <summary>
    /// Updates a unit's access password
    /// </summary>
    public async Task<WialonResponse?> UpdateUnitAccessPassword(int itemId, string accessPassword, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            itemId = itemId,
            accessPassword = accessPassword
        };

        return await ExecuteRequestAsync("unit/update_access_password", param, cancellationToken);
    }

    /// <summary>
    /// Sets the members of a unit group. Wialon replaces the whole list: <paramref name="units"/>
    /// must hold every unit that should stay in the group, not only the ones to add.
    /// </summary>
    public async Task<WialonResponse?> AddRemoveUnitToUnitGroup(int itemId, int[] units, CancellationToken cancellationToken = default)
    {
        var param = new
        {
            itemId = itemId,
            units = units
        };

        return await ExecuteRequestAsync("unit_group/update_units", param, cancellationToken);
    }

    // ========== UNIT SYNCHRONIZATION ==========

    /// <summary>Base (1) + billing (4) + advanced properties (256): name, uid, hw, phone, act, crt, bact</summary>
    private const long UnitSyncFlags = 1 | 4 | 256;

    /// <summary>Billing properties flag (4): "crt" and "bact"</summary>
    private const long BillingFlags = 4;

    /// <summary>Base flag (1) of a unit group: includes "u", the list of member unit ids</summary>
    private const long GroupBaseFlags = 1;

    // Wialon answers core/search_item with "access denied" (7) or "invalid input" (4)
    // when the item does not exist or the session user cannot see it.
    private static bool IsItemNotFound(int errorCode) => errorCode is 4 or 7;

    /// <inheritdoc />
    public async Task<WialonUnitInfo?> GetUnitByIdAsync(long unitId, CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await ExecuteJsonAsync("core/search_item", new { id = unitId, flags = UnitSyncFlags }, cancellationToken);
            return json.TryGetProperty("item", out var item) && item.ValueKind == JsonValueKind.Object
                ? ParseUnit(item)
                : null;
        }
        catch (WialonApiException ex) when (IsItemNotFound(ex.ErrorCode))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<WialonUnitInfo?> FindUnitByUniqueIdAsync(string uniqueId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(uniqueId)) return null;

        var param = new
        {
            spec = new
            {
                itemsType = "avl_unit",
                propName = "sys_unique_id",
                propValueMask = uniqueId.Trim(),
                sortType = "sys_name"
            },
            force = 1,
            flags = UnitSyncFlags,
            from = 0,
            to = 0
        };

        var json = await ExecuteJsonAsync("core/search_items", param, cancellationToken);
        if (!json.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;

        // propValueMask is a mask, so keep only an exact match
        return items.EnumerateArray()
            .Select(ParseUnit)
            .FirstOrDefault(u => string.Equals(u.UniqueId?.Trim(), uniqueId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public async Task<long> CreateUnitAsync(long creatorId, string name, long hwTypeId, CancellationToken cancellationToken = default)
    {
        var json = await ExecuteJsonAsync("core/create_unit",
            new { creatorId, name, hwTypeId, dataFlags = 1L }, cancellationToken);

        if (json.TryGetProperty("item", out var item) && item.TryGetProperty("id", out var id))
            return id.GetInt64();

        throw new WialonApiException(-1, "core/create_unit did not return the id of the new unit");
    }

    /// <inheritdoc />
    public async Task SetUnitActiveAsync(long unitId, bool active, CancellationToken cancellationToken = default)
        => await ExecuteJsonAsync("unit/set_active", new { itemId = unitId, active = active ? 1 : 0 }, cancellationToken);

    /// <inheritdoc />
    public async Task UpdateItemNameAsync(long itemId, string name, CancellationToken cancellationToken = default)
        => await ExecuteJsonAsync("item/update_name", new { itemId, name }, cancellationToken);

    /// <inheritdoc />
    public async Task<long?> GetUserAccountIdAsync(long userId, CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await ExecuteJsonAsync("core/search_item", new { id = userId, flags = BillingFlags }, cancellationToken);
            return json.TryGetProperty("item", out var item) && TryGetLong(item, "bact", out var account) && account > 0
                ? account
                : null;
        }
        catch (WialonApiException ex) when (IsItemNotFound(ex.ErrorCode))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task ChangeAccountAsync(long itemId, long accountId, CancellationToken cancellationToken = default)
        => await ExecuteJsonAsync("account/change_account", new { itemId, resourceId = accountId }, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<long>> GetUnitGroupUnitsAsync(long groupId, CancellationToken cancellationToken = default)
    {
        var json = await ExecuteJsonAsync("core/search_item", new { id = groupId, flags = GroupBaseFlags }, cancellationToken);
        if (json.TryGetProperty("item", out var item)
            && item.TryGetProperty("u", out var units)
            && units.ValueKind == JsonValueKind.Array)
        {
            return units.EnumerateArray().Select(u => u.GetInt64()).ToList();
        }

        return Array.Empty<long>();
    }

    /// <inheritdoc />
    public async Task SetUnitGroupUnitsAsync(long groupId, IEnumerable<long> unitIds, CancellationToken cancellationToken = default)
        => await ExecuteJsonAsync("unit_group/update_units",
            new { itemId = groupId, units = unitIds.Distinct().ToArray() }, cancellationToken);

    // ========== BULK READS (reports) ==========

    /// <summary>Every item of a type visible to the session user (sys_name mask "*"), in one call.</summary>
    private async Task<IReadOnlyList<JsonElement>> SearchAllAsync(string itemsType, long flags, CancellationToken cancellationToken)
    {
        var param = new
        {
            spec = new { itemsType, propName = "sys_name", propValueMask = "*", sortType = "sys_name" },
            force = 1,
            flags,
            from = 0,
            to = 0 // 0 = no upper limit
        };

        var json = await ExecuteJsonAsync("core/search_items", param, cancellationToken);
        return json.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().ToList()
            : Array.Empty<JsonElement>();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WialonUnitInfo>> ListUnitsAsync(CancellationToken cancellationToken = default)
        => (await SearchAllAsync("avl_unit", UnitSyncFlags, cancellationToken)).Select(ParseUnit).ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<long, long>> ListUserAccountsAsync(CancellationToken cancellationToken = default)
    {
        var accounts = new Dictionary<long, long>();
        foreach (var item in await SearchAllAsync("user", 1 | BillingFlags, cancellationToken))
        {
            if (TryGetLong(item, "id", out var id) && TryGetLong(item, "bact", out var account) && account > 0)
                accounts[id] = account;
        }
        return accounts;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<long, IReadOnlyList<long>>> ListUnitGroupMembersAsync(CancellationToken cancellationToken = default)
    {
        var groups = new Dictionary<long, IReadOnlyList<long>>();
        foreach (var item in await SearchAllAsync("avl_unit_group", GroupBaseFlags, cancellationToken))
        {
            if (!TryGetLong(item, "id", out var id)) continue;
            groups[id] = item.TryGetProperty("u", out var units) && units.ValueKind == JsonValueKind.Array
                ? units.EnumerateArray().Select(u => u.GetInt64()).ToList()
                : Array.Empty<long>();
        }
        return groups;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WialonItemInfo>> ListItemsAsync(string itemsType, CancellationToken cancellationToken = default)
        => (await SearchAllAsync(itemsType, 1 | BillingFlags, cancellationToken)).Select(ParseItem).ToList();

    private static WialonItemInfo ParseItem(JsonElement item)
    {
        TryGetLong(item, "id", out var id);
        TryGetLong(item, "crt", out var crt);
        TryGetLong(item, "bact", out var bact);
        return new WialonItemInfo { Id = id, Name = GetString(item, "nm"), CreatorId = crt, AccountId = bact };
    }

    private static WialonUnitInfo ParseUnit(JsonElement item)
    {
        TryGetLong(item, "id", out var id);
        TryGetLong(item, "hw", out var hw);
        TryGetLong(item, "act", out var act);
        TryGetLong(item, "crt", out var crt);
        TryGetLong(item, "bact", out var bact);

        return new WialonUnitInfo
        {
            Id = id,
            Name = GetString(item, "nm"),
            UniqueId = GetString(item, "uid"),
            HwTypeId = hw,
            Phone = GetString(item, "ph"),
            IsActive = act == 1,
            CreatorId = crt,
            AccountId = bact
        };
    }

    private static string? GetString(JsonElement item, string name)
        => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryGetLong(JsonElement item, string name, out long value)
    {
        value = 0;
        if (!item.TryGetProperty(name, out var prop)) return false;
        switch (prop.ValueKind)
        {
            case JsonValueKind.Number: return prop.TryGetInt64(out value);
            case JsonValueKind.True: value = 1; return true;
            case JsonValueKind.False: value = 0; return true;
            case JsonValueKind.String: return long.TryParse(prop.GetString(), out value);
            default: return false;
        }
    }

    /// <summary>
    /// Meaning of a Wialon error code (https://sdk.wialon.com/wiki/en/local/remoteapi2404/apiref/errors/errors).
    /// </summary>
    private static string DescribeError(int code) => code switch
    {
        1 => "invalid session",
        2 => "invalid service name",
        3 => "invalid result",
        4 => "invalid input",
        5 => "error performing request",
        6 => "unknown error (for create requests this usually means missing rights: the API token must have full access, and the creator user needs \"act as given user\")",
        7 => "access denied",
        8 => "invalid user name or password",
        9 => "authorization server is unavailable",
        10 => "reached limit of concurrent requests",
        14 => "billing error",
        1002 => "an item with this unique property already exists, or billing restriction",
        2006 => "cannot transfer the unit to this account",
        2008 => "user has no access to the unit after transfer",
        _ => $"error code {code}"
    };

    /// <summary>Wialon data flags are numbers; the older API methods receive them as strings.</summary>
    private static long ParseFlags(string dataFlags) => long.TryParse(dataFlags, out var flags) ? flags : 1;

    // ========== CUSTOMER PROVISIONING ==========

    /// <inheritdoc />
    public async Task<long?> GetSessionUserIdAsync(CancellationToken cancellationToken = default)
    {
        if (!await EnsureSessionAsync(cancellationToken))
            return null;
        return _sessionUserId is > 0 ? _sessionUserId : null;
    }

    /// <inheritdoc />
    public async Task<WialonItemInfo?> FindItemByNameAsync(string itemsType, string name, long? creatorId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        var param = new
        {
            spec = new
            {
                itemsType,
                propName = "sys_name",
                propValueMask = name.Trim(),
                sortType = "sys_name"
            },
            force = 1,
            flags = 1 | 4, // base (id, nm) + billing (crt, bact)
            from = 0,
            to = 0
        };

        var json = await ExecuteJsonAsync("core/search_items", param, cancellationToken);
        if (!json.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;

        // propValueMask is a mask (it accepts * and ?), so keep exact matches only
        var matches = items.EnumerateArray()
            .Select(ParseItem)
            .Where(i => string.Equals(i.Name?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

        return creatorId is long creator
            ? matches.FirstOrDefault(i => i.CreatorId == creator)
            : matches.FirstOrDefault();
    }

    /// <inheritdoc />
    public Task<long> CreateUserAsync(long creatorId, string name, string password, CancellationToken cancellationToken = default)
        => CreateItemAsync("core/create_user", new { creatorId, name, password, dataFlags = 1L }, cancellationToken);

    /// <inheritdoc />
    public async Task<long> CreateAccountAsync(long creatorId, string name, BillingPlan plan, CancellationToken cancellationToken = default)
    {
        // An account is a resource created on behalf of the account's user, turned into an
        // account with a billing plan (referred to by name). See
        // https://help.wialon.com/en/api/expert-articles/introduction-to-sdk/creation-of-accounts-and-units
        var resourceId = await CreateItemAsync("core/create_resource",
            new { creatorId, name, dataFlags = 1L, skipCreatorCheck = 0 }, cancellationToken);

        await ExecuteJsonAsync("account/create_account",
            new { itemId = resourceId, plan = BillingPlanName(plan) }, cancellationToken);

        return resourceId;
    }

    /// <inheritdoc />
    public Task<long> CreateUnitGroupAsync(long creatorId, string name, CancellationToken cancellationToken = default)
        => CreateItemAsync("core/create_unit_group", new { creatorId, name, dataFlags = 1L }, cancellationToken);

    /// <inheritdoc />
    public string SharedReportsResourceName => _config.SharedReportsResourceName;

    /// <inheritdoc />
    public string CustomerPasswordPrefix => _config.CustomerPasswordPrefix;

    /// <inheritdoc />
    public async Task SetItemAccessAsync(long userId, long itemId, long accessMask, CancellationToken cancellationToken = default)
        => await ExecuteJsonAsync("user/update_item_access", new { userId, itemId, accessMask }, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<long, long>> GetItemAccessorsAsync(long itemId, CancellationToken cancellationToken = default)
        => (await CheckAccessorsAsync(itemId, withDirectAccess: false, cancellationToken)).ToDictionary(a => a.Key, a => a.Value.Combined);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<long, WialonItemAccess>> GetItemAccessDetailsAsync(long itemId, CancellationToken cancellationToken = default)
        => CheckAccessorsAsync(itemId, withDirectAccess: true, cancellationToken);

    private async Task<IReadOnlyDictionary<long, WialonItemAccess>> CheckAccessorsAsync(long itemId, bool withDirectAccess, CancellationToken cancellationToken)
    {
        // Response: { "<itemId>": { "<userId>": <mask> } } or { "acl": <mask>, "dacl": <mask> } per
        // user. "dacl" (direct rights) comes only with flags = 1.
        var json = await ExecuteJsonAsync("core/check_accessors",
            new { items = new[] { itemId }, flags = withDirectAccess ? 1 : 0 }, cancellationToken);
        var result = new Dictionary<long, WialonItemAccess>();

        if (json.ValueKind != JsonValueKind.Object
            || !json.TryGetProperty(itemId.ToString(System.Globalization.CultureInfo.InvariantCulture), out var users)
            || users.ValueKind != JsonValueKind.Object)
            return result;

        foreach (var user in users.EnumerateObject())
        {
            if (!long.TryParse(user.Name, out var userId)) continue;

            if (user.Value.ValueKind != JsonValueKind.Object)
            {
                if (TryGetMask(user.Value, out var plain)) result[userId] = new WialonItemAccess(null, plain);
                continue;
            }

            var hasCombined = user.Value.TryGetProperty("acl", out var acl) & TryGetMask(acl, out var combined);
            var hasDirect = user.Value.TryGetProperty("dacl", out var dacl) & TryGetMask(dacl, out var direct);
            if (hasCombined || hasDirect)
                result[userId] = new WialonItemAccess(hasDirect ? direct : null, combined);
        }

        return result;
    }

    private static bool TryGetMask(JsonElement value, out long mask)
    {
        mask = 0;
        if (value.ValueKind != JsonValueKind.Number) return false;
        if (value.TryGetInt64(out mask)) return true;
        if (!value.TryGetUInt64(out var unsigned)) return false;
        mask = unchecked((long)unsigned);
        return true;
    }

    /// <summary>Runs a core/create_* request and returns the id of the created item.</summary>
    private async Task<long> CreateItemAsync(string serviceName, object parameters, CancellationToken cancellationToken)
    {
        var json = await ExecuteJsonAsync(serviceName, parameters, cancellationToken);
        if (json.TryGetProperty("item", out var item) && TryGetLong(item, "id", out var id) && id > 0)
            return id;

        throw new WialonApiException(-1, $"{serviceName} did not return the id of the new item");
    }

    /// <summary>Wialon name of a billing plan, from the Wialon:BillingPlans setting; the enum name when not configured.</summary>
    private string BillingPlanName(BillingPlan plan)
        => _config.BillingPlans.TryGetValue(plan.ToString(), out var name) && !string.IsNullOrWhiteSpace(name)
            ? name
            : plan.ToString();

    // ========== DISPOSAL ==========
    
    public void Dispose()
    {
        if (_disposed) return;
        
        StopKeepAlive();
        StopHealthCheck();
        _semaphore?.Dispose();
        
        // Synchronous logout attempt during disposal
        if (_isSessionActive && !string.IsNullOrEmpty(_sessionId))
        {
            try
            {
                var url = $"/wialon/ajax.html?svc=core/logout&sid={_sessionId}";
                _httpClient.GetAsync(url).Wait(TimeSpan.FromSeconds(5));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to logout during dispose");
            }
        }
        
        _disposed = true;
    }
}