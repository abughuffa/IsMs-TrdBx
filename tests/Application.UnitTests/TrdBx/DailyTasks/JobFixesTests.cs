#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Constants;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Results;
using CleanArchitecture.Blazor.Application.Common.Services;
using CleanArchitecture.Blazor.Application.Common.Shared;
using CleanArchitecture.Blazor.Application.Features.Invoices.Commands.Create;
using CleanArchitecture.Blazor.Application.Features.ServiceLogs.Caching;
using CleanArchitecture.Blazor.Application.Features.SimCards.Queries.GetAvaliableSimCards;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.InstallOrReplaceSim;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.DailyTasks.Transfer;
using CleanArchitecture.Blazor.Application.Features.WialonTasks.Caching;
using CleanArchitecture.Blazor.Domain.Common.Entities;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Domain.Events;
using CleanArchitecture.Blazor.Domain.Identity;
using CleanArchitecture.Blazor.Infrastructure.Extensions;
using CleanArchitecture.Blazor.Server.UI.Middlewares;
using FluentAssertions;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.InMemory;
using Microsoft.AspNetCore.Http;
using Moq;
using NUnit.Framework;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.DailyTasks;

public class JobsDashboardAccessTests
{
    [TestCase(null, false)]
    [TestCase(Roles.Basic, false)]
    [TestCase(Roles.Admin, true)]
    public void OnlyASignedInAdminOpensTheDashboard(string? role, bool allowed)
    {
        var identity = role is null ? new ClaimsIdentity() : new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test");
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(identity), RequestServices = Mock.Of<IServiceProvider>() };
        var context = new AspNetCoreDashboardContext(new InMemoryStorage(), new DashboardOptions(), http);

        new HangfireDashboardAuthorizationFilter().Authorize(context).Should().Be(allowed);
    }
}

public class LoggedUserTests
{
    private sealed class ListSink : ILogEventSink
    {
        public readonly List<string> Lines = [];
        public void Emit(LogEvent logEvent) => Lines.Add(logEvent.RenderMessage());
    }

    [Test]
    public void ATicketEvent_DoesNotLogTheUsersSecrets()
    {
        var sink = new ListSink();
        using var logger = new LoggerConfiguration().WithoutUserSecrets().WriteTo.Sink(sink).CreateLogger();
        var user = new ApplicationUser { Id = "u1", UserName = "office", PasswordHash = "HASH", SecurityStamp = "STAMP", RefreshToken = "TOKEN" };

        logger.Information("{@Notification}", new TicketUpdatedEvent(new Ticket { TicketNo = "T-1", CreatedByUser = user, LastModifiedByUser = user }));

        sink.Lines.Should().ContainSingle().Which.Should().Contain("T-1").And.Contain("office")
            .And.NotContain("HASH").And.NotContain("STAMP").And.NotContain("TOKEN");
    }
}

public class TransferPriceTests : DailyTaskCommandTestBase
{
    [Test]
    public async Task ATransfer_IsChargedAtTheTransferPrice()
    {
        Services.Setup(s => s.ServicPriceeResolverAsync(It.IsAny<IApplicationDbContext>(), ServiceTask.Transfer)).ReturnsAsync(125m);
        Services.Setup(s => s.ServicPriceeResolverAsync(It.IsAny<IApplicationDbContext>(), ServiceTask.Check)).ReturnsAsync(10m);
        ServiceLog? log = null;
        Services.Setup(s => s.ApplyAsync(It.IsAny<IApplicationDbContext>(), It.IsAny<TrackingUnit>(), It.IsAny<ServiceLog>(), It.IsAny<SubscriptionResult>(), It.IsAny<CancellationToken>()))
            .Callback((IApplicationDbContext _, TrackingUnit _, ServiceLog saved, SubscriptionResult _, CancellationToken _) => log = saved)
            .ReturnsAsync(new ApplyOutcome(ApplyStatus.Applied, null));
        await Db.SeedAsync(
            new SProvider { Id = 1, Name = "P" }, new SPackage { Id = 1, SProviderId = 1, Name = "K" },
            new SimCard { Id = 1, SimCardNo = "910000001", SPackageId = 1, SStatus = SStatus.Installed },
            new TrackedAsset { Id = 1, TrackedAssetNo = "A-1", TrackedAssetDesc = "Van", IsAvailable = false },
            new TrackedAsset { Id = 2, TrackedAssetNo = "A-2", TrackedAssetDesc = "Truck" },
            new TrackingUnit { Id = 1, SNo = "SN-1", TrackingUnitModelId = 1, CustomerId = 2, SimCardId = 1, TrackedAssetId = 1, UStatus = UStatus.InstalledActive });

        await new TransferTrackingUnitCommandHandler(Db.Factory.Object, Executor.Object, Services.Object).Handle(
            new TransferTrackingUnitCommand { Id = 1, SimCardId = 1, TrackedAssetId = 2, CustomerId = 2, SubPackage = SubPackage.Active, ApplyChangesOnWialon = false },
            CancellationToken.None);

        log!.Amount.Should().Be(125m);
    }
}

public class JobCacheAndInputTests
{
    [Test]
    public void AJobOnAUnit_RefreshesTheServiceLogAndWialonTaskLists() =>
        new TransferTrackingUnitCommand().Tags.Should().Contain(ServiceLogCacheKey.Tags).And.Contain(WialonTaskCacheKey.Tags);

    [Test]
    public void EveryDailyTaskCommand_RefreshesTheServiceLogList()
    {
        var commands = typeof(TransferTrackingUnitCommand).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Namespace?.Contains(".Commands.DailyTasks.") == true && t.Name.EndsWith("Command"))
            .Where(t => t.GetProperty("Tags") is not null).ToList();

        commands.Should().HaveCountGreaterThan(15);
        foreach (var type in commands)
            ((IEnumerable<string>)type.GetProperty("Tags")!.GetValue(Activator.CreateInstance(type))!)
                .Should().Contain(ServiceLogCacheKey.Tags, type.Name);
    }

    [Test]
    public void CreatingAnInvoice_RefreshesTheServiceLogList() =>
        new CreateInvoiceCommand().Tags.Should().Contain(ServiceLogCacheKey.Tags);

    [Test]
    public void AvailableSimCards_AreCachedPerCurrentSimCard() =>
        new GetAvaliableSimCardsQuery { Ids = [15] }.CacheKey.Should().NotBe(new GetAvaliableSimCardsQuery { Ids = [22] }.CacheKey);

    [TestCase(0, false)]
    [TestCase(5, true)]
    public void InstallSim_NeedsASimCard(int simCardId, bool valid) =>
        new InstallOrReplaceSimCommandValidator().Validate(new InstallOrReplaceSimCommand { Id = 1, SimCardId = simCardId }).IsValid.Should().Be(valid);

    [TestCase("4", UStatus.InstalledActive)]
    [TestCase("InstalledActive", UStatus.InstalledActive)]
    [TestCase(" recovered ", UStatus.Recovered)]
    public void AStatusCell_IsReadByNumberOrName(string cell, UStatus expected) => ImportKeys.ParseEnum<UStatus>(cell).Should().Be(expected);

    [TestCase(null)]
    [TestCase("")]
    [TestCase("99")]
    [TestCase("Broken")]
    public void AnUnknownStatusCell_IsRefused(string? cell) =>
        FluentActions.Invoking(() => ImportKeys.ParseEnum<UStatus>(cell)).Should().Throw<FormatException>();

    [TestCase(typeof(TrackingUnit)), TestCase(typeof(Customer)), TestCase(typeof(CusPrice)), TestCase(typeof(SimCard)), TestCase(typeof(TrackedAsset))]
    [TestCase(typeof(ServiceLog)), TestCase(typeof(ServicePrice)), TestCase(typeof(Invoice)), TestCase(typeof(Ticket))]
    public void BusinessRecords_AreAudited(Type entity) => entity.Should().Implement<IAuditTrial>();
}
