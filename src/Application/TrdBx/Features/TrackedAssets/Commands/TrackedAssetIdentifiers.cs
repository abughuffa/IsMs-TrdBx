namespace CleanArchitecture.Blazor.Application.Features.TrackedAssets.Commands;

/// <summary>
/// The code, plate and serial number of a tracked asset: each is optional, and unique when it has a value.
/// </summary>
/// <remarks>
/// The database has a unique index on each column. These checks come first so that the user is told
/// which asset already has the value.
/// </remarks>
public static class TrackedAssetIdentifiers
{
    /// <summary>Removes spaces around the values and stores blank ones as null, which the unique indexes ignore.</summary>
    public static void Normalize(TrackedAsset asset)
    {
        asset.TrackedAssetCode = Clean(asset.TrackedAssetCode);
        asset.PlateNo = Clean(asset.PlateNo);
        asset.VinSerNo = Clean(asset.VinSerNo);
    }

    /// <summary>
    /// One message for each value that another asset has, in the database or earlier in <paramref name="assets"/>.
    /// The assets must be normalized.
    /// </summary>
    public static async Task<IReadOnlyList<string>> FindTakenAsync(
        IApplicationDbContext context, IReadOnlyList<TrackedAsset> assets, CancellationToken cancellationToken)
    {
        var saved = context.TrackedAssets.AsNoTracking();
        var codes = ValuesOf(assets, a => a.TrackedAssetCode);
        var plates = ValuesOf(assets, a => a.PlateNo);
        var serials = ValuesOf(assets, a => a.VinSerNo);

        return
        [
            .. Taken(assets, a => a.TrackedAssetCode, "The code {0} is already used by asset {1}.",
                await saved.Where(a => codes.Contains(a.TrackedAssetCode)).Select(a => new Owner(a.Id, a.TrackedAssetNo, a.TrackedAssetCode!)).ToListAsync(cancellationToken)),
            .. Taken(assets, a => a.PlateNo, "The plate number {0} is already used by asset {1}.",
                await saved.Where(a => plates.Contains(a.PlateNo)).Select(a => new Owner(a.Id, a.TrackedAssetNo, a.PlateNo!)).ToListAsync(cancellationToken)),
            .. Taken(assets, a => a.VinSerNo, "The serial number {0} is already used by asset {1}.",
                await saved.Where(a => serials.Contains(a.VinSerNo)).Select(a => new Owner(a.Id, a.TrackedAssetNo, a.VinSerNo!)).ToListAsync(cancellationToken))
        ];
    }

    private sealed record Owner(int Id, string No, string Value);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string?> ValuesOf(IEnumerable<TrackedAsset> assets, Func<TrackedAsset, string?> value) =>
        assets.Select(value).Where(v => v is not null).Distinct().ToList();

    private static IEnumerable<string> Taken(
        IEnumerable<TrackedAsset> assets, Func<TrackedAsset, string?> value, string message, IEnumerable<Owner> saved)
    {
        var owners = new Dictionary<string, Owner>();
        foreach (var owner in saved) owners.TryAdd(owner.Value, owner);

        foreach (var asset in assets)
        {
            if (value(asset) is not { } text) continue;
            if (!owners.TryGetValue(text, out var owner))
                owners[text] = new Owner(asset.Id, asset.TrackedAssetNo, text);
            else if (asset.Id == 0 || owner.Id != asset.Id)
                yield return AppText.Get(message, text, owner.No);
        }
    }
}
