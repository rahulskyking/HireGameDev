using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace HireGameDev.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261124090000_Notifications")]
public sealed class Notifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE user_notifications (
            id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            recipient_user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE,
            studio_id uuid NULL REFERENCES studio_profiles(id) ON DELETE CASCADE,
            kind text NOT NULL CHECK (kind IN ('invitation_received','invitation_responded','application_received','application_status_changed')),
            subject_id uuid NOT NULL,
            created_at timestamptz NOT NULL DEFAULT now(),
            read_at timestamptz NULL,
            CHECK ((kind IN ('invitation_received','application_status_changed') AND studio_id IS NULL)
                OR (kind IN ('invitation_responded','application_received') AND studio_id IS NOT NULL))
        );
        CREATE INDEX ix_user_notifications_recipient_created ON user_notifications(recipient_user_id, created_at DESC, id DESC);
        CREATE INDEX ix_user_notifications_unread ON user_notifications(recipient_user_id) WHERE read_at IS NULL;
        CREATE INDEX ix_user_notifications_subject ON user_notifications(subject_id);
        CREATE FUNCTION hgd_notify_invitation() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF TG_OP = 'INSERT' THEN
            INSERT INTO user_notifications(recipient_user_id, kind, subject_id, created_at)
              SELECT c.user_id, 'invitation_received', NEW.id, NEW.created_at FROM candidate_profiles c WHERE c.id = NEW.candidate_id;
          ELSIF NEW.status IS DISTINCT FROM OLD.status AND NEW.status IN ('interested','declined') THEN
            INSERT INTO user_notifications(recipient_user_id, studio_id, kind, subject_id, created_at)
              SELECT m.user_id, NEW.studio_id, 'invitation_responded', NEW.id, NEW.updated_at
              FROM studio_members m JOIN users u ON u.id = m.user_id
              WHERE m.studio_id = NEW.studio_id AND m.member_role IN ('owner','recruiter')
                AND u.is_active AND u.deleted_at IS NULL AND u.account_type = 'studio';
          END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER hgd_invitation_notification AFTER INSERT OR UPDATE OF status ON candidate_job_invitations FOR EACH ROW EXECUTE FUNCTION hgd_notify_invitation();
        CREATE FUNCTION hgd_notify_application() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF TG_OP = 'INSERT' THEN
            INSERT INTO user_notifications(recipient_user_id, studio_id, kind, subject_id, created_at)
              SELECT m.user_id, j.studio_id, 'application_received', NEW.id, NEW.submitted_at
              FROM jobs j JOIN studio_members m ON m.studio_id = j.studio_id JOIN users u ON u.id = m.user_id
              WHERE j.id = NEW.job_id AND m.member_role IN ('owner','recruiter','viewer')
                AND u.is_active AND u.deleted_at IS NULL AND u.account_type = 'studio';
          ELSIF NEW.status IS DISTINCT FROM OLD.status AND NEW.status IN ('reviewing','shortlisted','rejected','hired') THEN
            INSERT INTO user_notifications(recipient_user_id, kind, subject_id, created_at)
              SELECT c.user_id, 'application_status_changed', NEW.id, NEW.updated_at FROM candidate_profiles c WHERE c.id = NEW.candidate_id;
          END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER hgd_application_notification AFTER INSERT OR UPDATE OF status ON applications FOR EACH ROW EXECUTE FUNCTION hgd_notify_application();
        CREATE FUNCTION hgd_cleanup_subject_notifications() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
          IF TG_TABLE_NAME = 'applications' THEN
            DELETE FROM user_notifications WHERE subject_id = OLD.id AND kind IN ('application_received','application_status_changed');
          ELSE
            DELETE FROM user_notifications WHERE subject_id = OLD.id AND kind IN ('invitation_received','invitation_responded');
          END IF;
          RETURN OLD;
        END $$;
        CREATE TRIGGER hgd_application_notification_cleanup AFTER DELETE ON applications FOR EACH ROW EXECUTE FUNCTION hgd_cleanup_subject_notifications();
        CREATE TRIGGER hgd_invitation_notification_cleanup AFTER DELETE ON candidate_job_invitations FOR EACH ROW EXECUTE FUNCTION hgd_cleanup_subject_notifications();
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TRIGGER hgd_invitation_notification_cleanup ON candidate_job_invitations;
        DROP TRIGGER hgd_application_notification_cleanup ON applications;
        DROP FUNCTION hgd_cleanup_subject_notifications();
        DROP TRIGGER hgd_application_notification ON applications;
        DROP FUNCTION hgd_notify_application();
        DROP TRIGGER hgd_invitation_notification ON candidate_job_invitations;
        DROP FUNCTION hgd_notify_invitation();
        DROP TABLE user_notifications;
        """);
}
