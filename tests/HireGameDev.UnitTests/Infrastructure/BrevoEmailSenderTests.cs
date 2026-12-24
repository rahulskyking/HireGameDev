using System.Net;
using System.Text.Json;
using HireGameDev.Application.Abstractions.Email;
using HireGameDev.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace HireGameDev.UnitTests.Infrastructure;

public sealed class BrevoEmailSenderTests
{
    [Fact]
    public async Task SendsExpectedRequestWithoutLoggingOrChangingContent()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        var sender = CreateSender(handler, "test-key");
        await sender.SendAsync(new EmailMessage("recipient@example.com", "Verify", "<p>link</p>", "link", "confirm"));

        Assert.Equal("https://api.brevo.com/v3/smtp/email", handler.Uri);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("test-key", handler.ApiKey);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("sender@example.com", body.RootElement.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("HireGameDev", body.RootElement.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal("recipient@example.com", body.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("Verify", body.RootElement.GetProperty("subject").GetString());
        Assert.Equal("<p>link</p>", body.RootElement.GetProperty("htmlContent").GetString());
        Assert.Equal("link", body.RootElement.GetProperty("textContent").GetString());
    }

    [Fact]
    public async Task MissingKeyFailsBeforeNetworkRequest()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSender(handler, "").SendAsync(new EmailMessage("a@b.com", "s", "body")));
        Assert.Null(handler.Uri);
    }

    [Fact]
    public async Task ProviderRejectionIsReported()
    {
        var handler = new RecordingHandler(HttpStatusCode.TooManyRequests);
        await Assert.ThrowsAsync<HttpRequestException>(() => CreateSender(handler, "key").SendAsync(new EmailMessage("a@b.com", "s", "body")));
    }

    [Fact]
    public async Task OptionalTextIsOmittedWhenAbsent()
    {
        var handler = new RecordingHandler(HttpStatusCode.Created);
        await CreateSender(handler, "key").SendAsync(new EmailMessage("a@b.com", "s", "body"));
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.False(body.RootElement.TryGetProperty("textContent", out _));
    }

    private static BrevoEmailSender CreateSender(RecordingHandler handler, string key) => new(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.brevo.com/v3/") },
        Options.Create(new EmailOptions { FromAddress = "sender@example.com", FromName = "HireGameDev", BrevoApiKey = key }),
        NullLogger<BrevoEmailSender>.Instance);

    private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public string? Uri { get; private set; }
        public HttpMethod? Method { get; private set; }
        public string? ApiKey { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri?.ToString();
            Method = request.Method;
            ApiKey = request.Headers.GetValues("api-key").Single();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status);
        }
    }
}
