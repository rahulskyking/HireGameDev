using HireGameDev.Application.Features.Applications;
using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;
using System.Text.Json;
using Xunit;

namespace HireGameDev.UnitTests.Application;

public sealed class ApplicationSnapshotBuilderTests
{
    [Fact]
    public void Snapshot_MasksNdaAndUnsharedCtc_AndDoesNotTrackLaterChanges()
    {
        var studio = new StudioProfile { Id = Guid.NewGuid(), Name = "Studio" };
        var job = new Job { StudioId = studio.Id, Title = "Developer", ScreeningQuestion = "Why?" };
        var game = new ShippedTitle { GameName = "Secret", StudioName = "Hidden", IsNda = true, HideStudioInPublic = true,
            Role = "Engineer", StoreUrl = "https://example.com/secret", Platforms = new[] { "pc" } };
        var candidate = new CandidateProfile { FullName = "Alex", City = new City { Name = "Kolkata" }, Phone = "+919999999999",
            CurrentCtcLpa = 10, ShowCurrentCtc = false, ShippedTitles = new List<ShippedTitle> { game } };
        var snapshot = ApplicationSnapshotBuilder.Create(candidate, job, studio, "Because");
        candidate.FullName = "Changed";
        game.Platforms[0] = "web";
        game.IsNda = false;
        Assert.Equal("Alex", snapshot.Candidate.FullName);
        Assert.Null(snapshot.Candidate.CurrentCtcLpa);
        Assert.Equal("+919999999999", snapshot.Phone);
        var credit = Assert.Single(snapshot.Candidate.ShippedGames);
        Assert.Equal(ApplicationSnapshotBuilder.ConfidentialProject, credit.GameName);
        Assert.Equal(ApplicationSnapshotBuilder.ConfidentialStudio, credit.StudioName);
        Assert.Null(credit.StoreUrl);
        Assert.Equal("pc", Assert.Single(credit.Platforms));
        Assert.Equal("Because", snapshot.Job.ScreeningAnswer);
    }

    [Fact]
    public void Snapshot_PreservesLegacyShapeAndCopiesGlobalSalaryWithoutChangingCurrentPrivacy()
    {
        var studio = new StudioProfile { Id = Guid.NewGuid(), Name = "Studio" };
        var job = new Job { StudioId = studio.Id, Title = "Developer" };
        var candidate = new CandidateProfile { City = new City { Name = "Pune" }, ExpectedCtcLpa = 12m,
            CurrentCtcLpa = 10m, ShowCurrentCtc = false };
        var old = ApplicationSnapshotBuilder.Create(candidate, job, studio, null).Candidate;
        Assert.Equal(12m, old.ExpectedCtcLpa);
        Assert.Null(old.ExpectedSalary);
        var oldJson = JsonSerializer.Serialize(old);
        Assert.DoesNotContain("ExpectedSalary", oldJson);
        Assert.Null(JsonSerializer.Deserialize<CandidateApplicationSnapshot>(oldJson)!.ExpectedSalary);

        candidate.ExpectedSalaryAmount = 75m;
        candidate.ExpectedSalaryCurrency = "USD";
        candidate.ExpectedSalaryPeriod = SalaryPeriod.Hourly;
        var global = ApplicationSnapshotBuilder.Create(candidate, job, studio, null).Candidate;
        candidate.ExpectedSalaryAmount = 100m;
        Assert.Null(global.ExpectedCtcLpa);
        Assert.Null(global.CurrentCtcLpa);
        Assert.Equal(75m, global.ExpectedSalary!.Amount);
        Assert.Equal("USD", global.ExpectedSalary.Currency);
        Assert.Equal(SalaryPeriod.Hourly, global.ExpectedSalary.Period);
        var roundtrip = JsonSerializer.Deserialize<CandidateApplicationSnapshot>(JsonSerializer.Serialize(global));
        Assert.Equal(global.ExpectedSalary, roundtrip!.ExpectedSalary);
        candidate.ExpectedSalaryCurrency = null;
        Assert.Throws<InvalidOperationException>(() => ApplicationSnapshotBuilder.Create(candidate, job, studio, null));
    }

    [Fact]
    public void Snapshot_GlobalCurrentSalary_RequiresOptInAndKeepsHistoricalSnapshot()
    {
        var studio = new StudioProfile { Id = Guid.NewGuid(), Name = "Studio" };
        var job = new Job { StudioId = studio.Id, Title = "Developer" };
        var candidate = new CandidateProfile { City = new City { Name = "Pune" }, CurrentCtcLpa = 12m, ShowCurrentCtc = true };
        var old = ApplicationSnapshotBuilder.Create(candidate, job, studio, null).Candidate;
        candidate.CurrentSalaryAmount = 75m;
        candidate.CurrentSalaryCurrency = "USD";
        candidate.CurrentSalaryPeriod = SalaryPeriod.Hourly;
        candidate.ShowCurrentCtc = false;
        var hidden = ApplicationSnapshotBuilder.Create(candidate, job, studio, null).Candidate;
        Assert.Null(hidden.CurrentSalary);
        Assert.Null(hidden.CurrentCtcLpa);
        candidate.ShowCurrentCtc = true;
        var shared = ApplicationSnapshotBuilder.Create(candidate, job, studio, null).Candidate;
        Assert.Equal(75m, shared.CurrentSalary!.Amount);
        Assert.Equal("USD", shared.CurrentSalary.Currency);
        Assert.Equal(SalaryPeriod.Hourly, shared.CurrentSalary.Period);
        Assert.Null(shared.CurrentCtcLpa);
        Assert.Equal(12m, old.CurrentCtcLpa);
        Assert.Null(JsonSerializer.Deserialize<CandidateApplicationSnapshot>(JsonSerializer.Serialize(old))!.CurrentSalary);
        candidate.CurrentSalaryCurrency = null;
        Assert.Throws<InvalidOperationException>(() => ApplicationSnapshotBuilder.Create(candidate, job, studio, null));
    }

    [Fact]
    public void Snapshot_CopiesOnlyOptedInCtc_AndFailsClosedForMissingReferences()
    {
        var studio = new StudioProfile { Id = Guid.NewGuid(), Name = "Studio" };
        var job = new Job { StudioId = studio.Id, Title = "Developer" };
        var candidate = new CandidateProfile { City = new City { Name = "Pune" }, CurrentCtcLpa = 12, ShowCurrentCtc = true };
        Assert.Equal(12m, ApplicationSnapshotBuilder.Create(candidate, job, studio, null).Candidate.CurrentCtcLpa);
        Assert.Throws<ArgumentException>(() => ApplicationSnapshotBuilder.Create(candidate, job, studio, "unexpected"));
        candidate.Skills.Add(new CandidateSkill());
        Assert.Throws<InvalidOperationException>(() => ApplicationSnapshotBuilder.Create(candidate, job, studio, null));
        candidate.City = null;
        Assert.Throws<InvalidOperationException>(() => ApplicationSnapshotBuilder.Create(candidate, job, studio, null));
        Assert.Throws<ArgumentException>(() => ApplicationSnapshotBuilder.Create(candidate, job, new StudioProfile { Id = Guid.NewGuid() }, null));
    }
}
