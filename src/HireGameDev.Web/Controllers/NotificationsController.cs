using System.Security.Claims;
using HireGameDev.Application.Abstractions;
using HireGameDev.Web.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HireGameDev.Web.Controllers;

[Authorize]
[Route("notifications")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(INotificationCenter notifications) : Controller
{
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private void Private() { Response.Headers.CacheControl = "private, no-store"; Response.Headers.Vary = "Cookie"; Response.Headers["Referrer-Policy"] = "no-referrer"; Response.Headers["X-Robots-Tag"] = "noindex, nofollow"; }

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Private(); if (Actor == Guid.Empty) return Forbid();
        var result = await notifications.ListAsync(Actor, ct);
        return result.IsSuccess ? View(result.Value) : Forbid();
    }
    [HttpGet("count")]
    public async Task<IActionResult> Count(CancellationToken ct)
    {
        Private(); if (Actor == Guid.Empty) return Forbid();
        var result = await notifications.ListAsync(Actor, ct);
        return result.IsSuccess ? Json(new { unread = result.Value.UnreadCount }) : Forbid();
    }
    [HttpPost("{id:long}/read"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> Read(long id, CancellationToken ct)
    {
        Private(); if (Actor == Guid.Empty) return Forbid();
        var result = await notifications.MarkReadAsync(Actor, id, ct);
        return result.IsSuccess ? RedirectToAction(nameof(Index)) : Forbid();
    }
    [HttpPost("read-all"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> ReadAll(CancellationToken ct)
    {
        Private(); if (Actor == Guid.Empty) return Forbid();
        var result = await notifications.MarkAllReadAsync(Actor, ct);
        return result.IsSuccess ? RedirectToAction(nameof(Index)) : Forbid();
    }
}
