using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Caching;

namespace CleanArchitecture.Blazor.Application.Features.Invoices.Caching;
/// <summary>
/// Static class for managing cache keys and expiration for Invoice-related data.
/// </summary>
public static class InvoiceCacheKey
{
    public const string GetAllCacheKey = "all-Invoices";



    public static string GetPaginationCacheKey(string parameters)
    {
        return $"InvoiceCacheKey:InvoicesWithPaginationQuery,{parameters}";
    }
    public static string GetExportCacheKey(string parameters)
    {
        return $"InvoiceCacheKey:ExportCacheKey,{parameters}";
    }
    public static string GetByIdCacheKey(string parameters)
    {
        return $"InvoiceCacheKey:GetByIdCacheKey,{parameters}";
    }
    public static IEnumerable<string> Tags => new string[] { "invoice" };

    /// <summary>For the commands that put service logs on an invoice or release them.</summary>
    public static IEnumerable<string> TagsWithServiceLogs => [.. Tags, .. ServiceLogCacheKey.Tags];

    // public static void Refresh()
    // {
    //     FusionCacheFactory.RemoveByTags(Tags);
    // }
}

