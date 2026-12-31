using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using CleanArchitecture.Blazor.Infrastructure.Configurations;
using CleanArchitecture.Blazor.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using Xunit;

namespace Infrastructure.UnitTests;

public class EmailTemplateRenderTests : IDisposable
{
    private readonly string _previousDirectory = Directory.GetCurrentDirectory();
    private readonly MailService _mailService = new(new SmtpClientOptions(), NullLogger<MailService>.Instance);

    public EmailTemplateRenderTests()
    {
        // MailService looks for the templates under the current directory, which is the web project when the app runs.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CleanArchitecture.Blazor.slnx")))
            root = root.Parent;
        Assert.NotNull(root);
        Directory.SetCurrentDirectory(Path.Combine(root.FullName, "src", "Server.UI"));
    }

    public void Dispose() => Directory.SetCurrentDirectory(_previousDirectory);

    [Theory]
    [InlineData("_authenticatorcode", "test-code")]
    [InlineData("_authenticatorcode_ar", "test-code")]
    [InlineData("_recoverypassword", "https://example.com/reset")]
    [InlineData("_recoverypassword_ar", "https://example.com/reset")]
    [InlineData("_useractivation", "https://example.com/activate")]
    [InlineData("_useractivation_ar", "https://example.com/activate")]
    [InlineData("_welcome", "https://example.com/login")]
    [InlineData("_welcome_ar", "https://example.com/login")]
    public async Task RenderAsync_fills_every_value_of_the_template(string template, string expected)
    {
        var values = new Dictionary<string, string>
        {
            ["app_name"] = "Test App", ["company"] = "Test Company", ["user_name"] = "test.user",
            ["authenticator_code"] = "test-code", ["request_url"] = "https://example.com/reset",
            ["activation_url"] = "https://example.com/activate", ["login_url"] = "https://example.com/login"
        };
        var source = await File.ReadAllTextAsync($"Resources/EmailTemplates/{template}.cshtml");

        var html = await _mailService.RenderAsync(template, new
        {
            AppName = "Test App", Company = "Test Company", UserName = "test.user", AuthenticatorCode = "test-code",
            RequestUrl = "https://example.com/reset", ActivationUrl = "https://example.com/activate",
            LoginUrl = "https://example.com/login"
        });

        Assert.Contains(expected, html);
        Assert.Equal(Regex.Replace(source, @"\{\{\s*(\w+)\s*\}\}", m => values[m.Groups[1].Value]), html);
    }

    [Fact]
    public async Task RenderAsync_throws_when_the_template_does_not_exist() =>
        await Assert.ThrowsAsync<FileNotFoundException>(() => _mailService.RenderAsync("_missing", new { }));

    [Theory]
    [InlineData("ar-LY", "تسجيل الدخول")]
    [InlineData("en-US", "Log In")]
    [InlineData("de-DE", "Log In")]
    public async Task SendAsync_uses_the_template_of_the_current_language(string culture, string expected)
    {
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var received = ReceiveOneMessageAsync(server);
        var mailService = new MailService(new SmtpClientOptions
        {
            Host = "127.0.0.1", Port = ((IPEndPoint)server.LocalEndpoint).Port, UseSsl = false,
            RequireCredentials = false, DefaultFromEmail = "app@example.com"
        }, NullLogger<MailService>.Instance);

        await mailService.SendAsync("user@example.com", "Subject", "_welcome",
            new { AppName = "App", Company = "Co", UserName = "u", LoginUrl = "#" });

        var message = await received.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains(expected, message.HtmlBody);
    }

    /// <summary>A mail server that accepts one message without checking anything.</summary>
    private static async Task<MimeMessage> ReceiveOneMessageAsync(TcpListener server)
    {
        using var client = await server.AcceptTcpClientAsync();
        using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
        await using var writer = new StreamWriter(client.GetStream(), new UTF8Encoding(false)) { NewLine = "\r\n", AutoFlush = true };
        var message = new StringBuilder();
        await writer.WriteLineAsync("220 test");
        while (await reader.ReadLineAsync() is { } command && command != "QUIT")
        {
            if (command != "DATA")
            {
                await writer.WriteLineAsync("250 OK");
                continue;
            }

            await writer.WriteLineAsync("354 go");
            while (await reader.ReadLineAsync() is { } line && line != ".")
                message.Append(line.StartsWith("..") ? line[1..] : line).Append("\r\n");
            await writer.WriteLineAsync("250 OK");
        }

        await writer.WriteLineAsync("221 bye");
        return await MimeMessage.LoadAsync(new MemoryStream(Encoding.UTF8.GetBytes(message.ToString())));
    }
}
