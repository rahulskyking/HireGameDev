using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace HireGameDev.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129090000_CandidateCurrentSalaryFields")]
public sealed class CandidateCurrentSalaryFields : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(name: "current_salary_amount", table: "candidate_profiles", type: "numeric(18,2)", nullable: true);
        migrationBuilder.AddColumn<string>(name: "current_salary_currency", table: "candidate_profiles", type: "text", nullable: true);
        migrationBuilder.AddColumn<string>(name: "current_salary_period", table: "candidate_profiles", type: "text", nullable: true);
        migrationBuilder.AddCheckConstraint(name: "ck_candidate_profiles_current_salary", table: "candidate_profiles", sql: "(current_salary_amount IS NULL AND current_salary_currency IS NULL AND current_salary_period IS NULL) OR (current_salary_amount IS NOT NULL AND current_salary_amount >= 0 AND current_salary_currency IS NOT NULL AND current_salary_currency ~ '^[A-Z]{3}$' AND current_salary_period IS NOT NULL AND current_salary_period IN ('hourly', 'monthly', 'yearly'))");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "ck_candidate_profiles_current_salary", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "current_salary_amount", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "current_salary_currency", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "current_salary_period", table: "candidate_profiles");
    }
}
