#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Interfaces.Identity;

using CleanArchitecture.Blazor.Domain.Common;
using CleanArchitecture.Blazor.Domain.Common.Entities;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Events;
using CleanArchitecture.Blazor.Domain.Identity;
using CleanArchitecture.Blazor.Infrastructure.Persistence;
using CleanArchitecture.Blazor.Infrastructure.Persistence.Interceptors;
using Mediator;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.Common.Interceptors;

[TestFixture]
public class SaveChangesInterceptorRegressionTests
{
    [Test]
    public async Task DispatchDomainEventsInterceptor_ShouldPublishAndClearDomainEvents()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(x => x.Publish(It.IsAny<DomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        await using var context = await CreateContextAsync(new DispatchDomainEventsInterceptor(mediator.Object));

        var asset = new TrackedAsset { TrackedAssetNo = "Regression Test TrackedAsset" };
        asset.AddDomainEvent(new TrackedAssetCreatedEvent(asset));

        context.TrackedAssets.Add(asset);
        await context.SaveChangesAsync();

        mediator.Verify(x => x.Publish(
                It.Is<DomainEvent>(evt => evt.GetType() == typeof(TrackedAssetCreatedEvent) &&
                                          ((TrackedAssetCreatedEvent)evt).Item == asset),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.That(asset.DomainEvents, Is.Empty);
    }

    [Test]
    public async Task DispatchDomainEventsInterceptor_ShouldPublishUpdatedTrackedAssetDomainEvents()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(x => x.Publish(It.IsAny<DomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        await using var context = await CreateContextAsync(new DispatchDomainEventsInterceptor(mediator.Object));

        var asset = new TrackedAsset { TrackedAssetNo = "Updated TrackedAsset" };
        context.TrackedAssets.Add(asset);
        await context.SaveChangesAsync();

        mediator.Reset();
        mediator.Setup(x => x.Publish(It.IsAny<DomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        asset.TrackedAssetDesc = "Updated description";
        asset.AddDomainEvent(new TrackedAssetUpdatedEvent(asset));

        await context.SaveChangesAsync();

        mediator.Verify(x => x.Publish(
                It.Is<DomainEvent>(evt => evt.GetType() == typeof(TrackedAssetUpdatedEvent) &&
                                          ((TrackedAssetUpdatedEvent)evt).Item == asset),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.That(asset.DomainEvents, Is.Empty);
    }

    [Test]
    public async Task DispatchDomainEventsInterceptor_ShouldPublishDeletedTrackedAssetDomainEvents()
    {
        var mediator = new Mock<IMediator>();
        mediator.Setup(x => x.Publish(It.IsAny<DomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        await using var context = await CreateContextAsync(new DispatchDomainEventsInterceptor(mediator.Object));

        var asset = new TrackedAsset { TrackedAssetNo = "Deleted TrackedAsset" };
        context.TrackedAssets.Add(asset);
        await context.SaveChangesAsync();

        mediator.Reset();
        mediator.Setup(x => x.Publish(It.IsAny<DomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        asset.AddDomainEvent(new TrackedAssetDeletedEvent(asset));
        context.TrackedAssets.Remove(asset);

        await context.SaveChangesAsync();

        mediator.Verify(x => x.Publish(
                It.Is<DomainEvent>(evt => evt.GetType() == typeof(TrackedAssetDeletedEvent) &&
                                          ((TrackedAssetDeletedEvent)evt).Item == asset),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.That(asset.DomainEvents, Is.Empty);
    }

    [Test]
    public async Task AuditableEntityInterceptor_ShouldPublishAuditTrailsReadyEventForAuditedEntities()
    {
        var mediator = new Mock<IMediator>();
        AuditTrailsReadyEvent? publishedEvent = null;
        mediator.Setup(x => x.Publish(It.IsAny<AuditTrailsReadyEvent>(), It.IsAny<CancellationToken>()))
            .Callback<AuditTrailsReadyEvent, CancellationToken>((notification, _) => publishedEvent = notification)
            .Returns(ValueTask.CompletedTask);

        var userContextAccessor = new Mock<IUserContextAccessor>();
        userContextAccessor.SetupGet(x => x.Current)
            .Returns(new UserContext("user-123", "regression-user"));

        var dateTime = new Mock<IDateTime>();
        dateTime.SetupGet(x => x.Now).Returns(new DateTime(2026, 3, 29, 9, 0, 0, DateTimeKind.Utc));

        await using var context = await CreateContextAsync(
            new AuditableEntityInterceptor(userContextAccessor.Object, dateTime.Object, mediator.Object));

        // Document.CreatedById is a foreign key to the current user
        context.Users.Add(new ApplicationUser { Id = "user-123", UserName = "regression-user" });
        await context.SaveChangesAsync();

        context.Documents.Add(new Document
        {
            Title = "Regression document",
            Description = "audit regression"
        });

        await context.SaveChangesAsync();

        mediator.Verify(x => x.Publish(It.IsAny<AuditTrailsReadyEvent>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.That(publishedEvent, Is.Not.Null);
        Assert.That(publishedEvent!.AuditTrails, Has.Count.EqualTo(1));
        var auditTrail = publishedEvent.AuditTrails.First();
        Assert.That(auditTrail.TableName, Is.EqualTo(nameof(Document)));
        Assert.That(auditTrail.UserId, Is.EqualTo("user-123"));
    }

    private static async Task<ApplicationDbContext> CreateContextAsync(params Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor[] interceptors)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptors)
            .Options;

        var context = new ApplicationDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }
}
