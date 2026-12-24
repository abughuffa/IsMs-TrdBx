#nullable enable
using System.Threading.Tasks;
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

/// <summary>
/// SmsGatewayClient against the phone's real responses (GatewayServer.kt in mobile/SmsGateway): status codes and
/// bodies as kotlinx.serialization writes them (null fields left out).
/// </summary>
[TestFixture]
public class SmsGatewayClientContractTests
{
    private sealed class FakePhone : System.Net.Http.HttpMessageHandler
    {
        public System.Net.HttpStatusCode Code { get; set; } = System.Net.HttpStatusCode.OK;
        public string Body { get; set; } = "{}";
        public System.Net.Http.HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new System.Net.Http.HttpResponseMessage(Code)
            {
                Content = new System.Net.Http.StringContent(Body, System.Text.Encoding.UTF8, "application/json")
            };
        }
    }

    private static (CleanArchitecture.Blazor.Infrastructure.Services.SmsGatewayClient Client, FakePhone Phone) Create()
    {
        var phone = new FakePhone();
        var cache = new CleanArchitecture.Blazor.Infrastructure.TrdBx.Services.SmsGatewaySettingsCache();
        cache.Set(new CleanArchitecture.Blazor.Application.Features.SmsGatewaySettings.DTOs.SmsGatewaySettingsDto
        {
            BaseUrl = "http://127.0.0.1:8081", ApiKey = "k", TimeoutSeconds = 5
        });
        var client = new CleanArchitecture.Blazor.Infrastructure.Services.SmsGatewayClient(
            new System.Net.Http.HttpClient(phone),
            Moq.Mock.Of<CleanArchitecture.Blazor.Application.Common.Interfaces.ISmsGatewaySettingsProvider>(),
            cache,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<CleanArchitecture.Blazor.Infrastructure.Services.SmsGatewayClient>.Instance);
        return (client, phone);
    }

    [Test]
    public async Task Status_reads_the_phone_reply()
    {
        var (client, phone) = Create();
        phone.Body = """{"mode":"USB","uptimeSec":16,"simReady":true,"sentCount":3,"receivedCount":9}""";

        var status = await client.GetStatusAsync();

        status.Should().Be(new SmsGatewayStatusDto("USB", 16, true, 3, 9));
        phone.Last!.Headers.GetValues("X-Api-Key").Should().Equal("k");
    }

    [Test]
    public async Task Send_posts_what_the_phone_expects_and_reads_202_queued()
    {
        var (client, phone) = Create();
        phone.Code = System.Net.HttpStatusCode.Accepted;
        phone.Body = """{"id":"ref1","status":"queued","reference":"ref1"}""";

        var result = await client.SendAsync("+218912345678", "مرحبا", 1, "ref1");

        result.Should().Be(new SendSmsResult("ref1", "queued", "ref1"));
        phone.Last!.RequestUri!.AbsolutePath.Should().Be("/send");
        using var sent = JsonDocument.Parse(phone.LastBody!);
        sent.RootElement.GetProperty("to").GetString().Should().Be("+218912345678");
        sent.RootElement.GetProperty("body").GetString().Should().Be("مرحبا");
        sent.RootElement.GetProperty("simSlot").GetInt32().Should().Be(1);
        sent.RootElement.GetProperty("reference").GetString().Should().Be("ref1");
    }

    [Test]
    public async Task Send_reads_502_failed_as_a_refusal_with_the_phone_reason()
    {
        var (client, phone) = Create();
        phone.Code = System.Net.HttpStatusCode.BadGateway;
        phone.Body = """{"id":"ref1","status":"failed","error":"Generic failure"}""";

        var result = await client.SendAsync("+218912345678", "hi", 0, "ref1");

        result.Status.Should().Be("failed");
        result.Error.Should().Be("Generic failure");
    }

    [Test]
    public async Task Send_reads_400_with_the_detail_not_the_code()
    {
        var (client, phone) = Create();
        phone.Code = System.Net.HttpStatusCode.BadRequest;
        phone.Body = """{"error":"bad_request","detail":"'to' and 'body' are required"}""";

        var result = await client.SendAsync("+218912345678", "hi", 0, "ref1");

        result.Status.Should().Be("failed");
        result.Error.Should().Be("'to' and 'body' are required");
    }

    [Test]
    public async Task Outbox_reads_the_phone_send_events()
    {
        var (client, phone) = Create();
        phone.Body = """{"events":[{"id":3,"reference":"r1","status":"queued","ts":1766000000000},{"id":4,"reference":"r1","status":"failed","error":"No service","ts":1766000000500}]}""";

        var events = await client.GetSendEventsAsync(2, 200);

        phone.Last!.RequestUri!.PathAndQuery.Should().Be("/outbox?since=2&limit=200");
        events.Should().Equal(
            new SmsSendEventDto(3, "r1", "queued", null, 1766000000000),
            new SmsSendEventDto(4, "r1", "failed", "No service", 1766000000500));
    }

    [Test]
    public async Task A_wrong_api_key_is_a_401_gateway_error()
    {
        var (client, phone) = Create();
        phone.Code = System.Net.HttpStatusCode.Unauthorized;
        phone.Body = """{"error":"unauthorized","detail":"Missing or wrong X-Api-Key"}""";

        var act = () => client.GetStatusAsync();

        (await act.Should().ThrowAsync<CleanArchitecture.Blazor.Application.Common.ExceptionHandlers.SmsGatewayException>())
            .Which.StatusCode.Should().Be(401);
    }

    [Test]
    public async Task Inbox_reads_parts_with_the_phone_field_names()
    {
        var (client, phone) = Create();
        phone.Body = """{"messages":[{"id":5,"from":"+218910000001","body":"a","ts":1766000000000,"simSlot":-1},{"id":6,"from":"+218910000001","body":"b","ts":1766000000001,"simSlot":2,"concatRef":7,"partNumber":1,"totalParts":2}]}""";

        var items = await client.GetInboxAsync(4, 200);

        phone.Last!.RequestUri!.PathAndQuery.Should().Be("/inbox?since=4&limit=200");
        items.Should().HaveCount(2);
        items[0].ConcatRef.Should().BeNull();
        items[1].ConcatRef.Should().Be(7);
        items[1].TotalParts.Should().Be(2);
    }
}
