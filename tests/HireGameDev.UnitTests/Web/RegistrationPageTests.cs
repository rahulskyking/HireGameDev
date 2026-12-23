using System.Reflection;
using HireGameDev.Application.Abstractions.Auth;
using HireGameDev.Application.Features.Auth;
using HireGameDev.Domain.Enums;
using HireGameDev.Web.Controllers;
using HireGameDev.Web.Models.Account;
using HireGameDev.Web.Portals;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Xunit;

namespace HireGameDev.UnitTests.Web;

public sealed class RegistrationPageTests
{
    [Theory]
    [InlineData("candidate", AccountType.Candidate, true)]
    [InlineData("studio", AccountType.Studio, false)]
    public async Task RegistrationPage_SelectsRoleAndFiltersProviders(string type, AccountType expected, bool githubVisible)
    {
        var controller = CreateController();
        var view = Assert.IsType<ViewResult>(await controller.Register(type, null, default));
        var model = Assert.IsType<RegisterViewModel>(view.Model);
        Assert.Equal(expected, model.AccountType);
        Assert.True(model.IsPortalRoleLocked);
        Assert.Equal(githubVisible, model.ExternalProviders.Any(p => p.Scheme == "GitHub"));
        Assert.Contains(expected == AccountType.Studio ? "type=candidate" : "type=studio", model.AlternatePortalUrl);
    }

    [Theory]
    [InlineData("candidate", AccountType.Studio, AccountType.Candidate)]
    [InlineData("studio", AccountType.Candidate, AccountType.Studio)]
    public async Task InvalidSubmission_UsesPageRoleRatherThanPostedRole(string type, AccountType submitted, AccountType expected)
    {
        var controller = CreateController();
        controller.ModelState.AddModelError("Email", "Invalid email");
        var view = Assert.IsType<ViewResult>(await controller.Register(new RegisterViewModel { AccountType = submitted }, default, type));
        var model = Assert.IsType<RegisterViewModel>(view.Model);
        Assert.Equal(expected, model.AccountType);
        Assert.True(model.IsPortalRoleLocked);
        Assert.Contains(model.ExternalProviders, p => p.Scheme == "Google");
        Assert.Equal(expected == AccountType.Candidate, model.ExternalProviders.Any(p => p.Scheme == "GitHub"));
    }

    [Fact]
    public async Task ExistingSingleHostStudioForm_StillPreservesItsRole()
    {
        var controller = CreateController();
        controller.ModelState.AddModelError("Email", "Invalid email");
        var view = Assert.IsType<ViewResult>(await controller.Register(new RegisterViewModel { AccountType = AccountType.Studio }, default));
        Assert.Equal(AccountType.Studio, Assert.IsType<RegisterViewModel>(view.Model).AccountType);
    }

    private static AccountController CreateController()
    {
        var auth = DispatchProxy.Create<IAuthService, RegistrationAuthProxy>();
        var navigator = new PortalNavigator(Options.Create(new PortalOptions()), null!);
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("localhost");
        return new AccountController(auth, null!, navigator) { ControllerContext = new ControllerContext { HttpContext = http } };
    }
}

public class RegistrationAuthProxy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name == nameof(IAuthService.GetConfiguredExternalProvidersAsync))
            return Task.FromResult<IReadOnlyList<ExternalProviderDescriptor>>(
                new[] { new ExternalProviderDescriptor("Google", "Google", true), new ExternalProviderDescriptor("GitHub", "GitHub", false) });
        throw new NotSupportedException(method?.Name);
    }
}
