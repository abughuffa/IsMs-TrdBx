#nullable enable
using CleanArchitecture.Blazor.Application.Common.Services;

namespace CleanArchitecture.Blazor.Infrastructure.Persistence;

/// <summary>
/// Keeps TicketNo, ServiceNo, InvoiceNo and TrackedAssetNo unique when two users save at the same
/// moment: the unique index rejects the second save, which is then repeated with the next number.
/// </summary>
public partial class ApplicationDbContext
{
    private const int MaxSerialNumberRetries = 5;

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            }
            catch (DbUpdateException) when (attempt <= MaxSerialNumberRetries)
            {
                // Any other cause (or a number repeated inside this save) is not ours to fix.
                if (!await RenumberTakenSerialsAsync(cancellationToken))
                    throw;
            }
        }
    }

    private async Task<bool> RenumberTakenSerialsAsync(CancellationToken cancellationToken)
    {
        var renumbered = await RenumberTakenAsync<Ticket>(Tickets.Select(t => t.TicketNo), nameof(Ticket.TicketNo), cancellationToken);
        renumbered |= await RenumberTakenAsync<ServiceLog>(ServiceLogs.Select(l => l.ServiceNo), nameof(ServiceLog.ServiceNo), cancellationToken);
        renumbered |= await RenumberTakenAsync<Invoice>(Invoices.Select(i => i.InvoiceNo), nameof(Invoice.InvoiceNo), cancellationToken);
        renumbered |= await RenumberTakenAsync<TrackedAsset>(TrackedAssets.Select(a => a.TrackedAssetNo), nameof(TrackedAsset.TrackedAssetNo), cancellationToken);
        return renumbered;
    }

    /// <summary>Gives the new records whose number is already in the database the next free ones.</summary>
    private async Task<bool> RenumberTakenAsync<TEntity>(IQueryable<string> saved, string property, CancellationToken cancellationToken)
        where TEntity : class
    {
        var added = ChangeTracker.Entries<TEntity>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Property<string>(property))
            .ToList();
        if (added.Count == 0)
            return false;

        var numbers = added.Select(p => p.CurrentValue).ToList();
        var taken = await saved.Where(no => numbers.Contains(no)).ToListAsync(cancellationToken);

        var renumbered = false;
        foreach (var number in added.Where(p => taken.Contains(p.CurrentValue)).ToList())
        {
            if (!SerialNumbers.TryParse(number.CurrentValue, out var prefix, out _))
                continue;

            var next = await SerialNumbers.NextAsync(saved, prefix, cancellationToken);
            while (added.Any(p => p.CurrentValue == next))
                next = SerialNumbers.After(next);

            number.CurrentValue = next;
            renumbered = true;
        }

        return renumbered;
    }
}
