using System.Reflection;
using System.Security.Claims;
using HireGameDev.Application.Abstractions;
using HireGameDev.Infrastructure.Identity;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Controllers;
using HireGameDev.Web.Portals;
using Microsoft.AspNetCore.Identity;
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
    public async Task ProductionIntakeRequiresAnActiveAccountAndAdminActionsRequireAdmin()
    {
        var clock = new Clock(); await using var db = Database(clock);
        var user = new ApplicationUser { Id = Guid.NewGuid(), IsActive = true };
        db.Users.Add(user); await db.SaveChangesAsync();
        var controller = Controller(db, clock, user.Id, "Production");
        Assert.IsType<ViewResult>(await controller.Submit(true, "account", default));
        Assert.IsType<ForbidResult>(await controller.Review(null, default));
        Assert.IsType<ForbidResult>(await controller.Details(Guid.NewGuid().ToString(), default));
        Assert.IsType<ForbidResult>(await controller.RecordFollowUp(Guid.NewGuid().ToString(), "backup", "case", true, default));
        Assert.IsType<NotFoundResult>(await controller.DeleteWithdrawnSnapshot(Guid.NewGuid().ToString(), Guid.NewGuid(), "case", true, true, default));
        Assert.IsType<ForbidResult>(await controller.MarkFulfilled(Guid.NewGuid().ToString(), "test", true, default));
        Assert.Single(db.AuditLogs);
    }

    [Fact]
    public void ReviewAndCompletionRequireAdminPolicyAndCsrf()
    {
        foreach (var name in new[] { nameof(ErasureRequestsController.MarkReviewed), nameof(ErasureRequestsController.MarkFulfilled), nameof(ErasureRequestsController.RecordFollowUp), nameof(ErasureRequestsController.DeleteWithdrawnSnapshot) })
        {
            var method = typeof(ErasureRequestsController).GetMethod(name)!;
            Assert.Equal(AuthorizationPolicies.AdminOnly, method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
            Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
        }
        Assert.NotNull(typeof(ErasureRequestsController).GetMethod(nameof(ErasureRequestsController.Submit))!.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }

    [Fact]
    public async Task AdminCanRecordFollowUpButCannotDoSoForOtherRequestsOrWithoutConfirmation()
    {
        var clock = new Clock(); await using var db = Database(clock);
        var admin = new ApplicationUser { Id = Guid.NewGuid(), IsActive = true };
        var user = new ApplicationUser { Id = Guid.NewGuid(), IsActive = true };
        var role = new ApplicationRole { Id = Guid.NewGuid(), Name = "admin", NormalizedName = "ADMIN" };
        db.Users.AddRange(admin, user); db.Roles.Add(role);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = admin.Id, RoleId = role.Id });
        var requestId = Guid.NewGuid();
        db.AuditLogs.Add(new HireGameDev.Domain.Entities.AuditLog { ActorUserId = user.Id,
            ActorType = HireGameDev.Domain.Enums.AuditActorType.User, EntityType = "erasure_request",
            EntityId = requestId.ToString(), Action = "account.erasure_requested", CreatedAt = clock.UtcNow });
        await db.SaveChangesAsync();
        var controller = Controller(db, clock, admin.Id, "Development");
        var initial = Assert.IsType<ErasureDetailsPage>(Assert.IsType<ViewResult>(await controller.Details(requestId.ToString(), default)).Model);
        Assert.False(initial.Reviewed); Assert.False(initial.Fulfilled);
        var reviewed = Assert.IsType<RedirectToActionResult>(await controller.MarkReviewed(requestId.ToString(), "case 1", default));
        Assert.Equal(nameof(ErasureRequestsController.Details), reviewed.ActionName);
        var afterReview = Assert.IsType<ErasureDetailsPage>(Assert.IsType<ViewResult>(await controller.Details(requestId.ToString(), default)).Model);
        Assert.True(afterReview.Reviewed); Assert.False(afterReview.Fulfilled);
        Assert.IsType<BadRequestResult>(await controller.RecordFollowUp(requestId.ToString(), "backup", "case 1", false, default));
        Assert.IsType<NotFoundResult>(await controller.RecordFollowUp(Guid.NewGuid().ToString(), "backup", "case 1", true, default));
        Assert.IsType<RedirectToActionResult>(await controller.RecordFollowUp(requestId.ToString(), "backup", "case 1", true, default));
        Assert.Contains(db.AuditLogs, a => a.Action == "account.erasure_backup_followup_recorded" && a.ActorUserId == admin.Id);
        var nonAdmin = Controller(db, clock, user.Id, "Development");
        Assert.IsType<ForbidResult>(await nonAdmin.Details(requestId.ToString(), default));
        Assert.IsType<ForbidResult>(await nonAdmin.RecordFollowUp(requestId.ToString(), "communication", "case 1", true, default));
    }

    private static AppDbContext Database(IClock clock) => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, clock);
    private static ErasureRequestsController Controller(AppDbContext db, IClock clock, Guid actor, string environment)
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, actor.ToString()) }, "test")) };
        return new ErasureRequestsController(db, clock, new TestEnvironment { EnvironmentName = environment }, new LandingPortal())
            { ControllerContext = new ControllerContext { HttpContext = context } };
    }
    private sealed class LandingPortal : IPortalNavigator
    {
        public PortalDeploymentMode DeploymentMode => default;
        public PortalSite ResolvePortal(HttpContext context) => PortalSite.Landing;
        public bool IsSubdomainRoutingActive(HttpContext context) => false;
        public bool IsPortalServedByThisDeployment(PortalSite site) => true;
        public string GetPortalBaseUrl(PortalSite site, HttpContext context) => "";
        public string BuildPortalUrl(PortalSite site, HttpContext context, string pathAndQuery = "/") => pathAndQuery;
        public bool IsSafeReturnUrl(string? returnUrl, HttpContext context) => false;
        public string? ResolveSharedCookieDomain(HttpContext context) => null;
        public bool TryBuildWwwCanonicalRedirect(HttpContext context, out string redirectUrl) { redirectUrl = ""; return false; }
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
