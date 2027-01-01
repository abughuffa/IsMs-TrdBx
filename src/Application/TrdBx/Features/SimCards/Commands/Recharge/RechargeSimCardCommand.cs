using CleanArchitecture.Blazor.Application.Features.SimCards.Caching;

namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.ImpulseCharts.Commands.Recharge;

/// <summary>Recharges SIM cards: the expiry date becomes today + 360 days. SIM cards not owned by the company are refused.</summary>
public class RechargeSimCardCommand : ICacheInvalidatorRequest<Result<RechargeSimCardResult>>, IRequirePermission
{
    public string RequiredPermission => Permissions.Reports.RechargeSimCards;

    public required IReadOnlyCollection<int> Ids { get; init; }

    public string CacheKey => SimCardCacheKey.GetAllCacheKey;
    public IEnumerable<string> Tags => SimCardCacheKey.Tags;
}

/// <param name="Recharged">SIM cards that got a new expiry date.</param>
/// <param name="Failures">SIM cards that were left as they were, with the reason.</param>
public sealed record RechargeSimCardResult(int Recharged, IReadOnlyList<string> Failures);

/// <summary>Fails only when no SIM card at all could be recharged.</summary>
public class RechargeSimCardCommandHandler : IRequestHandler<RechargeSimCardCommand, Result<RechargeSimCardResult>>
{
    private readonly IApplicationDbContextFactory _dbContextFactory;
    public RechargeSimCardCommandHandler(
        IApplicationDbContextFactory dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async ValueTask<Result<RechargeSimCardResult>> Handle(RechargeSimCardCommand request, CancellationToken cancellationToken)
    {
        await using var context = await _dbContextFactory.CreateAsync(cancellationToken);
        var ids = request.Ids.Distinct().ToList();
        var items = await context.SimCards.Where(s => ids.Contains(s.Id)).ToListAsync(cancellationToken);

        var recharged = 0;
        var failures = ids.Except(items.Select(s => s.Id)).Select(id => $"#{id}: {AppText.Get("SimCard not found")}").ToList();
        foreach (var item in items)
        {
            if (!item.IsOwned)
            {
                failures.Add($"{item.SimCardNo}: {AppText.Get("Could not recharge Sim card which not beleong to Eagele eye.")}");
                continue;
            }

            item.ExDate = (DateOnly.FromDateTime(DateTime.Now)).AddDays(360);
            // raise a update domain event
            item.AddDomainEvent(new SimCardUpdatedEvent(item));
            recharged++;
        }

        if (recharged == 0) return await Result<RechargeSimCardResult>.FailureAsync(failures);

        await context.SaveChangesAsync(cancellationToken);
        return await Result<RechargeSimCardResult>.SuccessAsync(new RechargeSimCardResult(recharged, failures));
    }
}
