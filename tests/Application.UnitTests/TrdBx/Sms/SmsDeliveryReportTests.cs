#nullable enable
using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CleanArchitecture.Blazor.Application.Common.Interfaces;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.ApplySendEvent;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.Commands.PersistSms;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Domain.Entities;
using CleanArchitecture.Blazor.Domain.Enums;
using CleanArchitecture.Blazor.Server.UI.Endpoints;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Sms;

/// <summary>Send and delivery results from the phone (GET /outbox, webhook "type": "status").</summary>
[TestFixture]
public class SmsDeliveryReportTests
{
    private static readonly DateTime At = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    private static SmsMessage Outbound(SmsStatus status) => new()
    {
        Direction = SmsDirection.Outbound, To = "+218910000001", Body = "hi", Reference = "r1", Status = status
    };

    [TestCase(SmsStatus.Accepted, "sent", SmsStatus.Sent)]
    [TestCase(SmsStatus.Queued, "sent", SmsStatus.Sent)]
    [TestCase(SmsStatus.Unknown, "sent", SmsStatus.Sent)]
    [TestCase(SmsStatus.Accepted, "failed", SmsStatus.Failed)]
    [TestCase(SmsStatus.Accepted, "delivered", SmsStatus.Delivered)]
    [TestCase(SmsStatus.Sent, "delivered", SmsStatus.Delivered)]
    [TestCase(SmsStatus.Sent, "undelivered", SmsStatus.Failed)]
    public void A_step_forward_is_applied(SmsStatus from, string reported, SmsStatus expected)
    {
        var m = Outbound(from);

        ApplySmsSendEventCommandHandler.Apply(m, reported, null, At).Should().BeTrue();

        m.Status.Should().Be(expected);
    }

    [TestCase(SmsStatus.Delivered, "sent")]
    [TestCase(SmsStatus.Delivered, "undelivered")]
    [TestCase(SmsStatus.Sent, "sent")]
    [TestCase(SmsStatus.Sent, "failed")]
    [TestCase(SmsStatus.Failed, "sent")]
    [TestCase(SmsStatus.Failed, "delivered")]
    [TestCase(SmsStatus.Accepted, "queued")]
    [TestCase(SmsStatus.Accepted, "something-new")]
    public void A_step_backwards_or_sideways_changes_nothing(SmsStatus from, string reported)
    {
        var m = Outbound(from);

        ApplySmsSendEventCommandHandler.Apply(m, reported, "x", At).Should().BeFalse();

        m.Status.Should().Be(from);
    }

    [Test]
    public void Delivered_sets_both_times_and_clears_the_error()
    {
        var m = Outbound(SmsStatus.Accepted);
        m.Error = "old";

        ApplySmsSendEventCommandHandler.Apply(m, "delivered", null, At);

        m.DeliveredAt.Should().Be(At);
        m.SentAt.Should().Be(At);
        m.Error.Should().BeNull();
    }

    [Test]
    public void Undelivered_keeps_the_phone_reason_or_says_not_delivered()
    {
        var withReason = Outbound(SmsStatus.Sent);
        ApplySmsSendEventCommandHandler.Apply(withReason, "undelivered", "Rejected by network", At);
        withReason.Error.Should().Be("Rejected by network");

        var without = Outbound(SmsStatus.Sent);
        ApplySmsSendEventCommandHandler.Apply(without, "undelivered", null, At);
        without.Error.Should().Be(ApplySmsSendEventCommandHandler.NotDeliveredError);
    }

    [Test]
    public void Inbound_messages_are_never_touched()
    {
        var m = new SmsMessage { Direction = SmsDirection.Inbound, Status = SmsStatus.Received, Reference = "r1" };

        ApplySmsSendEventCommandHandler.Apply(m, "delivered", null, At).Should().BeFalse();
    }

    [Test]
    public async Task The_handler_finds_the_message_by_reference_and_ignores_unknown_ones()
    {
        await using var db = await SmsTestDb.CreateAsync();
        await using (var ctx = db.CreateContext())
        {
            ctx.SmsMessages.Add(Outbound(SmsStatus.Accepted));
            await ctx.SaveChangesAsync();
        }
        var hub = new Mock<IApplicationHubWrapper>();
        var handler = new ApplySmsSendEventCommandHandler(db.Factory.Object, hub.Object,
            NullLogger<ApplySmsSendEventCommandHandler>.Instance);
        var ts = new DateTimeOffset(At).ToUnixTimeMilliseconds();

        (await handler.Handle(new ApplySmsSendEventCommand(new SmsSendEventDto(1, "nope", "sent", null, ts)), CancellationToken.None))
            .Data.Should().BeFalse();
        (await handler.Handle(new ApplySmsSendEventCommand(new SmsSendEventDto(2, "r1", "delivered", null, ts)), CancellationToken.None))
            .Data.Should().BeTrue();
        // The webhook and the poller both bring the same result: the second changes nothing.
        (await handler.Handle(new ApplySmsSendEventCommand(new SmsSendEventDto(2, "r1", "delivered", null, ts)), CancellationToken.None))
            .Data.Should().BeFalse();

        await using var check = db.CreateContext();
        var stored = await check.SmsMessages.SingleAsync();
        stored.Status.Should().Be(SmsStatus.Delivered);
        stored.DeliveredAt.Should().Be(At);
        hub.Verify(h => h.SmsStatusChanged(It.IsAny<SmsStatusChangedPayload>()), Times.Once);
    }

    [Test]
    public void The_phone_webhook_status_push_reads_into_the_payload()
    {
        // As WebhookDispatcher.dispatchSendEvent writes it (error left out when there is none).
        const string json = """{"type":"status","id":12,"reference":"r1","status":"undelivered","error":"The network reported the message as not delivered","ts":1766570400000}""";

        var p = JsonSerializer.Deserialize<SmsWebhookEndpoints.StatusPayload>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        p.Should().Be(new SmsWebhookEndpoints.StatusPayload(12, "r1", "undelivered",
            "The network reported the message as not delivered", 1766570400000));
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(-1, 0)]
    [TestCase(3, 0)]
    [TestCase(null, 0)]
    public void Inbound_sim_slot_is_0_or_1(int? reported, int stored) =>
        InboundSmsAssembler.SimSlotOrZero(reported).Should().Be(stored);
}
