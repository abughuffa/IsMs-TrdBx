
namespace CleanArchitecture.Blazor.Application.Common.Services;

/// <summary>
/// One generator for every "yyyyMM-NNN" number in the system. Callers hand it the column
/// they want numbered; the shape of the number lives here only, instead of four copies of
/// the same query.
/// </summary>
public  partial class SubscriptionServices
{
    public Task<string> GetSerialNumberAsync( IApplicationDbContext _cnx, SerialFor kind, DateOnly? date = null, CancellationToken cancellationToken = default) =>
        kind switch
        {
            SerialFor.TrackedAsset => NextAsync(_cnx.TrackedAssets.Select(a => a.TrackedAssetNo), date, cancellationToken),
            SerialFor.ServiceLog => NextAsync(_cnx.ServiceLogs.Select(l => l.ServiceNo), date, cancellationToken),
            SerialFor.Invoice => NextAsync(_cnx.Invoices.Select(i => i.InvoiceNo), date, cancellationToken),
            SerialFor.Ticket => NextAsync(_cnx.Tickets.Select(t => t.TicketNo), date, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No serial shape is defined for this kind.")
        };

    private static Task<string> NextAsync(IQueryable<string> existing, DateOnly? date, CancellationToken cancellationToken) =>
        SerialNumbers.NextAsync(existing, SerialNumbers.PrefixOf(date ?? DateOnly.FromDateTime(DateTime.Now)), cancellationToken);
}

public enum SerialFor
{
    TrackedAsset,
    ServiceLog,
    Invoice,
    Ticket
}