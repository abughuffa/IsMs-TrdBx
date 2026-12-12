using CleanArchitecture.Blazor.Application.Common.Interfaces.Identity;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;

namespace CleanArchitecture.Blazor.Server.UI.Hubs;

public partial interface ISignalRHub
{

    // ── NEW: SMS events ────────────────────────────────────────────────
    /// <summary>Fired when an inbound SMS is stored (webhook or poller path).</summary>
    Task SmsReceived(SmsReceivedPayload payload);

    /// <summary>Fired when an outbound SMS changes state (queued→sent→delivered/failed).</summary>
    Task SmsStatusChanged(SmsStatusChangedPayload payload);
}
