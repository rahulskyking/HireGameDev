using HireGameDev.Application.Abstractions.Email;
using HireGameDev.Infrastructure;
using HireGameDev.Infrastructure.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace HireGameDev.UnitTests.Infrastructure;

public sealed class EmailProviderRegistrationTests
{
    [Theory]
    [InlineData("Brevo", typeof(BrevoEmailSender))]
    [InlineData("Resend", typeof(ResendEmailSender))]
    [InlineData("Dev", typeof(DevEmailSender))]
    public void ConfiguredProviderRegistersCorrectSender(string provider, Type expected)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=test;Password=test",
            ["Email:Provider"] = provider
        }).Build();
        services.AddInfrastructure(config, new TestEnvironment());
        using var container = services.BuildServiceProvider();
        using var scope = container.CreateScope();
        Assert.IsType(expected, scope.ServiceProvider.GetRequiredService<IEmailSender>());
    }

    [Fact]
    public void InvalidProviderDoesNotSilentlySelectDev()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=test;Password=test",
            ["Email:Provider"] = "misspelled"
        }).Build();
        Assert.Throws<InvalidOperationException>(() => services.AddInfrastructure(config, new TestEnvironment()));
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
