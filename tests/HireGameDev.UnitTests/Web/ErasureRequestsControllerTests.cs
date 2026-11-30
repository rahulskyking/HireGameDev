using System.Reflection;
using System.Security.Claims;
using HireGameDev.Application.Abstractions;
using HireGameDev.Infrastructure.Identity;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Xunit;

namespace HireGameDev.UnitTests.Web;

public sealed class ErasureRequestsControllerTests
{
    [Theory]
    [InlineData("account", "account.erasure_requested")]
    [InlineData("data", "data.erasure_requested")]
    public async Task SubmitRecordsOnlyARequest(string scope, string action)
    {
        var clock = new Clock();
        await using var db = Database(clock);
        var user = new ApplicationUser { Id = Guid.NewGuid(), IsActive = true };
        db.Users.Add(user); await db.SaveChangesAsync();
        var controller = Controller(db, clock, user.Id, "Development");
        Assert.IsType<ViewResult>(await controller.Submit(true, scope, default));
        var request = Assert.Single(db.AuditLogs);
        Assert.Equal(action, request.Action);
        Assert.Equal(user.Id, request.ActorUserId);
        Assert.True((await db.Users.FindAsync(user.Id))!.IsActive);
        Assert.IsType<BadRequestResult>(await controller.Submit(true, "unknown", default));
        Assert.IsType<BadRequestResult>(await controller.Submit(false, scope, default));
        Assert.Single(db.AuditLogs);
    }

    [Fact]
    public async Task EndpointsRemainDisabledOutsideDevelopment()
    {
        var clock = new Clock(); await using var db = Database(clock);
        var controller = Controller(db, clock, Guid.NewGuid(), "Production");
        Assert.IsType<NotFoundResult>(await controller.Submit(true, "account", default));
        Assert.IsType<NotFoundResult>(await controller.Review(null, default));
        Assert.IsType<NotFoundResult>(await controller.MarkFulfilled(Guid.NewGuid().ToString(), "test", true, default));
        Assert.Empty(db.AuditLogs);
    }

    [Fact]
    public void ReviewAndCompletionRequireAdminPolicyAndCsrf()
    {
        foreach (var name in new[] { nameof(ErasureRequestsController.MarkReviewed), nameof(ErasureRequestsController.MarkFulfilled) })
        {
            var method = typeof(ErasureRequestsController).GetMethod(name)!;
            Assert.Equal(AuthorizationPolicies.AdminOnly, method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
            Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }
        Assert.NotNull(typeof(ErasureRequestsController).GetMethod(nameof(ErasureRequestsController.Submit))!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }

    private static AppDbContext Database(IClock clock) => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, clock);
    private static ErasureRequestsController Controller(AppDbContext db, IClock clock, Guid actor, string environment)
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString()) }, "test")) };
        return new ErasureRequestsController(db, clock, new TestEnvironment { EnvironmentName = environment }, null!)
            { ControllerContext = new ControllerContext { HttpContext = context } };
    }
    private sealed class Clock : IClock { public DateTimeOffset UtcNow => DateTimeOffset.UtcNow; }
    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
