using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Caching;
using CleanArchitecture.Blazor.Domain;
using CleanArchitecture.Blazor.Domain.Enums;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.Reports.UnitsVsWialon.Commands;

/// <summary>
/// Updates local tracking units from their Wialon units: UnitName, WUnitId, IsOnWialon and WStatus. The opposite of
/// SyncTrackingUnitCommand (which writes the local record to Wialon): nothing is changed on Wialon and no service log is
/// created. A unit is found by its stored Wialon id, else by serial number (Wialon unique id).
/// </summary>
public sealed class UpdateUnitsFromWialonCommand : ICacheInvalidatorRequest<Result<UpdateUnitsFromWialonResult>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.SyncTrackingUnits;

    public required IReadOnlyCollection<int> TrackingUnitIds { get; init; }
    public IEnumerable<string> Tags => TrackingUnitCacheKey.Tags;
}

/// <param name="Updated">Units that were changed.</param>
/// <param name="Unchanged">Units already equal to Wialon.</param>
/// <param name="Failures">Units that could not be updated, with the reason.</param>
public sealed record UpdateUnitsFromWialonResult(int Updated, int Unchanged, IReadOnlyList<string> Failures);

public sealed class UpdateUnitsFromWialonCommandHandler
    : IRequestHandler<UpdateUnitsFromWialonCommand, Result<UpdateUnitsFromWialonResult>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    private readonly IWialonService _wialon;

    public UpdateUnitsFromWialonCommandHandler(IApplicationDbContextFactory dbContextFactory, IWialonService wialon)
    {
        _dbContextFactory = dbContextFactory;
        _wialon = wialon;
    }

    public async ValueTask<Result<UpdateUnitsFromWialonResult>> Handle(UpdateUnitsFromWialonCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var ids = request.TrackingUnitIds.Distinct().ToList();
        var units = await context.TrackingUnits.Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken);

        var updated = 0;
        var unchanged = 0;
        var failures = ids.Except(units.Select(u => u.Id)).Select(id => $"Tracking unit {id} not found.").ToList();

        foreach (var unit in units)
        {
            WialonUnitInfo? wunit;
            try
            {
                wunit = unit.WUnitId is int id && id > 0 ? await _wialon.GetUnitByIdAsync(id, cancellationToken) : null;
                wunit ??= await _wialon.FindUnitByUniqueIdAsync(unit.SNo, cancellationToken);
            }
            catch (WialonApiException ex)
            {
                failures.Add(AppText.Get("{0}: reading Wialon failed: {1}", unit.SNo, ex.Message));
                continue;
            }

            if (wunit is null)
            {
                failures.Add(AppText.Get("{0}: not found on Wialon.", unit.SNo));
                continue;
            }

            if (Apply(unit, wunit))
            {
                unit.AddDomainEvent(new TrackingUnitUpdatedEvent(unit));
                updated++;
            }
            else
            {
                unchanged++;
            }
        }

        if (updated > 0) await context.SaveChangesAsync(cancellationToken);
        return await Result<UpdateUnitsFromWialonResult>.SuccessAsync(new UpdateUnitsFromWialonResult(updated, unchanged, failures));
    }

    /// <summary>Copies the Wialon name, id and active state onto the unit; true when something changed.</summary>
    public static bool Apply(TrackingUnit unit, WialonUnitInfo wunit)
    {
        var name = string.IsNullOrWhiteSpace(wunit.Name) ? unit.UnitName : wunit.Name.Trim();
        var wialonId = checked((int)wunit.Id);
        var status = wunit.IsActive ? WStatus.Active : WStatus.Inactive;

        if (unit.UnitName == name && unit.WUnitId == wialonId && unit.IsOnWialon && unit.WStatus == status)
            return false;

        unit.UnitName = name;
        unit.WUnitId = wialonId;
        unit.IsOnWialon = true;
        unit.WStatus = status;
        return true;
    }
}
