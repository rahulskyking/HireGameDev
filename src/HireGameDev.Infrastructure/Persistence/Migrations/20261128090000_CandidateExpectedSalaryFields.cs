using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace HireGameDev.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261128090000_CandidateExpectedSalaryFields")]
public sealed class CandidateExpectedSalaryFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Additive only. Legacy INR/LPA stays authoritative until the coordinated cutover;
        // copying it here would go stale while existing profile writers remain active.
        migrationBuilder.AddColumn<decimal>(name: "expected_salary_amount", table: "candidate_profiles", type: "numeric(18,2)", nullable: true);
        migrationBuilder.AddColumn<string>(name: "expected_salary_currency", table: "candidate_profiles", type: "text", nullable: true);
        migrationBuilder.AddColumn<string>(name: "expected_salary_period", table: "candidate_profiles", type: "text", nullable: true);
        migrationBuilder.AddCheckConstraint(name: "ck_candidate_profiles_expected_salary", table: "candidate_profiles", sql:
            "(expected_salary_amount IS NULL AND expected_salary_currency IS NULL AND expected_salary_period IS NULL) OR (expected_salary_amount IS NOT NULL AND expected_salary_amount > 0 AND expected_salary_currency IS NOT NULL AND expected_salary_currency ~ '^[A-Z]{3}$' AND expected_salary_period IS NOT NULL AND expected_salary_period IN ('hourly', 'monthly', 'yearly'))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "ck_candidate_profiles_expected_salary", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "expected_salary_amount", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "expected_salary_currency", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "expected_salary_period", table: "candidate_profiles");
    }
}
