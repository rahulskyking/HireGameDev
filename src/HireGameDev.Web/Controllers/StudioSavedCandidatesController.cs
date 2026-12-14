using System.Security.Claims;
using HireGameDev.Application.Abstractions.Discovery;
using HireGameDev.Application.Abstractions.Studios;
using HireGameDev.Domain.Enums;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Models.Applications;
using HireGameDev.Web.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HireGameDev.Web.Controllers;

[Authorize(Policy = AuthorizationPolicies.StudioMember)]
[EnableRateLimiting(RateLimitPolicies.CandidateDiscoveryRead)]
[Route("studio/saved-candidates")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StudioSavedCandidatesController(IWebHostEnvironment environment, IStudioSavedCandidateService saved, IStudioProfileService studios) : Controller
{
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private void Private() { Response.Headers.CacheControl = "private, no-store"; Response.Headers.Vary = "Cookie"; Response.Headers["Referrer-Policy"] = "no-referrer"; Response.Headers["X-Robots-Tag"] = "noindex, nofollow"; }

    [HttpGet("")]
    public async Task<IActionResult> Index(Guid studioId, int page = 1, CancellationToken ct = default)
    {
        Private();
        if (!ApplicationFeature.Enabled(environment)) return NotFound();
        if (Actor == Guid.Empty) return Forbid();
        var result = await saved.ListAsync(Actor, studioId, page, ct);
        if (result.IsFailure) return result.Error.Type == HireGameDev.Application.Common.ErrorType.Validation ? BadRequest() : Forbid();
        var memberships = await studios.GetUserMembershipsAsync(Actor, ct);
        var member = memberships.FirstOrDefault(m => m.StudioId == studioId);
        if (member is null) return Forbid();
        return View(new StudioSavedCandidatesPage(studioId, member.Name, member.MemberRole is StudioMemberRole.Owner or StudioMemberRole.Recruiter, result.Value));
    }

    [HttpPost("save"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Guid studioId, Guid candidateId, CancellationToken ct)
    {
        Private();
        if (!ApplicationFeature.Enabled(environment)) return NotFound();
        if (Actor == Guid.Empty) return Forbid();
        var result = await saved.SaveAsync(Actor, studioId, candidateId, ct);
        TempData["SavedCandidateMessage"] = result.IsSuccess ? "Saved to your studio’s private list." : "Couldn’t save this candidate. Your access or their availability may have changed.";
        return result.IsSuccess ? RedirectToAction("Detail", "StudioCandidates", new { studioId, candidateId }) : RedirectToAction("Index", "StudioCandidates", new { studioId });
    }

    [HttpPost("remove"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(Guid studioId, Guid candidateId, int page = 1, CancellationToken ct = default)
    {
        Private();
        if (!ApplicationFeature.Enabled(environment)) return NotFound();
        if (Actor == Guid.Empty) return Forbid();
        var result = await saved.RemoveAsync(Actor, studioId, candidateId, ct);
        TempData["SavedCandidateMessage"] = result.IsSuccess ? "Candidate removed from your saved list." : "Couldn’t update your saved list.";
        return RedirectToAction(nameof(Index), new { studioId, page = page is >= 1 and <= 100 ? page : 1 });
    }
}

public sealed record StudioSavedCandidatesPage(Guid StudioId, string StudioName, bool CanManage, StudioSavedCandidatePage Results);
