using HireGameDev.Domain.Enums;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.RateLimiting;
using HireGameDev.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HireGameDev.Web.Controllers;

[Authorize(Policy = AuthorizationPolicies.CandidateOnly)]
[Route("Candidate/ExperienceSuggestions")]
public sealed class ExperienceSuggestionsController(AppDbContext db, CompanySuggestionService companies, IgdbCompanySuggestionService igdb) : Controller
{
    [HttpPost("Companies")]
    [EnableRateLimiting(RateLimitPolicies.CandidateDiscoveryRead)]
    public async Task<IActionResult> Companies([FromForm] string? query, CancellationToken cancellationToken)
    {
        query = query?.Trim();
        if (query is null || query.Length < 4 || query.Length > 80 || query.Any(char.IsControl)) return Json(Array.Empty<string>());
        var normalized = query.ToLowerInvariant();
        var local = await db.StudioProfiles.AsNoTracking()
            .Where(s => s.VerificationStatus == StudioVerificationStatus.Verified && s.DeletedAt == null && s.SuspendedAt == null && s.Name.ToLower().Contains(normalized))
            .OrderBy(s => s.Name).Select(s => s.Name).Take(10).ToArrayAsync(cancellationToken);
        var wikidataTask = companies.SearchAsync(query, cancellationToken);
        var igdbTask = igdb.SearchAsync(query, cancellationToken);
        await Task.WhenAll(wikidataTask, igdbTask);
        Response.Headers.CacheControl = "no-store";
        return Json(local.Concat(await igdbTask).Concat(await wikidataTask).Distinct(StringComparer.OrdinalIgnoreCase).Take(30));
    }
}
