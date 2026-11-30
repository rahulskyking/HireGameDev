using System.Data;
using HireGameDev.Application.Abstractions;
using HireGameDev.Application.Abstractions.Applications;
using HireGameDev.Application.Common;
using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Constants;
using HireGameDev.Domain.Enums;
using HireGameDev.Domain.Rules;
using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace HireGameDev.Infrastructure.Services;

// Development-only, disposable data. No legal holds, backup deletion or account erasure.
// Never register for production until privacy, legal and operational review is complete.
internal sealed class WithdrawnApplicationSnapshotDeletionService(AppDbContext db, IClock clock) : IWithdrawnApplicationSnapshotDeletionService
{
    public Task<Result<bool>> DeleteAsync(Guid actorUserId, Guid applicationId, CancellationToken cancellationToken = default) =>
        DeleteCoreAsync(actorUserId, null, null, applicationId, null, cancellationToken);

    public async Task<Result<bool>> DeleteForRequestAsync(Guid adminUserId, Guid requestId, Guid applicationId, string reason, CancellationToken cancellationToken = default)
    {
        reason = reason?.Trim() ?? "";
        if (adminUserId == Guid.Empty || requestId == Guid.Empty || applicationId == Guid.Empty || reason.Length is 0 or > 500)
            return Failure(Unavailable());
        if (!db.Database.IsNpgsql() || db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            return Failure(Error.Conflict("Applications.UnitOfWorkBusy", "This operation requires PostgreSQL and a clean unit of work."));
        // Lookup is repeated after locking inside the transaction; never trust an application ID supplied by the operator.
        var key = requestId.ToString();
        var owner = await db.AuditLogs.AsNoTracking().Where(a => a.EntityType == "erasure_request" && a.EntityId == key &&
            a.ActorType == AuditActorType.User && (a.Action == "account.erasure_requested" || a.Action == "data.erasure_requested"))
            .Select(a => a.ActorUserId).SingleOrDefaultAsync(cancellationToken);
        if (!owner.HasValue) return Failure(Unavailable());
        return await DeleteCoreAsync(owner.Value, adminUserId, requestId, applicationId, reason, cancellationToken);
    }

    private async Task<Result<bool>> DeleteCoreAsync(Guid actorUserId, Guid? adminUserId, Guid? requestId, Guid applicationId, string? reason, CancellationToken cancellationToken)
    {
        if (!db.Database.IsNpgsql()) return Failure(Error.Failure("Applications.PostgresRequired", "This operation requires PostgreSQL."));
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            return Failure(Error.Conflict("Applications.UnitOfWorkBusy", "This operation requires a clean unit of work."));
        if (actorUserId == Guid.Empty || applicationId == Guid.Empty) return Failure(Unavailable());
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            if (adminUserId.HasValue)
            {
                if (!await LockAsync("SELECT id FROM users WHERE id = @id FOR SHARE", adminUserId.Value, cancellationToken))
                    return await AbortAsync(tx, Unavailable(), cancellationToken);
                var isAdmin = await (from user in db.Users.AsNoTracking()
                    join membership in db.UserRoles.AsNoTracking() on user.Id equals membership.UserId
                    join role in db.Roles.AsNoTracking() on membership.RoleId equals role.Id
                    where user.Id == adminUserId && user.IsActive && user.DeletedAt == null && role.NormalizedName == HireGameDevRoleNames.Admin.ToUpperInvariant()
                    select user.Id).AnyAsync(cancellationToken);
                var key = requestId!.Value.ToString();
                var validRequest = await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
                    a.ActorType == AuditActorType.User && a.ActorUserId == actorUserId &&
                    (a.Action == "account.erasure_requested" || a.Action == "data.erasure_requested"), cancellationToken);
                var reviewed = await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
                    a.ActorType == AuditActorType.Admin && a.Action == "account.erasure_request_reviewed", cancellationToken);
                var completed = await db.AuditLogs.AsNoTracking().AnyAsync(a => a.EntityType == "erasure_request" && a.EntityId == key &&
                    a.ActorType == AuditActorType.Admin && a.Action == "account.erasure_request_fulfilled", cancellationToken);
                if (!isAdmin || !validRequest || !reviewed || completed) return await AbortAsync(tx, Unavailable(), cancellationToken);
            }
            // Follow withdrawal's order; retention also locks job before application.
            if (!await LockAsync("SELECT id FROM users WHERE id = @id FOR SHARE", actorUserId, cancellationToken) ||
                !await LockAsync("SELECT id FROM candidate_profiles WHERE user_id = @id FOR UPDATE", actorUserId, cancellationToken))
                return await AbortAsync(tx, Unavailable(), cancellationToken);
            db.ChangeTracker.Clear();
            var candidateId = await (from candidate in db.CandidateProfiles.AsNoTracking()
                join user in db.Users.AsNoTracking() on candidate.UserId equals user.Id
                where user.Id == actorUserId && user.IsActive && user.DeletedAt == null && user.AccountType == AccountType.Candidate && candidate.DeletedAt == null
                select (Guid?)candidate.Id).SingleOrDefaultAsync(cancellationToken);
            if (!candidateId.HasValue) return await AbortAsync(tx, Unavailable(), cancellationToken);
            var jobId = await db.Applications.AsNoTracking().Where(a => a.Id == applicationId && a.CandidateId == candidateId.Value)
                .Select(a => (Guid?)a.JobId).SingleOrDefaultAsync(cancellationToken);
            if (!jobId.HasValue || !await LockAsync("SELECT id FROM jobs WHERE id = @id FOR UPDATE", jobId.Value, cancellationToken) ||
                !await LockAsync("SELECT id FROM applications WHERE id = @id FOR UPDATE", applicationId, cancellationToken))
                return await AbortAsync(tx, Unavailable(), cancellationToken);
            db.ChangeTracker.Clear();
            var app = await db.Applications.SingleOrDefaultAsync(a => a.Id == applicationId && a.CandidateId == candidateId.Value && a.JobId == jobId.Value, cancellationToken);
            if (app is null || app.Status != ApplicationStatus.Withdrawn) return await AbortAsync(tx, Unavailable(), cancellationToken);
            var now = clock.UtcNow.ToUniversalTime();
            var history = await db.ApplicationStatusHistory.AsNoTracking().Where(h => h.ApplicationId == applicationId)
                .OrderBy(h => h.OccurredAt).ThenBy(h => h.Id)
                .Select(h => new { h.PreviousStatus, h.NewStatus, h.OccurredAt }).ToListAsync(cancellationToken);
            var valid = history.Count > 0 && history[0].PreviousStatus is null &&
                history[0].NewStatus == ApplicationStatus.Submitted && history[0].OccurredAt == app.SubmittedAt;
            for (var i = 1; valid && i < history.Count; i++)
            {
                var previous = history[i - 1]; var current = history[i];
                valid = current.OccurredAt > previous.OccurredAt && current.PreviousStatus == previous.NewStatus &&
                    (current.NewStatus == ApplicationStatus.Withdrawn
                        ? ApplicationLifecycleRules.CanCandidateWithdraw(previous.NewStatus)
                        : ApplicationLifecycleRules.CanStudioTransition(previous.NewStatus, current.NewStatus));
            }
            if (!valid || history[^1].NewStatus != ApplicationStatus.Withdrawn || history[^1].OccurredAt > now || app.SubmittedAt > now)
                return await AbortAsync(tx, Inconsistent(), cancellationToken);
            var snapshot = await db.ApplicationSnapshots.AsNoTracking().Where(s => s.ApplicationId == applicationId)
                .Select(s => new { s.ConsentVersion, s.ConsentedAt }).SingleOrDefaultAsync(cancellationToken);
            if (snapshot is null && app.SnapshotPurgedAt.HasValue)
            {
                if (app.SnapshotPurgedAt > now) return await AbortAsync(tx, Inconsistent(), cancellationToken);
                await tx.RollbackAsync(cancellationToken); db.ChangeTracker.Clear();
                return Result.Success(false);
            }
            if (snapshot is null || app.SnapshotPurgedAt.HasValue || string.IsNullOrWhiteSpace(app.ConsentVersion) ||
                app.ConsentedAt is null || app.ConsentedAt > now || app.ConsentVersion != snapshot.ConsentVersion || app.ConsentedAt != snapshot.ConsentedAt)
                return await AbortAsync(tx, Inconsistent(), cancellationToken);
            var deleted = await db.ApplicationSnapshots.Where(s => s.ApplicationId == applicationId).ExecuteDeleteAsync(cancellationToken);
            if (deleted != 1) return await AbortAsync(tx, Inconsistent(), cancellationToken);
            app.SnapshotPurgedAt = now;
            db.AuditLogs.Add(new AuditLog { ActorUserId = adminUserId ?? actorUserId,
                ActorType = adminUserId.HasValue ? AuditActorType.Admin : AuditActorType.User,
                Action = adminUserId.HasValue ? "application.snapshot_deleted_by_admin" : "application.snapshot_deleted_by_candidate",
                EntityType = "application", EntityId = applicationId.ToString(), Reason = reason,
                AfterData = requestId.HasValue ? System.Text.Json.JsonSerializer.Serialize(new { requestId }) : null, CreatedAt = now });
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return Result.Success(true);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
        { return await AbortAsync(tx, Conflict(), CancellationToken.None); }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
        { return await AbortAsync(tx, Conflict(), CancellationToken.None); }
        catch { await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); throw; }
    }

    private async Task<bool> LockAsync(string sql, Guid id, CancellationToken ct)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction(); command.CommandText = sql;
        var parameter = command.CreateParameter(); parameter.ParameterName = "id"; parameter.Value = id; command.Parameters.Add(parameter);
        return await command.ExecuteScalarAsync(ct) is not null;
    }
    private async Task<Result<bool>> AbortAsync(IDbContextTransaction tx, Error error, CancellationToken ct)
    { await tx.RollbackAsync(ct); db.ChangeTracker.Clear(); return Failure(error); }
    private static Result<bool> Failure(Error error) => Result.Failure<bool>(error);
    private static Error Unavailable() => Error.NotFound("Applications.Unavailable", "This application is unavailable.");
    private static Error Inconsistent() => Error.Conflict("Applications.Inconsistent", "Snapshot deletion could not be completed.");
    private static Error Conflict() => Error.Conflict("Applications.ConcurrentChange", "The application changed. Please retry.");
}
