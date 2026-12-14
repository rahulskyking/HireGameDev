using HireGameDev.Application.Abstractions;
using HireGameDev.Application.Abstractions.Discovery;
using HireGameDev.Application.Common;
using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;
using HireGameDev.Domain.Rules;
using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HireGameDev.Infrastructure.Services;

internal sealed class CandidateInvitationService(AppDbContext db, StudioCandidateDiscoveryService discovery, IClock clock) : ICandidateInvitationService
{
    // Abuse guardrail, not a plan entitlement. Applied per studio even when Premium is disabled.
    private const int DailyStudioSafetyLimit = 20;
    private static Error Unavailable() => Error.NotFound("Invitation.Unavailable", "This invitation or profile is unavailable.");
    private static Error Conflict() => Error.Conflict("Invitation.Conflict", "The job, candidate or invitation is no longer available.");
    private IQueryable<StudioMember> Writers(Guid actor, Guid studioId) =>
        from m in db.StudioMembers.AsNoTracking()
        join s in db.StudioProfiles.AsNoTracking() on m.StudioId equals s.Id
        join u in db.Users.AsNoTracking() on m.UserId equals u.Id
        where actor != Guid.Empty && studioId != Guid.Empty && m.UserId == actor && s.Id == studioId &&
            u.IsActive && u.DeletedAt == null && u.AccountType == AccountType.Studio && s.DeletedAt == null && s.SuspendedAt == null &&
            s.VerificationStatus == StudioVerificationStatus.Verified && (m.MemberRole == StudioMemberRole.Owner || m.MemberRole == StudioMemberRole.Recruiter)
        select m;
    private IQueryable<Job> OpenJobs(Guid studioId, DateTimeOffset now) => db.Jobs.AsNoTracking().Where(j => j.StudioId == studioId && j.Status == JobStatus.Active && j.ExpiresAt != null && j.ExpiresAt > now && j.ApplicationsCount < j.ApplicationCap);

    public async Task<Result<IReadOnlyList<InvitationJobOption>>> GetEligibleJobsAsync(Guid actor, Guid studioId, Guid candidateId, CancellationToken ct = default)
    {
        if (!await Writers(actor, studioId).AnyAsync(ct) || !await discovery.Visible(actor, studioId).AnyAsync(c => c.Id == candidateId, ct)) return Result.Failure<IReadOnlyList<InvitationJobOption>>(Unavailable());
        var now = clock.UtcNow.ToUniversalTime();
        var rows = await OpenJobs(studioId, now).Where(j => !db.Applications.Any(a => a.JobId == j.Id && a.CandidateId == candidateId) && !db.CandidateJobInvitations.Any(i => i.JobId == j.Id && i.CandidateId == candidateId))
            .OrderBy(j => j.Title).ThenBy(j => j.Id).Take(100).Select(j => new InvitationJobOption(j.Id, j.Title ?? "Job")).ToArrayAsync(ct);
        return Result.Success<IReadOnlyList<InvitationJobOption>>(rows);
    }
    public async Task<Result<IReadOnlyList<StudioInvitationItem>>> GetStudioHistoryAsync(Guid actor, Guid studioId, Guid candidateId, CancellationToken ct = default)
    {
        if (!await discovery.Visible(actor, studioId).AnyAsync(c => c.Id == candidateId, ct)) return Result.Failure<IReadOnlyList<StudioInvitationItem>>(Unavailable());
        var rows = await (from i in db.CandidateJobInvitations.AsNoTracking() join j in db.Jobs.AsNoTracking() on i.JobId equals j.Id
                          join c in discovery.Visible(actor, studioId) on i.CandidateId equals c.Id
                          where i.StudioId == studioId && c.Id == candidateId && j.StudioId == studioId
                          orderby i.CreatedAt descending
                          select new StudioInvitationItem(j.Title ?? "Job", i.Status, i.CreatedAt)).Take(100).ToArrayAsync(ct);
        return Result.Success<IReadOnlyList<StudioInvitationItem>>(rows);
    }
    public async Task<Result> SendAsync(Guid actor, Guid studioId, Guid candidateId, Guid jobId, CancellationToken ct = default)
    {
        if (!db.Database.IsNpgsql()) return Result.Failure(Error.Failure("Invitation.Provider", "Invitations require PostgreSQL."));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Same lock order as application submission; serializes the studio abuse limit and candidate block changes.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM studio_profiles WHERE id = {studioId} FOR UPDATE", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM users WHERE id = {actor} FOR SHARE", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM candidate_profiles WHERE id = {candidateId} FOR UPDATE", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM users WHERE id = (SELECT user_id FROM candidate_profiles WHERE id = {candidateId}) FOR SHARE", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM jobs WHERE id = {jobId} FOR UPDATE", ct);
        var now = clock.UtcNow.ToUniversalTime();
        if (!await Writers(actor, studioId).AnyAsync(ct) || !await discovery.Visible(actor, studioId).AnyAsync(c => c.Id == candidateId, ct) ||
            !await OpenJobs(studioId, now).AnyAsync(j => j.Id == jobId, ct) ||
            await db.Applications.AnyAsync(a => a.JobId == jobId && a.CandidateId == candidateId, ct) ||
            await db.CandidateJobInvitations.AnyAsync(i => i.JobId == jobId && i.CandidateId == candidateId, ct)) return Result.Failure(Conflict());
        if (await db.CandidateJobInvitations.CountAsync(i => i.StudioId == studioId && i.CreatedAt > now.AddHours(-24), ct) >= DailyStudioSafetyLimit)
            return Result.Failure(Error.RateLimited("Invitation.SafetyLimit", "Your studio has reached the invitation safety limit. Try again later."));
        db.CandidateJobInvitations.Add(new CandidateJobInvitation { Id = Guid.NewGuid(), StudioId = studioId, CandidateId = candidateId, JobId = jobId, SentByUserId = actor, Status = CandidateInvitationStatus.Pending, CreatedAt = now, UpdatedAt = now });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return Result.Success();
    }
    public async Task<Result<IReadOnlyList<CandidateInvitationItem>>> GetInboxAsync(Guid actor, CancellationToken ct = default)
    {
        var userValid = await db.Users.AsNoTracking().AnyAsync(u => u.Id == actor && u.AccountType == AccountType.Candidate && u.IsActive && u.DeletedAt == null, ct);
        if (!userValid) return Result.Failure<IReadOnlyList<CandidateInvitationItem>>(Unavailable());
        var now = clock.UtcNow.ToUniversalTime();
        var rows = await (from i in db.CandidateJobInvitations.AsNoTracking()
                          join c in db.CandidateProfiles.AsNoTracking() on i.CandidateId equals c.Id
                          join s in db.StudioProfiles.AsNoTracking() on i.StudioId equals s.Id
                          join j in db.Jobs.AsNoTracking() on i.JobId equals j.Id
                          where c.UserId == actor && c.DeletedAt == null && j.StudioId == s.Id && s.DeletedAt == null && s.SuspendedAt == null && s.VerificationStatus == StudioVerificationStatus.Verified &&
                              !db.CandidateStudioBlocks.Any(b => b.CandidateId == c.Id && b.StudioId == s.Id)
                          orderby i.CreatedAt descending, i.Id
                          select new CandidateInvitationItem(i.Id, s.Name, j.Title ?? "Job", j.Slug, i.Status, i.CreatedAt,
                              j.Status == JobStatus.Active && j.ExpiresAt != null && j.ExpiresAt > now && j.ApplicationsCount < j.ApplicationCap)).Take(200).ToArrayAsync(ct);
        return Result.Success<IReadOnlyList<CandidateInvitationItem>>(rows);
    }
    public async Task<Result> RespondAsync(Guid actor, Guid invitationId, CandidateInvitationStatus response, CancellationToken ct = default)
    {
        if (response is not (CandidateInvitationStatus.Interested or CandidateInvitationStatus.Declined)) return Result.Failure(Conflict());
        // Atomic conditional update prevents changing a decision or responding to another candidate's invitation.
        var now = clock.UtcNow.ToUniversalTime();
        var updated = await db.CandidateJobInvitations
            .Where(i => i.Id == invitationId && i.Status == CandidateInvitationStatus.Pending &&
                db.CandidateProfiles.Any(c => c.Id == i.CandidateId && c.UserId == actor && c.DeletedAt == null &&
                    db.Users.Any(u => u.Id == actor && u.IsActive && u.DeletedAt == null && u.AccountType == AccountType.Candidate) &&
                    !db.CandidateStudioBlocks.Any(b => b.CandidateId == c.Id && b.StudioId == i.StudioId)) &&
                db.StudioProfiles.Any(s => s.Id == i.StudioId && s.DeletedAt == null && s.SuspendedAt == null && s.VerificationStatus == StudioVerificationStatus.Verified) &&
                db.Jobs.Any(j => j.Id == i.JobId && j.StudioId == i.StudioId &&
                    (response == CandidateInvitationStatus.Declined || (j.Status == JobStatus.Active && j.ExpiresAt != null && j.ExpiresAt > now && j.ApplicationsCount < j.ApplicationCap))))
            .ExecuteUpdateAsync(setters => setters.SetProperty(i => i.Status, response).SetProperty(i => i.UpdatedAt, now), ct);
        return updated == 1 ? Result.Success() : Result.Failure(Conflict());
    }
}
