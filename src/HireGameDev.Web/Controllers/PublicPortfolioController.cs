using System.Security.Claims;
using HireGameDev.Application.Abstractions.Candidates;
using HireGameDev.Application.Features.Candidates;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Portals;
using HireGameDev.Web.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HireGameDev.Web.Controllers;

public sealed class PublicPortfolioController(IPublicPortfolioService portfolios, IPortalNavigator portals) : Controller
{
    private Guid UserId => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private void PrivateResponse()
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
        Response.Headers["Cache-Control"] = "private, no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    [Authorize(Policy = AuthorizationPolicies.CandidateOnly)]
    [HttpGet("Candidate/PublicProfile")]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        PrivateResponse();
        var settings = await portfolios.GetSettingsAsync(UserId, ct);
        if (settings is null) return RedirectToAction("Onboarding", "Candidate", new { step = 1 });
        ViewData["ShareUrl"] = settings.Slug is null ? null : portals.BuildPortalUrl(PortalSite.Jobs, HttpContext, $"/p/{settings.Slug}");
        return View(settings);
    }

    [Authorize(Policy = AuthorizationPolicies.CandidateOnly)]
    [EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    [HttpPost("Candidate/PublicProfile/Fields")]
    public async Task<IActionResult> SaveFields(PublicPortfolioFields[]? fields, CancellationToken ct)
    {
        var selected = (fields ?? []).Aggregate(PublicPortfolioFields.None, (current, field) => current | field);
        var saved = ModelState.IsValid && await portfolios.SaveFieldsAsync(UserId, selected, ct);
        TempData[saved ? "StatusMessage" : "ErrorMessage"] = saved
            ? "Selection saved. If your profile is live, the changes are visible now."
            : "Select your name and valid fields before saving.";
        return RedirectToAction(nameof(Settings));
    }

    [Authorize(Policy = AuthorizationPolicies.CandidateOnly)]
    [HttpPost("Candidate/PublicProfile/Publish")]
    public async Task<IActionResult> Publish(bool published, CancellationToken ct)
    {
        var saved = await portfolios.SetPublishedAsync(UserId, published, ct);
        TempData[saved ? "StatusMessage" : "ErrorMessage"] = saved
            ? published ? "Your public profile is live." : "Your public profile is unpublished."
            : "Save your field selection before publishing.";
        return RedirectToAction(nameof(Settings));
    }

    [Authorize(Policy = AuthorizationPolicies.CandidateOnly)]
    [HttpGet("Candidate/PublicProfile/Preview")]
    public async Task<IActionResult> Preview(CancellationToken ct)
    {
        PrivateResponse();
        var page = await portfolios.GetPreviewAsync(UserId, ct);
        if (page is null) return NotFound();
        ViewData["IsPreview"] = true;
        return View("Profile", page);
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.CandidateDiscoveryRead)]
    [HttpGet("p/{slug}")]
    public async Task<IActionResult> Profile(string slug, CancellationToken ct)
    {
        PrivateResponse();
        var page = await portfolios.GetPublicAsync(slug, ct);
        if (page is null) return NotFound();
        ViewData["PublicSlug"] = slug;
        return View(page);
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.CandidateDiscoveryRead)]
    [HttpGet("p/{slug}/photo")]
    public async Task<IActionResult> Photo(string slug, CancellationToken ct)
    {
        PrivateResponse();
        var photo = await portfolios.OpenPublicPhotoAsync(slug, ct);
        return photo is null ? NotFound() : File(photo.Content, photo.ContentType);
    }
}
