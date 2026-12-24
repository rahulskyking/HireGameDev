using HireGameDev.Application;
using HireGameDev.Application.Abstractions.Auth;
using HireGameDev.Application.Abstractions.ReferenceData;
using HireGameDev.Application.Abstractions.Settings;
using HireGameDev.Infrastructure;
using HireGameDev.Infrastructure.Email;
using Microsoft.Extensions.Options;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Portals;
using HireGameDev.Web.RateLimiting;
using HireGameDev.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Optional git-ignored local override, loaded after environment variables and user secrets.
    builder.Configuration.AddJsonFile(
        $"appsettings.{builder.Environment.EnvironmentName}.local.json",
        optional: true,
        reloadOnChange: true);

    builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddHttpClient("wikidata", client =>
    {
        client.Timeout = TimeSpan.FromSeconds(12);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("HireGameDev/1.0 (https://hiregamedev.com/)");
    });
    builder.Services.AddHttpClient("igdb", client => client.Timeout = TimeSpan.FromSeconds(12));
    builder.Services.AddSingleton<CompanySuggestionService>();
    builder.Services.AddSingleton<IgdbCompanySuggestionService>();
    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
    builder.Services.AddHireGameDevPortalsAndCookieSecurity(builder.Configuration, builder.Environment);
    builder.Services.AddHireGameDevAuthorization();
    builder.Services.AddHireGameDevNetworkingAndRateLimiting(builder.Configuration);

    builder.Services.AddControllersWithViews(options =>
    {
        // Enforce CSRF anti-forgery verification on all unsafe HTTP methods (POST/PUT/PATCH/DELETE) by default.
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    });

    builder.Services.AddHealthChecks();

    var app = builder.Build();

    // Log configuration state only, never API keys, sender addresses or message content.
    var emailOptions = app.Services.GetRequiredService<IOptions<EmailOptions>>().Value;
    app.Logger.LogInformation("Email provider selected at startup: {EmailProvider}. Restart after changing providers.", emailOptions.Provider);
    if (string.Equals(emailOptions.Provider, "Brevo", StringComparison.OrdinalIgnoreCase) &&
        string.IsNullOrWhiteSpace(emailOptions.BrevoApiKey))
        app.Logger.LogWarning("Brevo API key is missing. Configure Email:BrevoApiKey in a protected local setting or environment variable.");
    if (app.Environment.IsDevelopment() && string.Equals(emailOptions.Provider, "Dev", StringComparison.OrdinalIgnoreCase))
        app.Logger.LogWarning("Email provider Dev only writes local previews; it does not call Brevo. Set Email:Provider to Brevo and restart to send real email.");

    await using (var scope = app.Services.CreateAsyncScope())
    {
        var referenceDataSeeder = scope.ServiceProvider.GetRequiredService<IReferenceDataSeeder>();
        await referenceDataSeeder.SeedAsync();

        var appSettingsSeeder = scope.ServiceProvider.GetRequiredService<IAppSettingsSeeder>();
        await appSettingsSeeder.SeedAsync();

        var adminBootstrapSeeder = scope.ServiceProvider.GetRequiredService<IAdminBootstrapSeeder>();
        await adminBootstrapSeeder.SeedAsync();
    }

    // Must run first so RemoteIpAddress, Request.Scheme, and allowlisted Request.Host reflect trusted reverse proxies.
    app.UseForwardedHeaders();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Home/Error");
        app.UseHsts();
    }

    app.Use(async (context, next) =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        await next();
    });

    app.UseHttpsRedirection();
    app.UseHireGameDevPortalRoutingGuard();
    app.UseStaticFiles();

    app.UseSerilogRequestLogging();

    app.UseRouting();

    app.UseRateLimiter();

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapHealthChecks("/health").AllowAnonymous();

    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "HireGameDev.Web terminated unexpectedly during startup.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
