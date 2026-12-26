using Microsoft.Extensions.Caching.Memory;

namespace CleanArchitecture.Blazor.Server.UI.Services;

/// <summary>A report as it was generated, and when (UTC).</summary>
public sealed record CachedReport<T>(T Report, DateTime GeneratedAtUtc);

/// <summary>
/// Keeps the last generated result of each report page, so opening a report shows it again instead
/// of querying the database. Reports are generated only when the user presses Generate or Refresh.
/// Shared by all users (the reports do not depend on who is signed in). An entry is kept until it is
/// refreshed, the app restarts, or it goes unused for <see cref="UnusedLifetime"/>.
/// </summary>
public sealed class ReportResultCache
{
    private static readonly TimeSpan UnusedLifetime = TimeSpan.FromDays(1);
    private readonly IMemoryCache _cache;

    public ReportResultCache(IMemoryCache cache) => _cache = cache;

    /// <summary>The cached result for these report parameters, or null when it was never generated.</summary>
    public CachedReport<T>? Get<T>(string parameters) =>
        _cache.TryGetValue(Key<T>(parameters), out CachedReport<T>? cached) ? cached : null;

    /// <summary>Stores a freshly generated result, replacing any earlier one for the same parameters.</summary>
    public CachedReport<T> Set<T>(string parameters, T report)
    {
        var cached = new CachedReport<T>(report, DateTime.UtcNow);
        _cache.Set(Key<T>(parameters), cached, new MemoryCacheEntryOptions { SlidingExpiration = UnusedLifetime });
        return cached;
    }

    private static string Key<T>(string parameters) => $"report-result:{typeof(T).FullName}:{parameters}";
}
