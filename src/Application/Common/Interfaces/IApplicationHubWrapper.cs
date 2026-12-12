namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

public partial interface IApplicationHubWrapper
{
    Task JobStarted(int id,string message);
    Task JobCompleted(int id,string message);
}
