using HireGameDev.Application.Abstractions;
using HireGameDev.Application.Abstractions.Discovery;
using HireGameDev.Application.Common;
using HireGameDev.Domain.Enums;
using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HireGameDev.Infrastructure.Services;

// Saving does not grant access. All profile reads use the same live discovery predicate.
internal sealed class StudioSavedCandidateService(AppDbContext db, StudioCandidateDiscoveryService discovery, IClock clock) : IStudioSavedCandidateService
{
    private const int PageSize = 20;
    private static Error Denied() => Error.Forbidden("SavedCandidates.Forbidden", "This studio is unavailable.");
    private static Error Missing() => Error.NotFound("SavedCandidates.Unavailable", "This profile is unavailable.");

    private Task<bool> CanWriteAsync(Guid actor, Guid studioId, CancellationToken ct) =>
        (from studio in db.StudioProfiles.AsNoTracking()
         join member in db.StudioMembers.AsNoTracking() on studio.Id equals member.StudioId
         join user in db.Users.AsNoTracking() on member.UserId equals user.Id
         where actor != Guid.Empty && studioId != Guid.Empty && studio.Id == studioId && user.Id == actor &&
             user.AccountType == AccountType.Studio && user.IsActive && user.DeletedAt == null &&
             studio.DeletedAt == null && studio.SuspendedAt == null && studio.VerificationStatus == StudioVerificationStatus.Verified &&
             (member.MemberRole == StudioMemberRole.Owner || member.MemberRole == StudioMemberRole.Recruiter)
         select member.UserId).AnyAsync(ct);

    public async Task<Result<StudioSavedCandidatePage>> ListAsync(Guid actorUserId, Guid studioId, int page, CancellationToken cancellationToken = default)
    {
        if (page is < 1 or > 100) return Result.Failure<StudioSavedCandidatePage>(Error.Validation("SavedCandidates.InvalidPage", "Invalid page."));
        if (!await discovery.HasAccessAsync(actorUserId, studioId, cancellationToken)) return Result.Failure<StudioSavedCandidatePage>(Denied());
        var rows = await (from saved in db.StudioSavedCandidates.AsNoTracking()
                          join candidate in discovery.Visible(actorUserId, studioId) on saved.CandidateId equals candidate.Id
                          where saved.StudioId == studioId
                          orderby saved.CreatedAt descending, saved.CandidateId
                          select new CandidateDiscoveryItem(candidate.Id, candidate.FullName, candidate.Headline, candidate.PrimaryCategory,
                              candidate.Seniority, candidate.YearsExperience, candidate.City != null ? candidate.City.Name : null,
                              candidate.Availability, candidate.OpenToRemote))
            .Skip((page - 1) * PageSize).Take(PageSize + 1).ToArrayAsync(cancellationToken);
        return Result.Success(new StudioSavedCandidatePage(rows.Take(PageSize).ToArray(), page, rows.Length > PageSize && page < 100));
    }

    public async Task<Result<bool>> IsSavedAsync(Guid actorUserId, Guid studioId, Guid candidateId, CancellationToken cancellationToken = default)
    {
        if (!await discovery.Visible(actorUserId, studioId).AnyAsync(c => c.Id == candidateId, cancellationToken))
            return Result.Failure<bool>(Missing());
        var saved = await (from item in db.StudioSavedCandidates.AsNoTracking()
                           join candidate in discovery.Visible(actorUserId, studioId) on item.CandidateId equals candidate.Id
                           where item.StudioId == studioId && candidate.Id == candidateId
                           select item.CandidateId).AnyAsync(cancellationToken);
        return Result.Success(saved);
    }

    public async Task<Result> SaveAsync(Guid actorUserId, Guid studioId, Guid candidateId, CancellationToken cancellationToken = default)
    {
        if (!await CanWriteAsync(actorUserId, studioId, cancellationToken)) return Result.Failure(Denied());
        if (!await discovery.Visible(actorUserId, studioId).AnyAsync(c => c.Id == candidateId, cancellationToken)) return Result.Failure(Missing());
        // A unique key makes retries idempotent. This reference alone never bypasses visibility checks.
        var now = clock.UtcNow.ToUniversalTime();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO studio_saved_candidates (studio_id, candidate_id, created_at) VALUES ({studioId}, {candidateId}, {now}) ON CONFLICT (studio_id, candidate_id) DO NOTHING", cancellationToken);
        return Result.Success();
    }

    public async Task<Result> RemoveAsync(Guid actorUserId, Guid studioId, Guid candidateId, CancellationToken cancellationToken = default)
    {
        if (!await CanWriteAsync(actorUserId, studioId, cancellationToken)) return Result.Failure(Denied());
        // A studio may remove an inaccessible reference without learning whether it still exists.
        await db.StudioSavedCandidates.Where(x => x.StudioId == studioId && x.CandidateId == candidateId).ExecuteDeleteAsync(cancellationToken);
        return Result.Success();
    }
}
