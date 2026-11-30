using System.Security.Claims;
using HireGameDev.Application.Abstractions;
using HireGameDev.Application.Abstractions.Applications;
using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Constants;
using HireGameDev.Domain.Enums;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Web.Authorization;
using HireGameDev.Web.Portals;
using HireGameDev.Web.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace HireGameDev.Web.Controllers;

// Development-only intake: recording a request never deletes or disables an account.
[Authorize]
[Route("account/erasure-request")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ErasureRequestsController(AppDbContext db, IClock clock, IWebHostEnvironment environment, IPortalNavigator portals, IWithdrawnApplicationSnapshotDeletionService? snapshotDeletion = null) : Controller
{
    private Guid Actor => Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    private void Private() { Response.Headers.CacheControl = "private, no-store"; Response.Headers["Referrer-Policy"] = "no-referrer"; Response.Headers["X-Robots-Tag"] = "noindex, nofollow"; }
    private Task<bool> IsActiveAdmin(CancellationToken ct) => (from u in db.Users.AsNoTracking()
        join ur in db.UserRoles.AsNoTracking() on u.Id equals ur.UserId
        join role in db.Roles.AsNoTracking() on ur.RoleId equals role.Id
        where u.Id == Actor && u.IsActive && u.DeletedAt == null && role.NormalizedName == HireGameDevRoleNames.Admin.ToUpperInvariant()
        select u.Id).AnyAsync(ct);

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment()) return NotFound();
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == Actor && u.IsActive && u.DeletedAt == null, ct)) return Forbid();
        var requests = await db.AuditLogs.AsNoTracking()
            .Where(a => a.ActorUserId == Actor && a.ActorType == AuditActorType.User &&
                a.EntityType == "erasure_request" && (a.Action == "account.erasure_requested" || a.Action == "data.erasure_requested"))
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Select(a => new ErasureRequestStatus(a.CreatedAt, a.Action == "data.erasure_requested" ? "Data deletion" : "Account deletion",
                db.AuditLogs.Any(r => r.EntityType == "erasure_request" && r.EntityId == a.EntityId &&
                    r.Action == "account.erasure_request_reviewed" && r.ActorType == AuditActorType.Admin),
                db.AuditLogs.Any(r => r.EntityType == "erasure_request" && r.EntityId == a.EntityId &&
                    r.Action == "account.erasure_request_fulfilled" && r.ActorType == AuditActorType.Admin)))
            .Take(10).ToListAsync(ct);
        return View(requests);
    }

    [HttpPost(""), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> Submit(bool confirmed, string? scope, CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment()) return NotFound();
        if (!ModelState.IsValid || !confirmed || scope is not ("account" or "data")) return BadRequest();
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == Actor && u.IsActive && u.DeletedAt == null, ct)) return Forbid();
        db.AuditLogs.Add(new AuditLog { ActorUserId = Actor, ActorType = AuditActorType.User,
            Action = scope == "account" ? "account.erasure_requested" : "data.erasure_requested", EntityType = "erasure_request", EntityId = Guid.NewGuid().ToString(), CreatedAt = clock.UtcNow });
        await db.SaveChangesAsync(ct);
        return View("Submitted");
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpGet("review")]
    public async Task<IActionResult> Review(string? status, CancellationToken ct, int page = 1)
    {
        Private(); if (!environment.IsDevelopment() || portals.ResolvePortal(HttpContext) != PortalSite.Landing) return NotFound();
        if (!await IsActiveAdmin(ct)) return Forbid();
        status ??= "unreviewed";
        if (status is not ("unreviewed" or "reviewed" or "fulfilled")) return BadRequest();
        var query = from request in db.AuditLogs.AsNoTracking()
            join user in db.Users.AsNoTracking() on request.ActorUserId equals (Guid?)user.Id
            where (request.Action == "account.erasure_requested" || request.Action == "data.erasure_requested") && request.EntityType == "erasure_request" && request.ActorType == AuditActorType.User
            let reviewed = db.AuditLogs.Any(review => review.EntityType == "erasure_request" && review.EntityId == request.EntityId &&
                review.Action == "account.erasure_request_reviewed" && review.ActorType == AuditActorType.Admin)
            let fulfilled = db.AuditLogs.Any(done => done.EntityType == "erasure_request" && done.EntityId == request.EntityId &&
                done.Action == "account.erasure_request_fulfilled" && done.ActorType == AuditActorType.Admin)
            where status == "fulfilled" ? fulfilled : status == "reviewed" ? reviewed && !fulfilled : !reviewed && !fulfilled
            orderby request.CreatedAt, request.Id
            select new ErasureRequestRow(request.EntityId, user.Id, user.Email, request.CreatedAt,
                request.Action == "data.erasure_requested" ? "Data deletion" : "Account deletion", reviewed, fulfilled);
        var count = await query.CountAsync(ct);
        const int pageSize = 100;
        var pages = Math.Max(1, (int)Math.Ceiling(count / (double)pageSize));
        page = Math.Clamp(page, 1, pages);
        var requests = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return View(new ErasureReviewPage(status, requests, page, pages));
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpGet("details/{requestId}")]
    public async Task<IActionResult> Details(string requestId, CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment() || portals.ResolvePortal(HttpContext) != PortalSite.Landing) return NotFound();
        if (!await IsActiveAdmin(ct)) return Forbid();
        if (!Guid.TryParse(requestId, out var id) || id == Guid.Empty) return NotFound();
        var key = id.ToString();
        var request = await db.AuditLogs.AsNoTracking().Where(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.ActorType == AuditActorType.User && (a.Action == "account.erasure_requested" || a.Action == "data.erasure_requested"))
            .Select(a => new { a.ActorUserId, a.Action, a.CreatedAt }).FirstOrDefaultAsync(ct);
        if (request?.ActorUserId is not Guid userId) return NotFound();
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Email, u.IsActive, u.DeletedAt }).SingleOrDefaultAsync(ct);
        if (user is null) return NotFound();
        var candidate = await db.CandidateProfiles.AsNoTracking().Where(c => c.UserId == userId)
            .Select(c => new { c.Id, HasPhoto = c.PhotoPath != null }).SingleOrDefaultAsync(ct);
        var candidateId = candidate?.Id;
        var candidateKey = candidateId.GetValueOrDefault();
        var applications = db.Applications.AsNoTracking().Where(a => candidateKey != Guid.Empty && a.CandidateId == candidateKey);
        var snapshots = await (from snapshot in db.ApplicationSnapshots.AsNoTracking()
            join app in applications on snapshot.ApplicationId equals app.Id select snapshot.ApplicationId).CountAsync(ct);
        var events = await db.AuditLogs.AsNoTracking().Where(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.ActorType == AuditActorType.Admin && (a.Action == "account.erasure_backup_followup_recorded" ||
            a.Action == "account.erasure_communication_recorded"))
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Select(a => new ErasureFollowUp(a.Action, a.CreatedAt, a.Reason)).Take(50).ToListAsync(ct);
        var reviewed = await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.ActorType == AuditActorType.Admin && a.Action == "account.erasure_request_reviewed", ct);
        var fulfilled = await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.ActorType == AuditActorType.Admin && a.Action == "account.erasure_request_fulfilled", ct);
        var model = new ErasureDetailsPage(key, userId, user.Email, user.IsActive, user.DeletedAt != null, reviewed, fulfilled,
            request.Action == "data.erasure_requested" ? "Data deletion" : "Account deletion", request.CreatedAt,
            candidateId.HasValue, candidate?.HasPhoto ?? false, await applications.CountAsync(ct), snapshots,
            await db.StudioProfiles.AsNoTracking().CountAsync(s => s.OwnerUserId == userId, ct),
            await db.StudioMembers.AsNoTracking().CountAsync(m => m.UserId == userId, ct),
            await db.Jobs.AsNoTracking().CountAsync(j => j.PostedByUserId == userId, ct),
            await db.ConsentRecords.AsNoTracking().CountAsync(c => c.UserId == userId, ct),
            await db.ResumeParseLogs.AsNoTracking().CountAsync(r => r.UserId == userId, ct), events,
            await applications.Where(a => a.Status == ApplicationStatus.Withdrawn).OrderBy(a => a.SubmittedAt).ThenBy(a => a.Id)
                .Select(a => new ErasureApplication(a.Id, a.SnapshotPurgedAt != null)).Take(50).ToListAsync(ct));
        return View(model);
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpPost("delete-withdrawn-snapshot"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> DeleteWithdrawnSnapshot(string? requestId, Guid applicationId, string? reason,
        bool confirmed, bool noHold, CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment() || portals.ResolvePortal(HttpContext) != PortalSite.Landing) return NotFound();
        if (!await IsActiveAdmin(ct)) return Forbid();
        reason = reason?.Trim();
        if (!ModelState.IsValid || !confirmed || !noHold || !Guid.TryParse(requestId, out var id) || id == Guid.Empty ||
            applicationId == Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return BadRequest();
        if (snapshotDeletion is null) return NotFound();
        var result = await snapshotDeletion.DeleteForRequestAsync(Actor, id, applicationId, reason, ct);
        TempData["SnapshotDeletionMessage"] = result.IsSuccess
            ? (result.Value ? "The withdrawn application snapshot was deleted. Other account data and backups remain." : "The snapshot was already deleted. Other account data and backups remain.")
            : "Snapshot deletion was not performed. Check the request, application state and case record before retrying.";
        return RedirectToAction(nameof(Details), new { requestId = id.ToString() });
    }

    // The case record, not audit reasons, holds any sensitive details and operational deadlines.
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpPost("follow-up"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> RecordFollowUp(string? requestId, string? kind, string? reason, bool confirmed, CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment() || portals.ResolvePortal(HttpContext) != PortalSite.Landing) return NotFound();
        if (!await IsActiveAdmin(ct)) return Forbid();
        reason = reason?.Trim();
        if (!ModelState.IsValid || !confirmed || !Guid.TryParse(requestId, out var id) || id == Guid.Empty ||
            kind is not ("backup" or "communication") || string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return BadRequest();
        var key = id.ToString();
        if (!await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.ActorType == AuditActorType.User && (a.Action == "account.erasure_requested" || a.Action == "data.erasure_requested"), ct)) return NotFound();
        db.AuditLogs.Add(new AuditLog { ActorUserId = Actor, ActorType = AuditActorType.Admin, EntityType = "erasure_request", EntityId = key,
            Action = kind == "backup" ? "account.erasure_backup_followup_recorded" : "account.erasure_communication_recorded",
            Reason = reason, CreatedAt = clock.UtcNow });
        await db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Details), new { requestId = key });
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpGet("process")]
    public async Task<IActionResult> Process(CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment() || portals.ResolvePortal(HttpContext) != PortalSite.Landing) return NotFound();
        if (!await IsActiveAdmin(ct)) return Forbid();
        return View();
    }

    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpPost("review"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> MarkReviewed(string? requestId, string? reason, CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment() || portals.ResolvePortal(HttpContext) != PortalSite.Landing) return NotFound();
        reason = reason?.Trim();
        if (!ModelState.IsValid || !Guid.TryParse(requestId, out var id) || id == Guid.Empty || string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return BadRequest();
        if (!await IsActiveAdmin(ct)) return Forbid();
        var key = id.ToString();
        if (!await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key && (a.Action == "account.erasure_requested" || a.Action == "data.erasure_requested") && a.ActorType == AuditActorType.User, ct)) return NotFound();
        if (!await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key && a.Action == "account.erasure_request_reviewed", ct))
        {
            db.AuditLogs.Add(new AuditLog { ActorUserId = Actor, ActorType = AuditActorType.Admin, Action = "account.erasure_request_reviewed", EntityType = "erasure_request", EntityId = key, Reason = reason, CreatedAt = clock.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        return RedirectToAction(nameof(Details), new { requestId = key });
    }
    // An operator's attestation, not a deletion operation or verification of backup expiry.
    [Authorize(Policy = AuthorizationPolicies.AdminOnly)]
    [HttpPost("fulfill"), ValidateAntiForgeryToken, EnableRateLimiting(RateLimitPolicies.CandidateSettingsWrite)]
    public async Task<IActionResult> MarkFulfilled(string? requestId, string? reason, bool verified, CancellationToken ct)
    {
        Private(); if (!environment.IsDevelopment() || portals.ResolvePortal(HttpContext) != PortalSite.Landing) return NotFound();
        if (!await IsActiveAdmin(ct)) return Forbid();
        reason = reason?.Trim();
        if (!ModelState.IsValid || !verified || !Guid.TryParse(requestId, out var id) || id == Guid.Empty ||
            string.IsNullOrWhiteSpace(reason) || reason.Length > 500) return BadRequest();
        var key = id.ToString();
        if (!await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            (a.Action == "account.erasure_requested" || a.Action == "data.erasure_requested") && a.ActorType == AuditActorType.User, ct)) return NotFound();
        if (!await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.Action == "account.erasure_request_reviewed" && a.ActorType == AuditActorType.Admin, ct)) return BadRequest();
        if (!await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.Action == "account.erasure_request_fulfilled" && a.ActorType == AuditActorType.Admin, ct))
        {
            db.AuditLogs.Add(new AuditLog { ActorUserId = Actor, ActorType = AuditActorType.Admin,
                Action = "account.erasure_request_fulfilled", EntityType = "erasure_request", EntityId = key, Reason = reason, CreatedAt = clock.UtcNow });
            await db.SaveChangesAsync(ct);
        }
        return RedirectToAction(nameof(Details), new { requestId = key });
    }

}

public sealed record ErasureRequestRow(string RequestId, Guid UserId, string? Email, DateTimeOffset RequestedAt, string Scope, bool Reviewed, bool Fulfilled);
public sealed record ErasureReviewPage(string Status, IReadOnlyList<ErasureRequestRow> Requests, int Page, int TotalPages);

public sealed record ErasureRequestStatus(DateTimeOffset RequestedAt, string Scope, bool Reviewed, bool Fulfilled);

public sealed record ErasureFollowUp(string Action, DateTimeOffset At, string? Reason);
public sealed record ErasureDetailsPage(string RequestId, Guid UserId, string? Email, bool IsActive, bool IsDeleted, bool Reviewed, bool Fulfilled,
    string Scope, DateTimeOffset RequestedAt, bool HasCandidate, bool HasPhoto, int Applications, int Snapshots,
    int OwnedStudios, int StudioMemberships, int PostedJobs, int Consents, int ResumeLogs, IReadOnlyList<ErasureFollowUp> FollowUps,
    IReadOnlyList<ErasureApplication> WithdrawnApplications);
public sealed record ErasureApplication(Guid Id, bool Purged);
