#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Common.Models;
using CleanArchitecture.Blazor.Application.Features.LoginAudits.Queries.Pagination;
using CleanArchitecture.Blazor.Application.Features.LoginAudits.Specifications;
using CleanArchitecture.Blazor.Application.UnitTests.TrdBx;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Infrastructure.Services.Identity;
using Mapster;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.Features.LoginAudits;

[TestFixture]
public class LoginAuditTests
{
    private TrdBxTestDb _db = null!;

    [SetUp]
    public async Task SetUp() => _db = await TrdBxTestDb.CreateAsync();

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private async Task<string> ListAsync(Action<LoginAuditsWithPaginationQuery>? filter = null)
    {
        var query = new LoginAuditsWithPaginationQuery { LocalTimeOffset = TimeSpan.FromHours(2) };
        filter?.Invoke(query);
        var result = await new LoginAuditsWithPaginationQueryHandler(_db.Factory.Object, new TypeAdapterConfig())
            .Handle(query, CancellationToken.None);
        return string.Join(",", result.Items.Select(x => x.Id));
    }

    [Test]
    public async Task Lists_newest_first_and_filters()
    {
        var midnight = DateTime.UtcNow.AddHours(2).Date.AddHours(-2);
        await _db.SeedAsync(
            new LoginAudit { Id = 1, UserName = "Ali", IpAddress = "10.0.0.1", Success = true, LoginTimeUtc = midnight.AddDays(-40) },
            new LoginAudit { Id = 2, UserName = "Sara", IpAddress = "10.0.0.2", Success = false, LoginTimeUtc = midnight.AddSeconds(-1) },
            new LoginAudit { Id = 3, UserName = null, IpAddress = "10.0.0.3", Success = false, LoginTimeUtc = midnight });

        Assert.That(await ListAsync(), Is.EqualTo("3,2,1"));
        Assert.That(await ListAsync(q => q.Success = false), Is.EqualTo("3,2"));
        Assert.That(await ListAsync(q => q.Success = true), Is.EqualTo("1"));
        Assert.That(await ListAsync(q => q.ListView = LoginAuditListView.TODAY), Is.EqualTo("3"), "the user's day, not the UTC day");
        Assert.That(await ListAsync(q => q.ListView = LoginAuditListView.LAST_30_DAYS), Is.EqualTo("3,2"));
        Assert.That(await ListAsync(q => q.Keyword = " ALI "), Is.EqualTo("1"));
        Assert.That(await ListAsync(q => q.Keyword = "0.0.3"), Is.EqualTo("3"));
    }

    [Test]
    public async Task Recorder_saves_the_client_and_shortens_long_browser_texts()
    {
        var client = new ClientInfoAccessor();
        client.Set(new ClientInfo("10.0.0.9", new string('x', 1000)));
        await new LoginAuditRecorder(_db.Factory.Object, client, new HttpContextAccessor(), NullLogger<LoginAuditRecorder>.Instance)
            .RecordAsync(null, "Ali", true, "Google");

        await using var context = _db.CreateContext();
        var saved = await context.LoginAudits.SingleAsync();
        Assert.That((saved.UserName, saved.Success, saved.Provider, saved.IpAddress, saved.BrowserInfo!.Length),
            Is.EqualTo(("Ali", true, "Google", "10.0.0.9", 450)));
    }

    [Test]
    public void Recorder_does_not_stop_the_sign_in_when_saving_fails()
    {
        var factory = new Mock<IApplicationDbContextFactory>();
        factory.Setup(f => f.CreateAsync(It.IsAny<CancellationToken>())).Throws<InvalidOperationException>();
        var recorder = new LoginAuditRecorder(factory.Object, new ClientInfoAccessor(), new HttpContextAccessor(),
            NullLogger<LoginAuditRecorder>.Instance);

        Assert.DoesNotThrowAsync(() => recorder.RecordAsync("1", "Ali", false));
    }
}
