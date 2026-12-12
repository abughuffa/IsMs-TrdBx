using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using Microsoft.AspNetCore.SignalR.Client;

namespace CleanArchitecture.Blazor.Server.UI.Hubs;

/// <summary>
/// TrdBx-specific client-side hub events. Mirrors the server broadcasts declared in
/// TrdBx/Hubs/ISignalRHub.cs and sent by ServerHubWrapper.
/// </summary>
public sealed partial class HubClient
{
    /// <summary>Raised when an inbound SMS has been stored.</summary>
    public event EventHandler<SmsReceivedEventArgs>? SmsReceivedEvent;

    /// <summary>Raised when an outbound SMS changes state.</summary>
    public event EventHandler<SmsStatusChangedEventArgs>? SmsStatusChangedEvent;

    partial void RegisterTrdBxHandlers()
    {
        _hubConnection.On<SmsReceivedPayload>(nameof(ISignalRHub.SmsReceived), OnSmsReceivedAsync);
        _hubConnection.On<SmsStatusChangedPayload>(nameof(ISignalRHub.SmsStatusChanged), OnSmsStatusChangedAsync);
    }

    private Task OnSmsReceivedAsync(SmsReceivedPayload payload)
    {
        SmsReceivedEvent?.Invoke(this, new SmsReceivedEventArgs(payload));
        return Task.CompletedTask;
    }

    private Task OnSmsStatusChangedAsync(SmsStatusChangedPayload payload)
    {
        SmsStatusChangedEvent?.Invoke(this, new SmsStatusChangedEventArgs(payload));
        return Task.CompletedTask;
    }
}

public class SmsReceivedEventArgs : EventArgs
{
    public SmsReceivedEventArgs(SmsReceivedPayload payload)
    {
        Payload = payload;
    }

    public SmsReceivedPayload Payload { get; }
}

public class SmsStatusChangedEventArgs : EventArgs
{
    public SmsStatusChangedEventArgs(SmsStatusChangedPayload payload)
    {
        Payload = payload;
    }

    public SmsStatusChangedPayload Payload { get; }
}
