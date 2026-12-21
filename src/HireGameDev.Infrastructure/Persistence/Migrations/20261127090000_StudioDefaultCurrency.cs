using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace HireGameDev.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261127090000_StudioDefaultCurrency")]
public sealed class StudioDefaultCurrency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Existing studios are INR-based; no job, candidate or historical snapshot is modified.
        migrationBuilder.AddColumn<string>(name: "default_currency", table: "studio_profiles", type: "text", nullable: false, defaultValueSql: "'INR'");
        migrationBuilder.AddCheckConstraint(name: "ck_studio_profiles_default_currency", table: "studio_profiles", sql: "default_currency ~ '^[A-Z]{3}$'");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "ck_studio_profiles_default_currency", table: "studio_profiles");
        migrationBuilder.DropColumn(name: "default_currency", table: "studio_profiles");
    }
}
