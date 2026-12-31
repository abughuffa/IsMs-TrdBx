using CleanArchitecture.Blazor.Application.Common.Constants;
using Hangfire.Dashboard;

namespace CleanArchitecture.Blazor.Server.UI.Middlewares;

/// <summary>Opens the background jobs dashboard (/jobs) to signed-in administrators only.</summary>
public class HangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var user = context.GetHttpContext().User;
        return user.Identity?.IsAuthenticated == true && user.IsInRole(Roles.Admin);
    }
}
