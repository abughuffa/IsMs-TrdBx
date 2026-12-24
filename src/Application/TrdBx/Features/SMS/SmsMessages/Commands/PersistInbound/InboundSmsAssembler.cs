using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using EntityFramework.Exceptions.Common;
using Microsoft.EntityFrameworkCore;

namespace CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;

/// <summary>
/// Rules for storing inbound SMS, shared by the webhook, the poller and the sweeper.
///
/// Duplicates are recognised by the gateway's message id together with the phone's timestamp,
/// never by the sender's concatenation reference: phones reuse those references (they are
/// only 8 or 16 bits), and the gateway restarts its ids from 1 after a reinstall.
/// </summary>
public static class InboundSmsAssembler
{
    /// <summary>A longer message is rejected: the assembled body must fit the Body column.</summary>
    public const int MaxParts = 25;

    /// <summary>Length of SmsMessages.Body. 25 parts of at most 160 characters fit.</summary>
    public const int MaxBodyLength = 4000;

    private static readonly TimeSpan RaceGrace = TimeSpan.FromMilliseconds(150);

    public static DateTime ToUtc(long unixMs) => DateTimeOffset.FromUnixTimeMilliseconds(unixMs).UtcDateTime;

    /// <summary>
    /// The SIM slot an SMS arrived on (0 or 1). Older gateway versions sent -1 (unknown) or a
    /// subscription id here; anything but 0 or 1 is stored as 0.
    /// </summary>
    public static int SimSlotOrZero(int? simSlot) => simSlot is 0 or 1 ? simSlot.Value : 0;

    public static bool IsMultipart(InboundSmsDto s) =>
        s.TotalParts is > 1 &&
        s.ConcatRef is not null &&
        s.PartNumber is int part && part >= 1 && part <= s.TotalParts;

    /// <summary>
    /// Looks for every part of the message that <paramref name="anchorTs"/> belongs to, and when all
    /// of them are stored, saves the assembled SmsMessage and links the parts to it.
    /// Returns the new message, or null while parts are missing or when another caller assembled it first.
    /// </summary>
    public static async Task<SmsMessage?> TryAssembleAsync(
        IApplicationDbContext db, string from, int concatRef, int totalParts, long anchorTs,
        TimeSpan window, ILogger log, CancellationToken ct)
    {
        var parts = await LoadGroupAsync(db, from, concatRef, totalParts, anchorTs, window, ct);
        if (parts.Count < totalParts)
        {
            // A sibling part may be committing in parallel; give it a moment.
            await Task.Delay(RaceGrace, ct);
            parts = await LoadGroupAsync(db, from, concatRef, totalParts, anchorTs, window, ct);
        }

        if (parts.Count < totalParts)
        {
            log.LogDebug("SMS ref={Ref} from={From}: {Have}/{Total} parts stored; waiting.",
                concatRef, from, parts.Count, totalParts);
            return null;
        }

        var first = parts[0];
        var body = string.Concat(parts.Select(p => p.Body));
        if (body.Length > MaxBodyLength)
            body = body[..MaxBodyLength];

        var entity = new SmsMessage
        {
            Direction = SmsDirection.Inbound,
            From = from,
            To = "self",
            Body = body,
            GatewayId = first.GatewayId.ToString(),
            PartsGatewayIds = "|" + string.Join("|", parts.Select(p => p.GatewayId)) + "|",
            // Names this exact set of parts, so a later message that reuses the reference gets its own key.
            AssemblyKey = $"{from}|{concatRef}|{totalParts}|{first.GatewayId}|{first.Ts}",
            IsMultipart = true,
            ConcatRef = concatRef,
            TotalParts = totalParts,
            SimSlot = first.SimSlot,
            ReceivedAt = ToUtc(first.Ts),
            Status = SmsStatus.Received,
        };

        try
        {
            entity.AddDomainEvent(new SmsMessageCreatedEvent(entity));
            db.SmsMessages.Add(entity);
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            db.SmsMessages.Entry(entity).State = EntityState.Detached;
            log.LogDebug("SMS ref={Ref} from={From} was assembled by another caller.", concatRef, from);
            return null;
        }

        foreach (var p in parts) p.AssembledSmsMessageId = entity.Id;
        await db.SaveChangesAsync(ct);

        log.LogInformation("Multipart SMS assembled: id={Id} ref={Ref} from={From} parts={N}",
            entity.Id, concatRef, from, parts.Count);
        return entity;
    }

    /// <summary>
    /// The unassembled parts near <paramref name="anchorTs"/>, one per position. When a position has
    /// more than one candidate (a reused reference whose old message never completed), the part
    /// received closest in time to the anchor wins.
    /// </summary>
    private static async Task<List<SmsInboundPart>> LoadGroupAsync(
        IApplicationDbContext db, string from, int concatRef, int totalParts, long anchorTs,
        TimeSpan window, CancellationToken ct)
    {
        var windowMs = (long)window.TotalMilliseconds;
        var candidates = await db.SmsInboundParts
            .Where(p => p.From == from &&
                        p.ConcatRef == concatRef &&
                        p.TotalParts == totalParts &&
                        p.AssembledSmsMessageId == null &&
                        p.Ts >= anchorTs - windowMs &&
                        p.Ts <= anchorTs + windowMs)
            .ToListAsync(ct);

        return candidates
            .Where(p => p.PartNumber >= 1 && p.PartNumber <= totalParts)
            .GroupBy(p => p.PartNumber)
            .Select(g => g.OrderBy(p => Math.Abs(p.Ts - anchorTs)).First())
            .OrderBy(p => p.PartNumber)
            .ToList();
    }
}
