using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Rules;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace HireGameDev.UnitTests.Infrastructure;

public sealed class CandidateInterestSchemaTests
{
    [Fact]
    public void SavedCandidatesAndInvitations_AreSeparateAndPreventDuplicates()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=schema_only;Username=schema_only")
            .UseSnakeCaseNamingConvention().Options, new SystemClock());
        var model = db.GetService<IDesignTimeModel>().Model;
        var saved = model.FindEntityType(typeof(StudioSavedCandidate))!;
        Assert.Equal("studio_saved_candidates", saved.GetTableName());
        Assert.Equal(new[] { "StudioId", "CandidateId" }, saved.FindPrimaryKey()!.Properties.Select(p => p.Name));
        var invitation = model.FindEntityType(typeof(CandidateJobInvitation))!;
        Assert.Equal("candidate_job_invitations", invitation.GetTableName());
        Assert.Contains(invitation.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "CandidateId", "JobId" }));
        Assert.Equal("interested", invitation.FindProperty(nameof(CandidateJobInvitation.Status))!.GetValueConverter()!.ConvertToProvider(CandidateInvitationStatus.Interested));
        Assert.True(invitation.FindProperty(nameof(CandidateJobInvitation.Version))!.IsConcurrencyToken);
        Assert.Contains(invitation.GetCheckConstraints(), c => c.Name == "ck_candidate_job_invitations_status");
    }
}
