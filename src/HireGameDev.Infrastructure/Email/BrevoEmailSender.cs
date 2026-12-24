using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HireGameDev.Application.Abstractions.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HireGameDev.Infrastructure.Email;

/// <summary>Sends transactional messages through Brevo's HTTPS API.</summary>
internal sealed class BrevoEmailSender : IEmailSender
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private readonly HttpClient _client;
    private readonly EmailOptions _options;
    private readonly ILogger<BrevoEmailSender> _logger;

    public BrevoEmailSender(HttpClient client, IOptions<EmailOptions> options, ILogger<BrevoEmailSender> logger)
    {
        _client = client;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrWhiteSpace(_options.BrevoApiKey))
            throw new InvalidOperationException("Email:Provider is set to 'Brevo', but 'Email:BrevoApiKey' is not configured.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/email");
        request.Headers.Add("api-key", _options.BrevoApiKey);
        request.Content = JsonContent.Create(new
        {
            sender = new { email = _options.FromAddress, name = _options.FromName },
            to = new[] { new { email = message.To } },
            subject = message.Subject,
            htmlContent = message.HtmlBody,
            textContent = message.TextBody
        }, options: JsonOptions);

        using var response = await _client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Do not log provider response bodies, message contents, addresses, or keys.
            _logger.LogError("Brevo API failed with HTTP {StatusCode} for email tag '{Tag}'.",
                (int)response.StatusCode, message.Tag ?? "none");
            throw new HttpRequestException($"Brevo email request failed with status code {(int)response.StatusCode}.");
        }

        // Acceptance by the API is not a delivery guarantee (messages can also be queued).
        _logger.LogInformation("Brevo accepted email request ({Tag}).", message.Tag ?? "none");
    }
}
