using HireGameDev.Infrastructure.Email;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace HireGameDev.UnitTests.Infrastructure;

public sealed class EmailConfigurationTests
{
    [Fact]
    public void BrevoApiKeyBindsFromDocumentedSetting()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Provider"] = "Brevo",
            ["Email:BrevoApiKey"] = "test-key"
        }).Build();
        var options = config.GetSection(EmailOptions.SectionName).Get<EmailOptions>();
        Assert.NotNull(options);
        Assert.Equal("Brevo", options.Provider);
        Assert.Equal("test-key", options.BrevoApiKey);
    }

    [Fact]
    public void ResendApiKeyBindsFromDocumentedSetting()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Provider"] = "Resend",
            ["Email:ResendApiKey"] = "test-key"
        }).Build();
        var options = config.GetSection(EmailOptions.SectionName).Get<EmailOptions>();
        Assert.NotNull(options);
        Assert.Equal("Resend", options.Provider);
        Assert.Equal("test-key", options.ResendApiKey);
    }
}
