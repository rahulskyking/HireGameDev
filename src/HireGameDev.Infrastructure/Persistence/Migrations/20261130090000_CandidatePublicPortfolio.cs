using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HireGameDev.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261130090000_CandidatePublicPortfolio")]
public sealed class CandidatePublicPortfolio : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "public_portfolio_slug", table: "candidate_profiles", type: "text", nullable: true);
        migrationBuilder.AddColumn<bool>(name: "public_portfolio_published", table: "candidate_profiles", type: "boolean", nullable: false, defaultValueSql: "false");
        migrationBuilder.AddColumn<int>(name: "public_portfolio_fields", table: "candidate_profiles", type: "integer", nullable: false, defaultValueSql: "0");
        migrationBuilder.CreateIndex(name: "ix_candidate_profiles_public_portfolio_slug", table: "candidate_profiles", column: "public_portfolio_slug", unique: true);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "ix_candidate_profiles_public_portfolio_slug", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "public_portfolio_slug", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "public_portfolio_published", table: "candidate_profiles");
        migrationBuilder.DropColumn(name: "public_portfolio_fields", table: "candidate_profiles");
    }
}
