using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace HireGameDev.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261126090000_CandidatePhoneCompleteness")]
public sealed class CandidatePhoneCompleteness : Migration
{
    // Update the stored score used by search and eligibility for existing profiles.
    // The previous ten points depended on verification; the new points depend on a valid number.
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        UPDATE candidate_profiles
        SET completeness = LEAST(100, GREATEST(0, completeness + CASE
            WHEN btrim(phone) ~ '^\+[1-9][0-9]{7,14}$' AND phone_verified_at IS NULL THEN 10
            WHEN (phone IS NULL OR btrim(phone) !~ '^\+[1-9][0-9]{7,14}$') AND phone_verified_at IS NOT NULL THEN -10
            ELSE 0 END))
        WHERE (btrim(phone) ~ '^\+[1-9][0-9]{7,14}$' AND phone_verified_at IS NULL)
           OR ((phone IS NULL OR btrim(phone) !~ '^\+[1-9][0-9]{7,14}$') AND phone_verified_at IS NOT NULL);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        UPDATE candidate_profiles
        SET completeness = LEAST(100, GREATEST(0, completeness + CASE
            WHEN btrim(phone) ~ '^\+[1-9][0-9]{7,14}$' AND phone_verified_at IS NULL THEN -10
            WHEN (phone IS NULL OR btrim(phone) !~ '^\+[1-9][0-9]{7,14}$') AND phone_verified_at IS NOT NULL THEN 10
            ELSE 0 END))
        WHERE (btrim(phone) ~ '^\+[1-9][0-9]{7,14}$' AND phone_verified_at IS NULL)
           OR ((phone IS NULL OR btrim(phone) !~ '^\+[1-9][0-9]{7,14}$') AND phone_verified_at IS NOT NULL);
        """);
}
