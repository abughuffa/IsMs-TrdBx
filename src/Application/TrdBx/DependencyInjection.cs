
using Microsoft.Extensions.DependencyInjection;
using CleanArchitecture.Blazor.Application.TrdBx.Services;
using CleanArchitecture.Blazor.Application.Common.Services;
namespace CleanArchitecture.Blazor.Application;

/// <summary>
/// Dependency injection configuration for infrastructure services
/// </summary>
public static partial class DependencyInjection
{

    /// <summary>
    /// Adds TrdBx DropDown services to the DI container
    /// </summary>
    private static IServiceCollection AddDropDownServices(this IServiceCollection services)
    {
        services.AddScoped<IDropdownDataService, DropdownDataService>();
        return services;
    }

    private static IServiceCollection AddSubscriptionServices(this IServiceCollection services)
    {
        services.AddScoped<ISubscriptionServices, SubscriptionServices>();
        services.AddScoped<IWialonTaskExecutor, WialonTaskExecutor>();
        services.AddScoped<IWialonCustomerProvisioner, WialonCustomerProvisioner>();
        services.AddScoped<IWialonAccessRightsService, WialonAccessRightsService>();
        return services;
    }
}
 