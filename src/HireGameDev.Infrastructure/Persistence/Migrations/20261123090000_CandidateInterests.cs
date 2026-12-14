using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace HireGameDev.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261123090000_CandidateInterests")]
public sealed class CandidateInterests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE studio_saved_candidates (
            studio_id uuid NOT NULL CONSTRAINT fk_studio_saved_candidates_studio_profiles_studio_id REFERENCES studio_profiles(id) ON DELETE CASCADE,
            candidate_id uuid NOT NULL CONSTRAINT fk_studio_saved_candidates_candidate_profiles_candidate_id REFERENCES candidate_profiles(id) ON DELETE CASCADE,
            created_at timestamptz NOT NULL,
            CONSTRAINT pk_studio_saved_candidates PRIMARY KEY (studio_id, candidate_id)
        );
        CREATE INDEX ix_studio_saved_candidates_candidate ON studio_saved_candidates(candidate_id);
        CREATE INDEX ix_studio_saved_candidates_studio_created ON studio_saved_candidates(studio_id, created_at DESC, candidate_id);
        CREATE TABLE candidate_job_invitations (
            id uuid CONSTRAINT pk_candidate_job_invitations PRIMARY KEY,
            studio_id uuid NOT NULL CONSTRAINT fk_candidate_job_invitations_studio_profiles_studio_id REFERENCES studio_profiles(id) ON DELETE CASCADE,
            candidate_id uuid NOT NULL CONSTRAINT fk_candidate_job_invitations_candidate_profiles_candidate_id REFERENCES candidate_profiles(id) ON DELETE CASCADE,
            job_id uuid NOT NULL CONSTRAINT fk_candidate_job_invitations_jobs_job_id REFERENCES jobs(id) ON DELETE CASCADE,
            sent_by_user_id uuid NULL CONSTRAINT fk_candidate_job_invitations_users_sent_by_user_id REFERENCES users(id) ON DELETE SET NULL,
            status text NOT NULL CONSTRAINT ck_candidate_job_invitations_status CHECK (status IN ('pending','interested','declined','withdrawn')),
            created_at timestamptz NOT NULL,
            updated_at timestamptz NOT NULL
        );
        CREATE UNIQUE INDEX ux_candidate_job_invitations_candidate_job ON candidate_job_invitations(candidate_id, job_id);
        CREATE INDEX ix_candidate_job_invitations_inbox ON candidate_job_invitations(candidate_id, created_at DESC, id);
        CREATE INDEX ix_candidate_job_invitations_studio_created ON candidate_job_invitations(studio_id, created_at);
        CREATE INDEX ix_candidate_job_invitations_job_id ON candidate_job_invitations(job_id);
        CREATE INDEX ix_candidate_job_invitations_sent_by_user_id ON candidate_job_invitations(sent_by_user_id);
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE candidate_job_invitations; DROP TABLE studio_saved_candidates;");
}
