using Microsoft.AspNetCore.SignalR;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;

namespace CleanArchitecture.Blazor.Server.UI.Hubs;

public partial class ServerHubWrapper 
{

    public async Task SmsReceived(SmsReceivedPayload payload)
        => await _hubContext.Clients.All.SmsReceived(payload).ConfigureAwait(false);

    public async Task SmsStatusChanged(SmsStatusChangedPayload payload)
        => await _hubContext.Clients.All.SmsStatusChanged(payload).ConfigureAwait(false);
}