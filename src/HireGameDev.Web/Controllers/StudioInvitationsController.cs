using System.Security.Claims;
using HireGameDev.Application.Abstractions.Discovery;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Models.Applications;
using HireGameDev.Web.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HireGameDev.Web.Controllers;

[Authorize(Policy = AuthorizationPolicies.StudioMember)]
[EnableRateLimiting(RateLimitPolicies.CandidateDiscoveryRead)]
[Route("studio/candidate-invitations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StudioInvitationsController(IWebHostEnvironment environment, ICandidateInvitationService invitations, IStudioCandidateDiscoveryService discovery) : Controller
{
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private void Private() { Response.Headers.CacheControl = "private, no-store"; Response.Headers.Vary = "Cookie"; Response.Headers["Referrer-Policy"] = "no-referrer"; Response.Headers["X-Robots-Tag"] = "noindex, nofollow"; }
    [HttpGet("{candidateId:guid}")]
    public async Task<IActionResult> Index(Guid studioId, Guid candidateId, CancellationToken ct)
    {
        Private(); if (!ApplicationFeature.Enabled(environment)) return NotFound();
        if (Actor == Guid.Empty) return Forbid();
        var candidate = await discovery.GetAsync(Actor, studioId, candidateId, ct);
        var jobs = await invitations.GetEligibleJobsAsync(Actor, studioId, candidateId, ct);
        var history = await invitations.GetStudioHistoryAsync(Actor, studioId, candidateId, ct);
        if (candidate.IsFailure || jobs.IsFailure || history.IsFailure) return NotFound();
        return View(new StudioInvitationsPage(studioId, candidate.Value, jobs.Value, history.Value));
    }
    [HttpPost("{candidateId:guid}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(Guid studioId, Guid candidateId, Guid jobId, CancellationToken ct)
    {
        Private(); if (!ApplicationFeature.Enabled(environment)) return NotFound();
        if (Actor == Guid.Empty) return Forbid();
        var result = await invitations.SendAsync(Actor, studioId, candidateId, jobId, ct);
        TempData["InvitationMessage"] = result.IsSuccess ? "Invitation sent. The candidate can respond in their inbox." : result.Error.Type == HireGameDev.Application.Common.ErrorType.RateLimited ? result.Error.Message : "Couldn’t send the invitation. The candidate or job may no longer be available, or an invitation already exists.";
        return RedirectToAction(nameof(Index), new { studioId, candidateId });
    }
}
public sealed record StudioInvitationsPage(Guid StudioId, CandidateDiscoveryDetail Candidate, IReadOnlyList<InvitationJobOption> Jobs, IReadOnlyList<StudioInvitationItem> History);
