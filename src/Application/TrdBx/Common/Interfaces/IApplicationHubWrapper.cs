using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;


namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

public partial interface IApplicationHubWrapper
{



    Task SmsReceived(SmsReceivedPayload payload);
    Task SmsStatusChanged(SmsStatusChangedPayload payload);
}