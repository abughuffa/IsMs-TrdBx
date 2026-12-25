#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.ExceptionHandlers;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.DTOs;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.ApplySendEvent;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.Resend;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.SendAndPersist;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Application.Features.TrackingUnits.Commands.SendConfig;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Infrastructure.Persistence;
using CleanArchitecture.Blazor.Infrastructure.TrdBx.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Sms;

/// <summary>An in-memory SQLite database that maps unique-index violations like the app does.</summary>
internal sealed class SmsTestDb : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    public Mock<IApplicationDbContextFactory> Factory { get; } = new();

    private SmsTestDb(SqliteConnection connection)
    {
        _connection = connection;
        Factory.Setup(f => f.CreateAsync(It.IsAny<CancellationToken>()))
            .Returns(() => new ValueTask<IApplicationDbContext>(CreateContext()));
    }

    public static async Task<SmsTestDb> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var db = new SmsTestDb(connection);
        await using var context = db.CreateContext();
        await context.Database.EnsureCreatedAsync();
        return db;
    }

    public ApplicationDbContext CreateContext()
    {
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection);
        EntityFramework.Exceptions.Sqlite.ExceptionProcessorExtensions.UseExceptionProcessor(builder);
        return new ApplicationDbContext(builder.Options);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}

[TestFixture]
public class SmsInboundTests
{
    private const long T0 = 1_766_000_000_000; // a phone timestamp, in Unix milliseconds
    private SmsTestDb _db = null!;
    private Mock<IApplicationHubWrapper> _hub = null!;

    [SetUp]
    public async Task SetUp()
    {
        _db = await SmsTestDb.CreateAsync();
        _hub = new Mock<IApplicationHubWrapper>();
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private static Mock<ISmsGatewaySettingsProvider> Settings(int assemblyWindowMinutes = 10)
    {
        var settings = new Mock<ISmsGatewaySettingsProvider>();
        settings.Setup(s => s.GetAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SmsGatewaySettingsDto { AssemblyWindowMinutes = assemblyWindowMinutes });
        return settings;
    }

    private async Task<bool> Persist(InboundSmsDto sms)
    {
        var handler = new PersistInboundSmsCommandHandler(_db.Factory.Object, Settings().Object, _hub.Object,
            NullLogger<PersistInboundSmsCommandHandler>.Instance);
        var result = await handler.Handle(new PersistInboundSmsCommand(sms), CancellationToken.None);
        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        return result.Data;
    }

    private static InboundSmsDto Part(long id, int part, int total, string body, int concatRef = 7, long ts = T0, string from = "+218910000001") =>
        new(id, from, body, ts, SimSlot: 0, ConcatRef: concatRef, PartNumber: part, TotalParts: total);

    private async Task<SmsMessage[]> Messages()
    {
        await using var context = _db.CreateContext();
        return await context.SmsMessages.OrderBy(m => m.Id).ToArrayAsync();
    }

    [Test]
    public async Task Single_sms_from_webhook_and_poller_is_stored_once()
    {
        var sms = new InboundSmsDto(42, "+218910000001", "hello", T0);

        (await Persist(sms)).Should().BeTrue();
        (await Persist(sms)).Should().BeFalse();

        var stored = await Messages();
        stored.Should().ContainSingle();
        stored[0].Status.Should().Be(SmsStatus.Received);
        stored[0].Direction.Should().Be(SmsDirection.Inbound);
    }

    [Test]
    public async Task Reused_gateway_id_after_a_reinstall_is_a_new_message()
    {
        (await Persist(new InboundSmsDto(1, "+218910000001", "before reinstall", T0))).Should().BeTrue();
        (await Persist(new InboundSmsDto(1, "+218910000002", "after reinstall", T0 + 86_400_000))).Should().BeTrue();

        (await Messages()).Select(m => m.Body).Should().Equal("before reinstall", "after reinstall");
    }

    [Test]
    public async Task Parts_arriving_out_of_order_are_joined_in_order()
    {
        (await Persist(Part(12, 3, 3, "C", ts: T0 + 2))).Should().BeTrue();
        (await Persist(Part(10, 1, 3, "A", ts: T0))).Should().BeTrue();
        (await Messages()).Should().BeEmpty();

        (await Persist(Part(11, 2, 3, "B", ts: T0 + 1))).Should().BeTrue();

        var stored = await Messages();
        stored.Should().ContainSingle();
        stored[0].Body.Should().Be("ABC");
        stored[0].IsMultipart.Should().BeTrue();
        stored[0].GatewayId.Should().Be("10");
        _hub.Verify(h => h.SmsReceived(It.Is<SmsReceivedPayload>(p => p.Id == stored[0].Id)), Times.Once);
    }

    [Test]
    public async Task A_later_message_reusing_the_concat_reference_is_not_dropped()
    {
        await Persist(Part(10, 1, 2, "first-1", concatRef: 5, ts: T0));
        await Persist(Part(11, 2, 2, "first-2", concatRef: 5, ts: T0 + 1));

        // An hour later the same sender reuses reference 5.
        var later = T0 + 3_600_000;
        await Persist(Part(20, 1, 2, "second-1", concatRef: 5, ts: later));
        await Persist(Part(21, 2, 2, "second-2", concatRef: 5, ts: later + 1));

        (await Messages()).Select(m => m.Body).Should().Equal("first-1first-2", "second-1second-2");
    }

    [Test]
    public async Task A_redelivered_part_is_a_duplicate()
    {
        await Persist(Part(10, 1, 2, "A"));
        (await Persist(Part(10, 1, 2, "A"))).Should().BeFalse();
        await Persist(Part(11, 2, 2, "B", ts: T0 + 1));
        (await Persist(Part(11, 2, 2, "B", ts: T0 + 1))).Should().BeFalse();

        (await Messages()).Should().ContainSingle().Which.Body.Should().Be("AB");
    }

    [Test]
    public async Task Parts_further_apart_than_the_window_are_not_joined()
    {
        await Persist(Part(10, 1, 2, "A", ts: T0));
        await Persist(Part(11, 2, 2, "B", ts: T0 + TimeSpan.FromMinutes(11).Ticks / TimeSpan.TicksPerMillisecond));

        (await Messages()).Should().BeEmpty();
    }

    [Test]
    public async Task The_sweeper_assembles_a_complete_group_that_was_never_assembled()
    {
        await using (var context = _db.CreateContext())
        {
            context.SmsInboundParts.AddRange(
                new SmsInboundPart { From = "+218910000001", ConcatRef = 9, PartNumber = 1, TotalParts = 2, Body = "X", GatewayId = 30, Ts = T0, CreatedAt = DateTime.UtcNow },
                new SmsInboundPart { From = "+218910000001", ConcatRef = 9, PartNumber = 2, TotalParts = 2, Body = "Y", GatewayId = 31, Ts = T0 + 5, CreatedAt = DateTime.UtcNow });
            await context.SaveChangesAsync();
        }

        var handler = new AssembleStrandedSmsCommandHandler(_db.Factory.Object, Settings().Object, _hub.Object,
            NullLogger<AssembleStrandedSmsCommandHandler>.Instance);
        var result = await handler.Handle(new AssembleStrandedSmsCommand("+218910000001", 9, 2, T0 + 5), CancellationToken.None);

        result.Data.Should().BeTrue();
        (await Messages()).Should().ContainSingle().Which.Body.Should().Be("XY");

        await using var check = _db.CreateContext();
        (await check.SmsInboundParts.AllAsync(p => p.AssembledSmsMessageId != null)).Should().BeTrue();
    }

    [Test]
    public async Task Too_many_parts_is_rejected_without_retrying()
    {
        (await Persist(Part(10, 1, InboundSmsAssembler.MaxParts + 1, "A"))).Should().BeFalse();
        await using var context = _db.CreateContext();
        (await context.SmsInboundParts.CountAsync()).Should().Be(0);
    }
}

[TestFixture]
public class SmsSendTests
{
    private SmsTestDb _db = null!;
    private Mock<ISmsGatewayClient> _gateway = null!;
    private Mock<IPermissionService> _permissions = null!;
    private readonly Mock<IApplicationHubWrapper> _hub = new();

    [SetUp]
    public async Task SetUp()
    {
        _db = await SmsTestDb.CreateAsync();
        _gateway = new Mock<ISmsGatewayClient>();
        _permissions = new Mock<IPermissionService>();
        _permissions.Setup(p => p.HasPermissionAsync(It.IsAny<string>())).ReturnsAsync(true);
    }

    [TearDown]
    public async Task TearDown() => await _db.DisposeAsync();

    private void GatewayReplies(string status, string? error = null) =>
        _gateway.Setup(g => g.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string _, int _, string? reference, CancellationToken _) => new SendSmsResult("gw-" + reference, status, reference, error));

    private Task<CleanArchitecture.Blazor.Application.Common.Models.Result<SendSmsResult>> Send(string to = "+218 91-234-5678") =>
        new SendAndPersistSmsCommandHandler(_gateway.Object, _db.Factory.Object, _hub.Object, _permissions.Object,
                NullLogger<SendAndPersistSmsCommandHandler>.Instance)
            .Handle(new SendAndPersistSmsCommand { To = to, Body = "hi" }, CancellationToken.None).AsTask();

    private Task<CleanArchitecture.Blazor.Application.Common.Models.Result<SendSmsResult>> Resend(int id) =>
        new ResendSmsCommandHandler(_gateway.Object, _db.Factory.Object, _hub.Object, _permissions.Object,
                NullLogger<ResendSmsCommandHandler>.Instance)
            .Handle(new ResendSmsCommand { Id = id }, CancellationToken.None).AsTask();

    private async Task<SmsMessage[]> Messages()
    {
        await using var context = _db.CreateContext();
        return await context.SmsMessages.OrderBy(m => m.Id).ToArrayAsync();
    }

    [Test]
    public async Task Accepted_by_the_phone_succeeds_and_is_stored_as_Accepted()
    {
        GatewayReplies("queued");

        var result = await Send();

        result.Succeeded.Should().BeTrue();
        var sms = (await Messages()).Should().ContainSingle().Subject;
        sms.Status.Should().Be(SmsStatus.Accepted);
        sms.To.Should().Be("+218912345678");
        sms.SentAt.Should().NotBeNull();
    }

    [Test]
    public async Task A_refused_send_is_a_failure_not_a_success()
    {
        GatewayReplies("failed", "no signal");

        var result = await Send();

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("no signal");
        (await Messages()).Single().Status.Should().Be(SmsStatus.Failed);
    }

    [Test]
    public async Task An_invalid_number_is_refused_before_calling_the_gateway()
    {
        var result = await Send("not a number");

        result.Succeeded.Should().BeFalse();
        _gateway.VerifyNoOtherCalls();
        (await Messages()).Should().BeEmpty();
    }

    [Test]
    public async Task Resend_keeps_the_failed_message_and_links_a_new_one_once()
    {
        GatewayReplies("failed", "no signal");
        await Send();
        var failed = (await Messages()).Single();

        GatewayReplies("queued");
        (await Resend(failed.Id)).Succeeded.Should().BeTrue();

        var all = await Messages();
        all.Should().HaveCount(2);
        all[0].Status.Should().Be(SmsStatus.Failed);
        all[1].RetryOfId.Should().Be(failed.Id);
        all[1].Status.Should().Be(SmsStatus.Accepted);

        var again = await Resend(failed.Id);
        again.Succeeded.Should().BeFalse();
        (await Messages()).Should().HaveCount(2);
    }

    [Test]
    public async Task Resend_refuses_a_message_that_was_accepted()
    {
        GatewayReplies("queued");
        await Send();

        (await Resend((await Messages()).Single().Id)).Succeeded.Should().BeFalse();
    }

    [Test]
    public void Queued_can_be_resent_only_once_it_is_stuck()
    {
        var now = DateTime.UtcNow;
        ResendSmsCommandHandler.CanResend(SmsDirection.Outbound, SmsStatus.Queued, now.AddMinutes(-1), now).Should().BeFalse();
        ResendSmsCommandHandler.CanResend(SmsDirection.Outbound, SmsStatus.Queued, now.AddMinutes(-11), now).Should().BeTrue();
        ResendSmsCommandHandler.CanResend(SmsDirection.Outbound, SmsStatus.Failed, now, now).Should().BeTrue();
        ResendSmsCommandHandler.CanResend(SmsDirection.Inbound, SmsStatus.Failed, now, now).Should().BeFalse();
        ResendSmsCommandHandler.CanResend(SmsDirection.Outbound, SmsStatus.Accepted, now.AddDays(-1), now).Should().BeFalse();
    }

    private ApplySmsSendEventCommandHandler EventHandler() =>
        new(_db.Factory.Object, _hub.Object, NullLogger<ApplySmsSendEventCommandHandler>.Instance);

    [Test]
    public async Task A_report_that_arrives_before_the_send_reply_is_not_overwritten()
    {
        // The phone reports the failure (webhook, own DbContext) before /send has returned.
        _gateway.Setup(g => g.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, string _, int _, string? reference, CancellationToken _) =>
            {
                var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                await EventHandler().Handle(new ApplySmsSendEventCommand(
                    new SmsSendEventDto(1, reference!, "failed", "radio off", ts)), CancellationToken.None);
                return new SendSmsResult("gw-" + reference, "queued", reference, null);
            });

        var result = await Send();

        result.Succeeded.Should().BeFalse();
        var sms = (await Messages()).Single();
        sms.Status.Should().Be(SmsStatus.Failed);
        sms.Error.Should().Be("radio off");
        sms.GatewayId.Should().StartWith("gw-");
    }

    [Test]
    public async Task A_send_that_times_out_is_Unknown_and_its_later_reports_still_apply()
    {
        _gateway.Setup(g => g.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SmsGatewayException("SMS gateway timed out sending the message.", "SendSms",
                innerException: new TaskCanceledException()));

        (await Send()).Succeeded.Should().BeFalse();
        var sms = (await Messages()).Single();
        sms.Status.Should().Be(SmsStatus.Unknown);

        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        (await EventHandler().Handle(new ApplySmsSendEventCommand(new SmsSendEventDto(1, sms.Reference!, "sent", null, ts)), CancellationToken.None))
            .Data.Should().BeTrue();
        (await Messages()).Single().Status.Should().Be(SmsStatus.Sent);
    }

    [Test]
    public async Task A_refused_connection_is_still_Failed()
    {
        _gateway.Setup(g => g.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SmsGatewayException("HTTP failure", "SendSms",
                innerException: new System.Net.Http.HttpRequestException("Connection refused")));

        (await Send()).Succeeded.Should().BeFalse();
        (await Messages()).Single().Status.Should().Be(SmsStatus.Failed);
    }

    [TestCase("0912345678", "+218912345678")]
    [TestCase("912345678", "+218912345678")]
    [TestCase("218912345678", "+218912345678")]
    [TestCase("00218912345678", "+218912345678")]
    [TestCase("+218912345678", "+218912345678")]
    [TestCase("+218 091-234-5678", "+218912345678")]
    [TestCase("091 234 5678", "+218912345678")]
    [TestCase("+201001234567", "+201001234567")]
    [TestCase("0021891234", null)]
    [TestCase("12345", null)]
    [TestCase("", null)]
    public void Sim_card_numbers_get_the_country_code_once(string stored, string? expected) =>
        SendConfigCommandHandler.ToInternational(stored).Should().Be(expected);
}

[TestFixture]
public class SmsGatewaySettingsProviderTests
{
    [Test]
    public async Task Callers_get_a_copy_so_editing_it_does_not_change_the_live_settings()
    {
        var cache = new SmsGatewaySettingsCache();
        cache.Set(new SmsGatewaySettingsDto { BaseUrl = "http://saved" });
        var options = Mock.Of<IOptionsMonitor<CleanArchitecture.Blazor.Infrastructure.Configurations.SmsGatewayOptions>>();
        var provider = new SmsGatewaySettingsProvider(Mock.Of<IApplicationDbContextFactory>(), options, cache,
            NullLogger<SmsGatewaySettingsProvider>.Instance);

        var copy = await provider.GetAsync();
        copy.BaseUrl = "http://typed-but-not-saved";

        cache.Current!.BaseUrl.Should().Be("http://saved");
        (await provider.GetAsync()).BaseUrl.Should().Be("http://saved");
    }
}
