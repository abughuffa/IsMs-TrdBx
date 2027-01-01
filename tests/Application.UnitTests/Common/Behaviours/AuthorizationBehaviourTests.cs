#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Interfaces.Caching;
using CleanArchitecture.Blazor.Application.Common.Interfaces.Identity;
using CleanArchitecture.Blazor.Application.Common.Security;
using CleanArchitecture.Blazor.Application.Features.Customers.Queries.Export;
using CleanArchitecture.Blazor.Application.Features.Customers.Queries.Pagination;
using CleanArchitecture.Blazor.Application.Features.SPackages.Commands.AddEdit;
using CleanArchitecture.Blazor.Application.Features.SProviders.Commands.AddEdit;
using CleanArchitecture.Blazor.Application.Features.Tenants.Commands.AddEdit;
using CleanArchitecture.Blazor.Application.Features.Tickets.Commands.Execute;
using CleanArchitecture.Blazor.Application.Features.TrackingUnitModels.Commands.AddEdit;
using FluentAssertions;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.Common.Behaviours;

/// <summary>Requests marked with IRequirePermission, sent through the real Mediator pipeline.</summary>
public class AuthorizationBehaviourTests
{
    private readonly Mock<IPermissionService> _permissions = new();
    private readonly Mock<IApplicationDbContextFactory> _dbFactory = new();

    private readonly Mock<IAppCache> _cache = new();

    private Task<Application.Common.Models.Result> SendAsync() => SendAsync(new MarkAsExecutedTicketCommand { Id = 1 });

    private async Task<TResponse> SendAsync<TResponse>(IRequest<TResponse> request)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton(Mock.Of<IExcelService>());
        services.AddApplication();
        services.AddSingleton(_permissions.Object);
        services.AddSingleton(_dbFactory.Object);
        services.AddSingleton(_cache.Object);
        services.AddSingleton(Mock.Of<IUserContextAccessor>());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>()
            .Send(request);
    }

    private void VerifyHandlerRan(Times times) =>
        _dbFactory.Verify(f => f.CreateAsync(It.IsAny<CancellationToken>()), times);

    [Test]
    public async Task Refuses_a_user_without_the_permission_before_the_handler_runs()
    {
        _permissions.Setup(p => p.HasPermissionAsync(Permissions.Tickets.Execute)).ReturnsAsync(false);

        var result = await SendAsync();

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("You do not have permission to perform this action.");
        VerifyHandlerRan(Times.Never());
    }

    [Test]
    public async Task Refuses_when_there_is_no_signed_in_session()
    {
        _permissions.Setup(p => p.HasPermissionAsync(It.IsAny<string>())).ThrowsAsync(new InvalidOperationException("no state"));

        (await SendAsync()).Succeeded.Should().BeFalse();
        VerifyHandlerRan(Times.Never());
    }

    [Test]
    public async Task Runs_the_handler_for_a_user_with_the_permission()
    {
        _permissions.Setup(p => p.HasPermissionAsync(Permissions.Tickets.Execute)).ReturnsAsync(true);

        await SendAsync(); // the mocked database makes the handler itself fail; reaching it is the point

        VerifyHandlerRan(Times.Once());
    }

    [Test]
    public async Task Refuses_a_query_that_returns_plain_data_without_reading_the_cache()
    {
        _permissions.Setup(p => p.HasPermissionAsync(Permissions.Customers.View)).ReturnsAsync(false);

        var send = () => SendAsync(new CustomersWithPaginationQuery());

        await send.Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage("You do not have permission to perform this action.");
        _cache.Invocations.Should().BeEmpty();
    }

    [Test]
    public async Task Refuses_an_export_without_reading_the_cache()
    {
        _permissions.Setup(p => p.HasPermissionAsync(Permissions.Customers.Export)).ReturnsAsync(false);

        (await SendAsync(new ExportCustomersQuery())).Succeeded.Should().BeFalse();
        _cache.Invocations.Should().BeEmpty();
    }

    private static IEnumerable<Type> GuardedRequests() => typeof(IRequirePermission).Assembly.GetTypes()
        .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IRequirePermission).IsAssignableFrom(t));

    /// <summary>Policies are registered from the classes nested in Permissions; any other name throws when checked.</summary>
    [TestCaseSource(nameof(GuardedRequests))]
    public void Required_permission_is_a_registered_one(Type request)
    {
        var registered = typeof(Permissions).GetNestedTypes()
            .SelectMany(t => t.GetFields()).Select(f => (string)f.GetValue(null)!);

        var instance = (IRequirePermission)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(request);

        registered.Should().Contain(instance.RequiredPermission);
    }

    /// <summary>Requests that deliberately have no IRequirePermission.</summary>
    private static readonly string[] Unmarked =
    [
        // Sent by the SMS webhook and its background service, where no user is signed in.
        "PersistInboundSmsCommand", "AssembleStrandedSmsCommand", "ApplySmsSendEventCommand",
        // Their handlers check the permission themselves, with a message of their own.
        "SendAndPersistSmsCommand", "ResendSmsCommand", "UpdateSmsGatewaySettingsCommand",
        "CreateBackupCommand", "RestoreBackupCommand", "DeleteBackupCommand",
        "GetBackupsQuery", "TestSmsGatewayQuery",
        // Fill the pickers of screens that each have a permission of their own.
        "GetAvaliableChildsByParentIdQuery", "GetAvaliableChildsQuery", "GetAvaliableCustomersQuery", "GetAvaliableParentsQuery",
        "GetAvaliableSimCardsQuery", "GetAvaliableTrackedAssetsQuery", "GetAvaliableTrackingUnitsQuery",
        "GetAllSPackagesQuery", "GetAllSProvidersQuery", "GetAllTrackingUnitModelsQuery", "GetSmsConfigTemplatesByModelIdQuery",
        // Read by the unit page, the ticket page and the daily task pages, each with a different permission.
        "GetTrackingUnitByIdQuery",
        // The home page, open to every signed-in user.
        "GetDashboardSummaryQuery"
    ];

    [Test]
    public void Every_request_requires_a_permission_or_is_a_known_exception()
    {
        var unmarked = typeof(IRequirePermission).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .Where(t => ResponseType(t) is not null && !typeof(IRequirePermission).IsAssignableFrom(t))
            // Create...TemplateCommand only builds an empty Excel sheet with the column headings.
            .Where(t => !(t.Name.StartsWith("Create", StringComparison.Ordinal) && t.Name.EndsWith("TemplateCommand", StringComparison.Ordinal)))
            .Select(t => t.Name);

        unmarked.Should().BeEquivalentTo(Unmarked);
    }

    private static Type? ResponseType(Type request) => request.GetInterfaces()
        .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>))?.GetGenericArguments()[0];

    [Test]
    public void Add_or_edit_commands_ask_for_the_matching_permission()
    {
        new AddEditSPackageCommand().RequiredPermission.Should().Be(Permissions.SPackages.Create);
        new AddEditSPackageCommand { Id = 1 }.RequiredPermission.Should().Be(Permissions.SPackages.Edit);
        new AddEditSProviderCommand().RequiredPermission.Should().Be(Permissions.SProviders.Create);
        new AddEditSProviderCommand { Id = 1 }.RequiredPermission.Should().Be(Permissions.SProviders.Edit);
        new AddEditTrackingUnitModelCommand().RequiredPermission.Should().Be(Permissions.TrackingUnitModels.Create);
        new AddEditTrackingUnitModelCommand { Id = 1 }.RequiredPermission.Should().Be(Permissions.TrackingUnitModels.Edit);
        new AddEditTenantCommand { IsNew = true }.RequiredPermission.Should().Be(Permissions.Tenants.Create);
        new AddEditTenantCommand().RequiredPermission.Should().Be(Permissions.Tenants.Edit);
    }
}
