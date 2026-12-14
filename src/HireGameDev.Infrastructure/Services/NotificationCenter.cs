using System.Data.Common;
using HireGameDev.Application.Abstractions;
using HireGameDev.Application.Common;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace HireGameDev.Infrastructure.Services;

// Never expose stored content or arbitrary URLs. Current access is re-evaluated on each read.
internal sealed class NotificationCenter(AppDbContext db) : INotificationCenter
{
    private const string Visible = """
        FROM user_notifications n JOIN users u ON u.id = n.recipient_user_id
        WHERE n.recipient_user_id = @actor AND u.is_active AND u.deleted_at IS NULL
          AND (
            (n.kind = 'invitation_received' AND u.account_type = 'candidate' AND EXISTS (
              SELECT 1 FROM candidate_job_invitations i JOIN candidate_profiles c ON c.id = i.candidate_id
              JOIN studio_profiles s ON s.id = i.studio_id
              WHERE i.id = n.subject_id AND c.user_id = @actor AND c.deleted_at IS NULL AND s.deleted_at IS NULL AND s.suspended_at IS NULL AND s.verification_status = 'verified'
                AND NOT EXISTS (SELECT 1 FROM candidate_studio_blocks b WHERE b.candidate_id = c.id AND b.studio_id = s.id)))
            OR (n.kind = 'application_status_changed' AND u.account_type = 'candidate' AND EXISTS (
              SELECT 1 FROM applications a JOIN candidate_profiles c ON c.id = a.candidate_id
              WHERE a.id = n.subject_id AND c.user_id = @actor AND c.deleted_at IS NULL))
            OR (n.kind IN ('invitation_responded','application_received') AND u.account_type = 'studio' AND EXISTS (
              SELECT 1 FROM studio_profiles s JOIN studio_members m ON m.studio_id = s.id
              WHERE s.id = n.studio_id AND m.user_id = @actor AND (m.member_role IN ('owner','recruiter') OR (n.kind = 'application_received' AND m.member_role = 'viewer')) AND s.deleted_at IS NULL AND s.suspended_at IS NULL AND s.verification_status = 'verified')
              AND ((n.kind = 'invitation_responded' AND EXISTS (
                SELECT 1 FROM candidate_job_invitations i JOIN candidate_profiles c ON c.id = i.candidate_id JOIN users cu ON cu.id = c.user_id
                WHERE i.id = n.subject_id AND i.studio_id = n.studio_id AND c.deleted_at IS NULL AND c.is_discoverable AND c.completeness >= @threshold AND c.availability <> 'not_looking' AND cu.is_active AND cu.deleted_at IS NULL AND cu.account_type = 'candidate'
                  AND NOT EXISTS (SELECT 1 FROM candidate_studio_blocks b JOIN studio_members bm ON bm.studio_id = b.studio_id WHERE b.candidate_id = c.id AND bm.user_id = @actor)))
               OR (n.kind = 'application_received' AND EXISTS (
                SELECT 1 FROM applications a JOIN jobs j ON j.id = a.job_id JOIN candidate_profiles c ON c.id = a.candidate_id JOIN users cu ON cu.id = c.user_id
                WHERE a.id = n.subject_id AND j.studio_id = n.studio_id AND a.status <> 'withdrawn' AND a.snapshot_purged_at IS NULL AND c.deleted_at IS NULL AND cu.is_active AND cu.deleted_at IS NULL AND cu.account_type = 'candidate'
                  AND NOT EXISTS (SELECT 1 FROM candidate_studio_blocks b JOIN studio_members bm ON bm.studio_id = b.studio_id WHERE b.candidate_id = c.id AND bm.user_id = @actor)))))
          )
        """;

    public async Task<Result<NotificationPage>> ListAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        if (actor == Guid.Empty) return Result.Failure<NotificationPage>(Error.Forbidden("Notifications.Forbidden", "Account unavailable."));
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened) await connection.OpenAsync(cancellationToken);
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT n.id, n.kind, n.subject_id, n.studio_id, (SELECT i.candidate_id FROM candidate_job_invitations i WHERE i.id = n.subject_id AND n.kind = 'invitation_responded'), n.created_at, n.read_at, (SELECT count(*) " + Visible + " AND n.read_at IS NULL) " + Visible + " ORDER BY n.created_at DESC, n.id DESC LIMIT 100";
            AddActor(command, actor);
            var threshold = command.CreateParameter(); threshold.ParameterName = "threshold"; threshold.Value = CandidateProfileRules.DiscoverableCompletenessThreshold; command.Parameters.Add(threshold);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var items = new List<NotificationItem>(); var unread = 0;
            while (await reader.ReadAsync(cancellationToken))
            {
                unread = checked((int)reader.GetInt64(7));
                items.Add(new NotificationItem(reader.GetInt64(0), reader.GetString(1), reader.GetGuid(2), reader.IsDBNull(3) ? null : reader.GetGuid(3), reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetFieldValue<DateTimeOffset>(5), !reader.IsDBNull(6)));
            }
            return Result.Success(new NotificationPage(items, unread));
        }
        finally { if (opened) await connection.CloseAsync(); }
    }
    public async Task<Result> MarkReadAsync(Guid actor, long id, CancellationToken cancellationToken = default)
    {
        if (actor == Guid.Empty || id <= 0) return Result.Failure(Error.Forbidden("Notifications.Forbidden", "Account unavailable."));
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE user_notifications SET read_at = COALESCE(read_at, now()) WHERE recipient_user_id = {actor} AND id = {id}", cancellationToken);
        return Result.Success();
    }
    public async Task<Result> MarkAllReadAsync(Guid actor, CancellationToken cancellationToken = default)
    {
        if (actor == Guid.Empty) return Result.Failure(Error.Forbidden("Notifications.Forbidden", "Account unavailable."));
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE user_notifications SET read_at = now() WHERE recipient_user_id = {actor} AND read_at IS NULL", cancellationToken);
        return Result.Success();
    }
    private static void AddActor(DbCommand command, Guid actor) { var parameter = command.CreateParameter(); parameter.ParameterName = "actor"; parameter.Value = actor; command.Parameters.Add(parameter); }
}
