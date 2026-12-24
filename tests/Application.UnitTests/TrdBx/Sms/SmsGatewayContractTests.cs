#nullable enable
using System.Text.Json;
using CleanArchitecture.Blazor.Application.Features.SmsMessages.DTOs;
using CleanArchitecture.Blazor.Server.UI.Endpoints;
using FluentAssertions;
using NUnit.Framework;

namespace CleanArchitecture.Blazor.Application.UnitTests.TrdBx.Sms;

/// <summary>
/// The JSON the phone app (SmsGateway: InboxDb.since → InboxMessage, WebhookDispatcher.dispatch) really sends.
/// The two use different names for the concatenation reference: /inbox says "concatRef", the webhook "refNumber".
/// </summary>
[TestFixture]
public class SmsGatewayContractTests
{
    [Test]
    public void Inbox_item_reads_the_phone_field_names()
    {
        const string json = """{"id":42,"from":"+218910000001","body":"part","ts":1766000000000,"simSlot":1,"concatRef":7,"partNumber":2,"totalParts":3}""";

        var item = JsonSerializer.Deserialize<SmsInboxItemDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        item.Should().Be(new SmsInboxItemDto(42, "+218910000001", "part", 1766000000000, 1, 7, 2, 3));
    }

    [Test]
    public void Webhook_payload_reads_the_phone_field_names()
    {
        const string json = """{"id":42,"from":"+218910000001","body":"part","ts":1766000000000,"simSlot":1,"refNumber":7,"partNumber":2,"totalParts":3}""";

        var payload = JsonSerializer.Deserialize<SmsWebhookEndpoints.InboundPayload>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        payload.ConcatRef.Should().Be(7);
        payload.PartNumber.Should().Be(2);
        payload.TotalParts.Should().Be(3);
        payload.SimSlot.Should().Be(1);
    }
}
