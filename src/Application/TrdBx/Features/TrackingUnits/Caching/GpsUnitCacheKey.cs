using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Caching;
using CleanArchitecture.Blazor.Application.Features.SimCards.Caching;
using CleanArchitecture.Blazor.Application.Features.Subscriptions.Caching;
using CleanArchitecture.Blazor.Application.Features.TrackedAssets.Caching;
using CleanArchitecture.Blazor.Application.Features.WialonTasks.Caching;

namespace CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
/// <summary>
/// Static class for managing cache keys and expiration for TrackingUnit-related data.
/// </summary>
public static class TrackingUnitCacheKey
{
    public const string GetAllCacheKey = "all-TrackingUnits";

    public const string GetAvaliableCacheKey = "avaliable-TrackingUnits";

    public static string GetExportCacheKey(string parameters)
    {
        return $"TrackingUnitCacheKey:ExportCacheKey,{parameters}";
    }
    public static string GetPaginationCacheKey(string parameters) {
        return $"TrackingUnitCacheKey:TrackingUnitsWithPaginationQuery,{parameters}";
    }

    public static string GetByNameCacheKey(string parameters) {
        return $"TrackingUnitCacheKey:GetByNameCacheKey,{parameters}";
    }
    public static string GetByIdCacheKey(string parameters) {
        return $"TrackingUnitCacheKey:GetByIdCacheKey,{parameters}";
    }

    public static string GetAvaliableTrackingUnitsWithIdCacheKey(string parameters)
    {
        return $"TrackingUnitCacheKey:GetAvaliableTrackingUnitsWithIdCacheKey,{parameters}";
    }

    public static IEnumerable<string> Tags => new string[] { "gpsunit" };

    /// <summary>
    /// The lists a job on a unit can change: the unit itself, its SIM card and asset, and the service log,
    /// subscription periods and Wialon tasks the job writes.
    /// </summary>
    public static IEnumerable<string> DailyTaskTags =>
    [
        .. Tags, .. SimCardCacheKey.Tags, .. TrackedAssetCacheKey.Tags, .. ServiceLogCacheKey.Tags,
        .. SubscriptionCacheKey.Tags, .. WialonTaskCacheKey.Tags
    ];


    // public static void Refresh()
    // {
    //     FusionCacheFactory.RemoveByTags(Tags);
    // }
}

