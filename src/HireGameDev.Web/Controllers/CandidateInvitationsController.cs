using System.Security.Claims;
using HireGameDev.Application.Abstractions.Discovery;
using HireGameDev.Domain.Rules;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Models.Applications;
using HireGameDev.Web.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HireGameDev.Web.Controllers;

[Authorize(Policy = AuthorizationPolicies.CandidateOnly)]
[Route("candidate/invitations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CandidateInvitationsController(IWebHostEnvironment environment, ICandidateInvitationService invitations) : Controller
{
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private void Private() { Response.Headers.CacheControl = "private, no-store"; Response.Headers.Vary = "Cookie"; Response.Headers["Referrer-Policy"] = "no-referrer"; Response.Headers["X-Robots-Tag"] = "noindex, nofollow"; }
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Private(); if (!ApplicationFeature.Enabled(environment)) return NotFound();
        if (Actor == Guid.Empty) return Forbid();
        var result = await invitations.GetInboxAsync(Actor, ct);
        return result.IsSuccess ? View(result.Value) : Forbid();
    }
    [HttpPost("{id:guid}/respond"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> Respond(Guid id, CandidateInvitationStatus response, CancellationToken ct)
    {
        Private(); if (!ApplicationFeature.Enabled(environment)) return NotFound();
        if (Actor == Guid.Empty) return Forbid();
        var result = await invitations.RespondAsync(Actor, id, response, ct);
        TempData["InvitationMessage"] = result.IsSuccess ? (response == CandidateInvitationStatus.Interested ? "Interest recorded. Apply separately if you want to be considered." : "Invitation declined.") : "Couldn’t update the invitation. It may no longer be available.";
        return RedirectToAction(nameof(Index));
    }
}
