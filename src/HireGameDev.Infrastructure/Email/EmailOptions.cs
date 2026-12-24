namespace HireGameDev.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>
    /// Supported values: "Dev" (local previews), "Brevo", or "Resend".
    /// </summary>
    public string Provider { get; init; } = "Dev";

    public string FromAddress { get; init; } = "noreply@hiregamedev.in";

    public string FromName { get; init; } = "HireGameDev";

    public string BrevoApiKey { get; init; } = string.Empty;

    public string ResendApiKey { get; init; } = string.Empty;

    public string DevOutputDirectory { get; init; } = "logs/emails";
}
