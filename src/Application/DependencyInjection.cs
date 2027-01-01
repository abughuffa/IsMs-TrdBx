// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel.DataAnnotations;
using CleanArchitecture.Blazor.Application.Common.Mappings;
using CleanArchitecture.Blazor.Application.Common.PublishStrategies;
using CleanArchitecture.Blazor.Application.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using Mediator;

namespace CleanArchitecture.Blazor.Application;

public static partial class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton(_ => MapsterConfiguration.Create());
        services.AddScoped<IObjectMapper, MapsterObjectMapper>();
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());

        // FluentValidation translates its own messages; this translates the field name inside them.
        // Null keeps its default, the property name split into words.
        ValidatorOptions.Global.DisplayNameResolver = (_, member, _) =>
        {
            if (member is null) return null;
            var name = member.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? member.Name;
            var translated = AppText.Get(name);
            return translated == name ? null : translated;
        };
        services.AddMediator(options =>
        {
            options.Assemblies = [typeof(CleanArchitecture.Blazor.Application.DependencyInjection), typeof(CleanArchitecture.Blazor.Domain.Common.DomainEvent)];
            options.NotificationPublisherType = typeof(ChannelBasedNoWaitPublisher);
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.PipelineBehaviors = [
                 typeof(FallbackExceptionHandler<,>),
                typeof(ValidationExceptionHandler<,>),
                typeof(NotFoundExceptionHandler<,>),
                typeof(DbExceptionHandler<,>),
                typeof(AuthorizationBehaviour<,>),
                typeof(ValidationBehavior<,>),
                typeof(PerformanceBehaviour<,>),
                typeof(FusionCacheBehaviour<,>),
                typeof(CacheInvalidationBehaviour<,>)
                 ];

        });
       
    services.AddDropDownServices();
    services.AddSubscriptionServices();

        return services;
    }
}
