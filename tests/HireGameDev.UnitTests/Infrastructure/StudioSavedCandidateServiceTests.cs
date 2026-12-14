using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;
using HireGameDev.Infrastructure.Identity;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HireGameDev.UnitTests.Infrastructure;

public sealed class StudioSavedCandidateServiceTests
{
    [Fact]
    public async Task List_RechecksVisibilityAndBlocks_AndRequiresStudioAccess()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new SystemClock());
        var actorId = Guid.NewGuid(); var userId = Guid.NewGuid(); var studioId = Guid.NewGuid(); var candidateId = Guid.NewGuid();
        db.Users.AddRange(new ApplicationUser { Id = actorId, AccountType = AccountType.Studio, IsActive = true },
            new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, IsActive = true });
        db.StudioProfiles.Add(new StudioProfile { Id = studioId, OwnerUserId = actorId, VerificationStatus = StudioVerificationStatus.Verified });
        db.StudioMembers.Add(new StudioMember { StudioId = studioId, UserId = actorId, MemberRole = StudioMemberRole.Viewer });
        db.CandidateProfiles.Add(new CandidateProfile { Id = candidateId, UserId = userId, FullName = "Developer", Headline = "Developer", Completeness = 100, IsDiscoverable = true });
        db.StudioSavedCandidates.Add(new StudioSavedCandidate { StudioId = studioId, CandidateId = candidateId, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var service = new StudioSavedCandidateService(db, new StudioCandidateDiscoveryService(db), new SystemClock());
        var visible = await service.ListAsync(actorId, studioId, 1);
        Assert.True(visible.IsSuccess);
        Assert.Single(visible.Value.Items);
        Assert.True((await service.IsSavedAsync(actorId, studioId, candidateId)).Value);
        Assert.True((await service.SaveAsync(actorId, studioId, candidateId)).IsFailure); // Viewer cannot write.
        Assert.True((await service.ListAsync(Guid.NewGuid(), studioId, 1)).IsFailure);
        db.CandidateStudioBlocks.Add(new CandidateStudioBlock { StudioId = studioId, CandidateId = candidateId, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var blocked = await service.ListAsync(actorId, studioId, 1);
        Assert.True(blocked.IsSuccess);
        Assert.Empty(blocked.Value.Items);
        Assert.True((await service.IsSavedAsync(actorId, studioId, candidateId)).IsFailure);
    }
}
