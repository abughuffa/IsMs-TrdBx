
namespace CleanArchitecture.Blazor.Application.Common.Services;

/// <summary>
/// One generator for every "yyyy-MM-NNN" number in the system. Callers hand it the column
/// they want numbered; the shape of the number lives here only, instead of four copies of
/// the same query.
/// </summary>
/// <remarks>
/// Reading the last number and inserting the next one is not atomic. Pair this with a unique
/// index on the serial column and retry on a duplicate key, or the first concurrent request
/// of a month wins and the second writes the same number.
/// </remarks>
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

    private static async Task<string> NextAsync(
        IQueryable<string> existing, DateOnly? date = null, CancellationToken cancellationToken = default)
    {
        var day = date ?? DateOnly.FromDateTime(DateTime.Now);
        var prefix = $"{day:yyyy-MM}-";

        // Ordering by length first keeps 1000 above 999. Ordering by the string alone
        // puts "…-999" last once the sequence overflows three digits, and the next number
        // repeats 1000 for the rest of the month.
        var last = await existing
            .Where(no => no.StartsWith(prefix))
            .OrderByDescending(no => no.Length)
            .ThenByDescending(no => no)
            .FirstOrDefaultAsync(cancellationToken);

        var next = last is null ? 1 : SequenceOf(last, prefix) + 1;
        return $"{prefix}{next:D3}";
    }

    private static int SequenceOf(string serial, string prefix)
    {
        if (serial.Length <= prefix.Length)
            return 0;

        return int.TryParse(serial.AsSpan(prefix.Length), out var sequence) ? sequence : 0;
    }
}

public enum SerialFor
{
    TrackedAsset,
    ServiceLog,
    Invoice,
    Ticket
}