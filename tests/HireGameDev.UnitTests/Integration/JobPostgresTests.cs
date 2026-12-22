using System.Data.Common;
using HireGameDev.Application.Abstractions;
using HireGameDev.Application.Abstractions.Audit;
using HireGameDev.Application.Abstractions.Plans;
using HireGameDev.Application.Common;
using HireGameDev.Application.Features.Audit;
using HireGameDev.Application.Features.Jobs;
using HireGameDev.Application.Features.Applications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;
using HireGameDev.Infrastructure.Identity;
using HireGameDev.Infrastructure.Persistence;
using HireGameDev.Infrastructure.Services;
using HireGameDev.UnitTests.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace HireGameDev.UnitTests.Integration;

// Opt-in: never connect to a developer's application database or silently substitute InMemory.
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HGD_TEST_POSTGRES")))
            Skip = "Set HGD_TEST_POSTGRES to a PostgreSQL 16 maintenance connection with CREATEDB privileges.";
    }
}

[Trait("Category", "PostgresIntegration")]
public sealed class JobPostgresTests
{
    [PostgresFact]
    public async Task DiscoveryDetail_ExposesPublicWorkButNeverNdaOrContactAndRespectsBlocks()
    {
        await using var h = await DatabaseHarness.Create();
        var userId = Guid.NewGuid(); var candidateId = Guid.NewGuid();
        await using var session = h.Session();
        var city = new City { Name = "Profile City", Slug = "profile-city", State = "Test State", StateCode = "TS" };
        session.Db.Cities.Add(city);
        session.Db.Users.Add(new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, UserName = "detail@example.com", Email = "detail@example.com" });
        await session.Db.SaveChangesAsync();
        session.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidateId, UserId = userId, CityId = city.Id, FullName = "Developer", Headline = "Game developer", Completeness = 100, IsDiscoverable = true, Phone = "+919999999999", CurrentCtcLpa = 12, ExpectedCtcLpa = 20 });
        await session.Db.SaveChangesAsync();
        session.Db.CandidateExperiences.Add(new CandidateExperience { Id = Guid.NewGuid(), CandidateId = candidateId, CompanyName = "Public Studio", Title = "Developer", StartDate = new DateOnly(2020, 1, 1), IsCurrent = true });
        session.Db.CandidateEducation.Add(new CandidateEducation { Id = Guid.NewGuid(), CandidateId = candidateId, Institution = "School", Degree = "Degree" });
        session.Db.PortfolioLinks.Add(new PortfolioLink { Id = Guid.NewGuid(), CandidateId = candidateId, LinkType = PortfolioLinkType.Website, Title = "Portfolio", Url = "https://example.com/work" });
        session.Db.ShippedTitles.AddRange(
            new ShippedTitle { Id = Guid.NewGuid(), CandidateId = candidateId, GameName = "Released Game", StudioName = "Public Studio", Role = "Developer" },
            new ShippedTitle { Id = Guid.NewGuid(), CandidateId = candidateId, GameName = "Secret Project", StudioName = "Secret Studio", Role = "Developer", IsNda = true, HideStudioInPublic = true });
        await session.Db.SaveChangesAsync();
        var discovery = new StudioCandidateDiscoveryService(session.Db);
        var detail = await discovery.GetAsync(h.Owner, h.Studio, candidateId);
        Assert.True(detail.IsSuccess);
        Assert.Null(detail.Value.ExpectedSalary); // Legacy expectations were not disclosed in discovery.
        var candidate = await session.Db.CandidateProfiles.SingleAsync(c => c.Id == candidateId);
        candidate.CurrentSalaryAmount = 2468m;
        candidate.CurrentSalaryCurrency = "EUR";
        candidate.CurrentSalaryPeriod = SalaryPeriod.Monthly;
        candidate.ShowCurrentCtc = true;
        candidate.ExpectedSalaryAmount = 75m;
        candidate.ExpectedSalaryCurrency = "USD";
        candidate.ExpectedSalaryPeriod = SalaryPeriod.Hourly;
        await session.Db.SaveChangesAsync();
        detail = await discovery.GetAsync(h.Owner, h.Studio, candidateId);
        Assert.True(detail.IsSuccess);
        Assert.Equal(75m, detail.Value.ExpectedSalary!.Amount);
        Assert.Equal("USD", detail.Value.ExpectedSalary.Currency);
        Assert.Equal(SalaryPeriod.Hourly, detail.Value.ExpectedSalary.Period);
        Assert.Single(detail.Value.Experience); Assert.Single(detail.Value.Education); Assert.Single(detail.Value.Portfolio);
        Assert.Equal("Released Game", Assert.Single(detail.Value.Games).Name);
        var json = System.Text.Json.JsonSerializer.Serialize(detail.Value);
        Assert.DoesNotContain("Secret Project", json); Assert.DoesNotContain("Secret Studio", json);
        Assert.DoesNotContain("919999999999", json); Assert.DoesNotContain("CurrentCtc", json);
        Assert.DoesNotContain("CurrentSalary", json); Assert.DoesNotContain("2468", json);
        Assert.True((await discovery.GetAsync(Guid.NewGuid(), h.Studio, candidateId)).IsFailure);
        session.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidateId, StudioId = h.Studio, CreatedAt = new TestClock().UtcNow });
        await session.Db.SaveChangesAsync();
        Assert.True((await discovery.GetAsync(h.Owner, h.Studio, candidateId)).IsFailure);
    }

    [PostgresFact]
    public async Task Notifications_AreTransactionalPrivateAndFollowCurrentAccess()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        await using var session = h.Session();
        var notifications = new NotificationCenter(session.Db);
        var studio = await notifications.ListAsync(h.Owner);
        Assert.True(studio.IsSuccess);
        var received = Assert.Single(studio.Value.Items, x => x.Kind == "application_received");
        Assert.Equal(1, studio.Value.UnreadCount);
        Assert.Empty((await notifications.ListAsync(fixture.CandidateUser)).Value.Items);
        // A different user cannot mark the studio's notification as read.
        await notifications.MarkReadAsync(fixture.CandidateUser, received.Id);
        Assert.Equal(1, (await notifications.ListAsync(h.Owner)).Value.UnreadCount);
        Assert.True((await new StudioApplicationStatusService(session.Db, new TestClock())
            .ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Reviewing)).IsSuccess);
        var candidate = await notifications.ListAsync(fixture.CandidateUser);
        Assert.True(candidate.IsSuccess);
        Assert.Single(candidate.Value.Items, x => x.Kind == "application_status_changed");
        await notifications.MarkAllReadAsync(fixture.CandidateUser);
        Assert.Equal(0, (await notifications.ListAsync(fixture.CandidateUser)).Value.UnreadCount);
        var candidateId = await session.Db.CandidateProfiles.Where(c => c.UserId == fixture.CandidateUser).Select(c => c.Id).SingleAsync();
        session.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidateId, StudioId = h.Studio, CreatedAt = new TestClock().UtcNow });
        await session.Db.SaveChangesAsync();
        Assert.Empty((await notifications.ListAsync(h.Owner)).Value.Items);
        Assert.Equal(0, (await notifications.ListAsync(h.Owner)).Value.UnreadCount);
    }

    [PostgresFact]
    public async Task SubscriptionControls_ManualStudioOverrideAndConcurrentSearchQuota()
    {
        await using var h = await DatabaseHarness.Create();
        var admin = Guid.NewGuid(); var candidate = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var role = await setup.Db.Roles.SingleOrDefaultAsync(r => r.NormalizedName == "ADMIN");
            if (role is null) { role = new ApplicationRole { Id = Guid.NewGuid(), Name = "admin", NormalizedName = "ADMIN" }; setup.Db.Roles.Add(role); }
            setup.Db.Users.AddRange(
                new ApplicationUser { Id = admin, UserName = "subscription-admin@example.com", Email = "subscription-admin@example.com" },
                new ApplicationUser { Id = candidate, AccountType = AccountType.Candidate, UserName = "quota-candidate@example.com", Email = "quota-candidate@example.com" });
            setup.Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = admin, RoleId = role.Id });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var audit = new NullAudit();
            var plans = new PlanEntitlementService(session.Db, audit);
            var searches = new SearchQuotaService(session.Db, new TestClock(), plans, audit);
            Assert.False(await plans.PremiumEnabledAsync());
            Assert.Null((await plans.GetAsync("studio", h.Studio)).Limit);
            Assert.Null(await plans.GetSearchLimitAsync("candidate", candidate));
            Assert.True((await searches.UpdateSettingsAsync(admin, new SearchQuotaSettings(1, 1), "test settings")).IsSuccess);
            Assert.Null(await plans.GetSearchLimitAsync("candidate", candidate)); // Free remains unlimited with switch off.
            Assert.True((await plans.AssignAsync(admin, "studio", h.Studio, "plus", "test assignment")).IsSuccess);
            var plus = await plans.GetAsync("studio", h.Studio);
            Assert.Equal("plus", plus.Plan); Assert.Equal(5, plus.Limit);
            Assert.Equal(50, await plans.GetSearchLimitAsync("studio", h.Studio));
            Assert.Equal(15, await plans.GetStudioPostingLimitAsync(h.Studio));
            Assert.Equal(2, await plans.GetStudioSeatLimitAsync(h.Studio));
            Assert.Null(await plans.GetSearchLimitAsync("candidate", candidate));
            Assert.True((await plans.SetPremiumEnabledAsync(admin, true, "test switch")).IsSuccess);
            Assert.Equal(1, await plans.GetSearchLimitAsync("candidate", candidate));
        }
        var fingerprintA = new string('a', 64); var fingerprintB = new string('b', 64);
        var intentA = Guid.NewGuid(); var intentB = Guid.NewGuid();
        await using (var first = h.Session())
        await using (var second = h.Session())
        {
            var clock = new TestClock(); var audit = new NullAudit();
            var searchA = new SearchQuotaService(first.Db, clock, new PlanEntitlementService(first.Db, audit), audit);
            var searchB = new SearchQuotaService(second.Db, clock, new PlanEntitlementService(second.Db, audit), audit);
            var results = await Task.WhenAll(
                searchA.StartAsync(candidate, "candidate", null, fingerprintA, null, intentA),
                searchB.StartAsync(candidate, "candidate", null, fingerprintB, null, intentB));
            Assert.Equal(1, results.Count(x => x.IsSuccess));
            Assert.Equal("Search.DailyLimit", Assert.Single(results.Where(x => x.IsFailure)).Error.Code);
            var winnerA = results[0].IsSuccess;
            var winner = winnerA ? results[0].Value : results[1].Value;
            var retry = await searchA.StartAsync(candidate, "candidate", null, winnerA ? fingerprintA : fingerprintB, null, winnerA ? intentA : intentB);
            Assert.True(retry.IsSuccess); Assert.Equal(winner.RunId, retry.Value.RunId);
        }
        await using (var check = h.Session())
        {
            var plans = new PlanEntitlementService(check.Db, new NullAudit());
            var searches = new SearchQuotaService(check.Db, new TestClock(), plans, new NullAudit());
            var usage = await searches.CheckAsync(candidate, "candidate", null, fingerprintA, null);
            Assert.True(usage.IsSuccess); Assert.Equal(1, usage.Value.Used);
            Assert.True((await plans.SetPremiumEnabledAsync(admin, false, "test switch off")).IsSuccess);
            Assert.Null(await plans.GetSearchLimitAsync("candidate", candidate));
            Assert.Equal(50, await plans.GetSearchLimitAsync("studio", h.Studio)); // manual override still applies.
            Assert.True((await plans.AssignAsync(admin, "studio", h.Studio, "free", "remove assignment")).IsSuccess);
            Assert.Null((await plans.GetAsync("studio", h.Studio)).Limit);
        }
    }

    [PostgresFact]
    public async Task PublicQueries_TranslateFiltersAndHideRevokedStudioWithoutScheduler()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        await using var session = h.Session();
        var published = await session.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
        Assert.True(published.IsSuccess); Assert.True(published.Value.Applied);
        // No logo in this fixture; resolver must not be called for absent assets.
        var service = new PublicJobQueryService(session.Db, new TestClock(), null!);
        var search = new PublicJobSearch { Keyword = "GAMEPLAY systems", Category = DisciplineCategory.Programming,
            JobType = JobType.FullTime, WorkMode = JobWorkMode.Remote, ExperienceYears = 1,
            SkillIds = draft.Content.Skills.Select(x => x.SkillId).ToArray(), PageSize = 1 };
        var list = await service.SearchAsync(search);
        Assert.True(list.IsSuccess);
        Assert.Equal(draft.Id, Assert.Single(list.Value.Items).Id);
        Assert.Empty((await service.SearchAsync(search with { Keyword = "%" })).Value.Items);
        Assert.Empty((await service.SearchAsync(search with { Keyword = "_" })).Value.Items);
        var detail = await service.GetBySlugAsync(draft.Slug.ToUpperInvariant());
        Assert.True(detail.IsSuccess);
        Assert.Equal(3, detail.Value.Skills.Count);
        var studio = await session.Db.StudioProfiles.SingleAsync();
        studio.VerificationStatus = StudioVerificationStatus.Rejected;
        await session.Db.SaveChangesAsync();
        Assert.Empty((await service.SearchAsync(new())).Value.Items);
        Assert.Equal("PublicJobs.Unavailable", (await service.GetBySlugAsync(draft.Slug)).Error.Code);
        Assert.Equal(JobStatus.Active, (await session.Db.Jobs.SingleAsync()).Status);
        Assert.Equal(2, await session.Db.JobStatusHistory.CountAsync());
        Assert.Single(await session.Db.JobPublicationEvents.ToArrayAsync());
    }

    [PostgresFact]
    public async Task ApplicationWorkflow_ReviewSubmitStudioReviewAndWithdraw()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Workflow gameplay developer");
        var userId = Guid.NewGuid(); var candidateId = Guid.NewGuid(); var viewerId = Guid.NewGuid();
        const string phone = "+919876543210";
        const string question = "Tell us about a game you built";
        const string answer = "I built a small puzzle game.";
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Workflowville", Slug = "workflowville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, UserName = "workflow-candidate@example.com", Email = "workflow-candidate@example.com" });
            setup.Db.Users.Add(new ApplicationUser { Id = viewerId, AccountType = AccountType.Studio, UserName = "workflow-viewer@example.com", Email = "workflow-viewer@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidateId, UserId = userId, CityId = city.Id,
                FullName = "Submitted Candidate", Headline = "Gameplay developer", Phone = phone, CurrentCtcLpa = 9, ShowCurrentCtc = false });
            setup.Db.StudioMembers.Add(new StudioMember { StudioId = h.Studio, UserId = viewerId, MemberRole = StudioMemberRole.Viewer });
            (await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).ScreeningQuestion = question;
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        ApplicationSubmissionService Submission(AppDbContext db)
        {
            var clock = new TestClock();
            return new ApplicationSubmissionService(db, new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        }
        ApplicationReviewOffer offer;
        await using (var review = h.Session())
        {
            var result = await Submission(review.Db).PrepareAsync(userId, draft.Id, answer);
            Assert.True(result.IsSuccess, result.Error.Message);
            offer = result.Value;
            Assert.Equal(question, offer.Snapshot.Job.ScreeningQuestion); Assert.Equal(answer, offer.Snapshot.Job.ScreeningAnswer);
            Assert.Null(offer.Snapshot.Candidate.CurrentCtcLpa); Assert.Equal(phone, offer.Snapshot.Phone);
        }
        await using (var cardSession = h.Session())
        {
            var cards = new JobCardFitService(cardSession.Db, new TestClock());
            var result = await cards.GetAsync(userId, new[] { draft.Id });
            var card = Assert.Single(result).Value;
            var detail = ApplicationFitScore.Create(offer.Snapshot.Candidate, offer.Snapshot.Job)!;
            Assert.Equal(detail.Percentage, card.Percentage);
            Assert.Equal(detail.Coverage, card.Coverage);
            Assert.Empty(await cards.GetAsync(h.Owner, new[] { draft.Id }));
        }
        Guid applicationId;
        await using (var submit = h.Session())
        {
            var result = await Submission(submit.Db).SubmitAsync(new(userId, draft.Id, answer, offer.ReviewToken, true));
            Assert.True(result.IsSuccess, result.Error.Message); applicationId = result.Value.ApplicationId;
        }
        await using (var edit = h.Session())
        {
            (await edit.Db.CandidateProfiles.SingleAsync(x => x.Id == candidateId)).FullName = "Changed live name";
            await edit.Db.SaveChangesAsync();
        }
        await using (var read = h.Session())
        {
            var mine = await new CandidateApplicationListService(read.Db).ListAsync(userId);
            Assert.Equal(applicationId, Assert.Single(mine.Value.Items).ApplicationId);
            var listService = new StudioApplicantListService(read.Db);
            var list = await listService.ListAsync(h.Owner, draft.Id, status: ApplicationStatus.Submitted);
            var listed = Assert.Single(list.Value.Items);
            Assert.Equal(applicationId, listed.ApplicationId); Assert.Equal("Submitted Candidate", listed.CandidateName);
            Assert.Empty((await listService.ListAsync(h.Owner, draft.Id, status: ApplicationStatus.Shortlisted)).Value.Items);
            var detail = await new StudioApplicantDetailService(read.Db).GetAsync(viewerId, applicationId);
            Assert.True(detail.IsSuccess, detail.Error.Message);
            Assert.Equal(draft.Id, detail.Value.JobId); Assert.False(detail.Value.CanChangeStatus);
            Assert.Equal("Submitted Candidate", detail.Value.Candidate.FullName);
            Assert.Equal(answer, detail.Value.Job.ScreeningAnswer);
            Assert.Null(detail.Value.Candidate.CurrentCtcLpa); Assert.Null(detail.Value.Phone);
        }
        await using (var viewerWrite = h.Session())
        {
            var denied = await new StudioApplicationStatusService(viewerWrite.Db, new LaterClock()).ChangeStatusAsync(viewerId, applicationId, ApplicationStatus.Shortlisted);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.Unavailable", denied.Error.Code);
        }
        await using (var studio = h.Session())
        {
            var changed = await new StudioApplicationStatusService(studio.Db, new LaterClock()).ChangeStatusAsync(h.Owner, applicationId, ApplicationStatus.Shortlisted);
            Assert.True(changed.IsSuccess, changed.Error.Message);
        }
        await using (var read = h.Session())
        {
            var detail = await new StudioApplicantDetailService(read.Db).GetAsync(viewerId, applicationId);
            Assert.True(detail.IsSuccess, detail.Error.Message); Assert.Equal(phone, detail.Value.Phone);
            var mine = await new CandidateApplicationListService(read.Db).ListAsync(userId);
            Assert.Equal(ApplicationStatus.Shortlisted, Assert.Single(mine.Value.Items).Status);
        }
        await using (var withdraw = h.Session())
        {
            var result = await new ApplicationWithdrawalService(withdraw.Db, new WorkflowWithdrawalClock()).WithdrawAsync(userId, applicationId);
            Assert.True(result.IsSuccess && result.Value.Applied, result.Error.Message);
        }
        await using (var verify = h.Session())
        {
            var detail = await new StudioApplicantDetailService(verify.Db).GetAsync(h.Owner, applicationId);
            Assert.True(detail.IsFailure); Assert.Equal("Applications.Unavailable", detail.Error.Code);
            Assert.Empty((await new StudioApplicantListService(verify.Db).ListAsync(h.Owner, draft.Id)).Value.Items);
            Assert.Equal(ApplicationStatus.Withdrawn, Assert.Single((await new CandidateApplicationListService(verify.Db).ListAsync(userId)).Value.Items).Status);
            var timeline = await new CandidateApplicationDetailService(verify.Db).GetAsync(userId, applicationId);
            Assert.True(timeline.IsSuccess, timeline.Error.Message);
            Assert.Equal(new[] { ApplicationStatus.Withdrawn, ApplicationStatus.Shortlisted, ApplicationStatus.Submitted }, timeline.Value.Events.Select(x => x.NewStatus));
            Assert.False(timeline.Value.HasEarlierEvents);
            Assert.NotNull(timeline.Value.SubmittedSnapshot);
            Assert.Equal(phone, timeline.Value.SubmittedSnapshot!.Phone);
            Assert.Equal(answer, timeline.Value.SubmittedSnapshot.Job.ScreeningAnswer);
            Assert.False(timeline.Value.SnapshotPurged);
            Assert.Null(timeline.Value.FitScore); // Withdrawn applicants do not receive a Studio-facing match.
            var deniedTimeline = await new CandidateApplicationDetailService(verify.Db).GetAsync(h.Owner, applicationId);
            Assert.True(deniedTimeline.IsFailure); Assert.Equal("Applications.Unavailable", deniedTimeline.Error.Code);
            Assert.Equal(0, (await verify.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).ApplicationsCount);
            Assert.Equal(3, await verify.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == applicationId));
        }
        // An intentionally purged snapshot is absent for its owner as well; timeline remains available.
        await using (var purge = h.Session())
        {
            purge.Db.ApplicationSnapshots.Remove(await purge.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == applicationId));
            (await purge.Db.Applications.SingleAsync(x => x.Id == applicationId)).SnapshotPurgedAt = new WorkflowWithdrawalClock().UtcNow;
            await purge.Db.SaveChangesAsync();
        }
        await using (var verify = h.Session())
        {
            var timeline = await new CandidateApplicationDetailService(verify.Db).GetAsync(userId, applicationId);
            Assert.True(timeline.IsSuccess);
            Assert.True(timeline.Value.SnapshotPurged);
            Assert.Null(timeline.Value.SubmittedSnapshot);
            Assert.Equal(3, timeline.Value.Events.Count);
        }
    }

    [PostgresFact]
    public async Task ApplicationSubmission_RejectsStaleAndBlockedReviews_AndEnforcesDuplicateAndCapacityRaces()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var users = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var candidates = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            for (var i = 0; i < users.Length; i++)
                setup.Db.Users.Add(new ApplicationUser { Id = users[i], AccountType = AccountType.Candidate, UserName = $"apply{i}@example.com", Email = $"apply{i}@example.com" });
            await setup.Db.SaveChangesAsync();
            for (var i = 0; i < users.Length; i++)
                setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidates[i], UserId = users[i], CityId = city.Id, FullName = $"Candidate {i}", Headline = "Game developer" });
            var job = await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
            job.ApplicationCap = 2;
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        ApplicationSubmissionService Submission(AppDbContext db)
        {
            var clock = new TestClock();
            return new ApplicationSubmissionService(db, new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        }
        async Task<ApplicationReviewOffer> Offer(Guid user)
        {
            await using var session = h.Session();
            var result = await Submission(session.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            return result.Value;
        }
        async Task<Result<SubmittedApplication>> Submit(Guid user, string token, Task? gate = null)
        {
            await using var session = h.Session();
            if (gate is not null) await gate;
            return await Submission(session.Db).SubmitAsync(new(user, draft.Id, null, token, true));
        }
        var stale = await Offer(users[0]);
        await using (var invalid = h.Session())
        {
            var service = Submission(invalid.Db);
            Assert.Equal("Applications.ConsentRequired", (await service.SubmitAsync(new(users[0], draft.Id, null, stale.ReviewToken, false))).Error.Code);
            Assert.Equal("Applications.ReviewStale", (await service.SubmitAsync(new(users[1], draft.Id, null, stale.ReviewToken, true))).Error.Code);
            Assert.Equal("Applications.ReviewStale", (await service.SubmitAsync(new(users[0], draft.Id, null, "not-a-token", true))).Error.Code);
        }
        await using (var edit = h.Session())
        {
            var candidate = await edit.Db.CandidateProfiles.SingleAsync(x => x.Id == candidates[0]);
            candidate.Headline = "Updated developer";
            await edit.Db.SaveChangesAsync();
        }
        Assert.Equal("Applications.ReviewStale", (await Submit(users[0], stale.ReviewToken)).Error.Code);
        var blocked = await Offer(users[0]);
        await using (var edit = h.Session())
        {
            edit.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidates[0], StudioId = h.Studio });
            await edit.Db.SaveChangesAsync();
        }
        Assert.Equal("Applications.Unavailable", (await Submit(users[0], blocked.ReviewToken)).Error.Code);
        await using (var edit = h.Session())
        {
            edit.Db.CandidateStudioBlocks.Remove(await edit.Db.CandidateStudioBlocks.SingleAsync());
            await edit.Db.SaveChangesAsync();
        }
        var one = await Offer(users[0]);
        var two = await Offer(users[1]);
        var three = await Offer(users[2]);
        var duplicateGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var d1 = Submit(users[0], one.ReviewToken, duplicateGate.Task);
        var d2 = Submit(users[0], one.ReviewToken, duplicateGate.Task);
        duplicateGate.SetResult(true);
        var duplicate = await Task.WhenAll(d1, d2).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Single(duplicate.Where(x => x.IsSuccess));
        var capacityGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var c1 = Submit(users[1], two.ReviewToken, capacityGate.Task);
        var c2 = Submit(users[2], three.ReviewToken, capacityGate.Task);
        capacityGate.SetResult(true);
        var capacity = await Task.WhenAll(c1, c2).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Single(capacity.Where(x => x.IsSuccess));
        await using var check = h.Session();
        var finalJob = await check.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
        Assert.Equal(2, finalJob.ApplicationsCount);
        Assert.Equal(JobStatus.Full, finalJob.Status);
        Assert.Equal(2, await check.Db.Applications.CountAsync());
        Assert.Equal(2, await check.Db.ApplicationSnapshots.CountAsync());
        var receipts = await check.Db.Applications.ToArrayAsync();
        Assert.All(receipts, receipt =>
        {
            Assert.Equal(ApplicationSubmissionService.ConsentVersion, receipt.ConsentVersion);
            Assert.Equal(receipt.SubmittedAt, receipt.ConsentedAt);
            Assert.Null(receipt.SnapshotPurgedAt);
        });
        Assert.Equal(2, await check.Db.ApplicationStatusHistory.CountAsync());
        Assert.Equal(1, await check.Db.JobStatusHistory.CountAsync(x => x.NewStatus == JobStatus.Full));
    }

    [PostgresFact]
    public async Task RetentionMetadataMigration_BackfillsExistingReceiptsWithoutDeletingSnapshots()
    {
        await using var h = await DatabaseHarness.Create();
        await using (var migration = h.Session())
            await migration.Db.GetService<IMigrator>().MigrateAsync("20261116090000_CandidateApplicationCoordination");
        var draft = await h.Draft("Gameplay Developer Alpha");
        var user = Guid.NewGuid();
        var candidate = Guid.NewGuid();
        var application = Guid.NewGuid();
        var recorded = new DateTimeOffset(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);
        await using (var setup = h.Session())
        {
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "migration@example.com", Email = "migration@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            await setup.Db.SaveChangesAsync();
            await setup.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO applications (id, candidate_id, job_id, status, submitted_at, updated_at) VALUES ({application}, {candidate}, {draft.Id}, 'submitted', {recorded}, {recorded})");
            var candidateJson = "{\"name\":\"Candidate\"}";
            var jobJson = "{}";
            await setup.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO application_snapshots (application_id, snapshot_version, candidate_data, job_data, phone, consent_version, consented_at) VALUES ({application}, 1, CAST({candidateJson} AS jsonb), CAST({jobJson} AS jsonb), {"1234567890"}, {"legacy-v1"}, {recorded})");
        }
        await using (var migration = h.Session())
            await migration.Db.GetService<IMigrator>().MigrateAsync();
        await using var check = h.Session();
        var receipt = await check.Db.Applications.SingleAsync(x => x.Id == application);
        var snapshot = await check.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == application);
        Assert.Equal("legacy-v1", receipt.ConsentVersion);
        Assert.Equal(recorded, receipt.ConsentedAt);
        Assert.Null(receipt.SnapshotPurgedAt);
        Assert.Equal("legacy-v1", snapshot.ConsentVersion);
        Assert.Equal("1234567890", snapshot.Phone);
        Assert.Contains("Candidate", snapshot.CandidateData);
    }

    [PostgresFact]
    public async Task ApplicationSubmission_RealDeadlock_RollsBackVictimAndKeepsReviewedSnapshot()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var user = Guid.NewGuid();
        var candidate = Guid.NewGuid();
        var skill = new Skill { Name = "Deadlock Skill", Slug = "deadlock-skill" };
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Skills.Add(skill);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "deadlock@example.com", Email = "deadlock@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            (await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).ApplicationCap = 1;
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateSkills.Add(new CandidateSkill { CandidateId = candidate, SkillId = skill.Id });
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        async Task<ApplicationReviewOffer> Offer()
        {
            await using var session = h.Session();
            var result = await Submission(session.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            return result.Value;
        }
        var original = await Offer();
        await using var writer = h.Session();
        await using var writerTx = await writer.Db.Database.BeginTransactionAsync();
        await writer.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE skills SET name = {"Changed Skill"} WHERE id = {skill.Id}");
        var writerPid = ((NpgsqlConnection)writer.Db.Database.GetDbConnection()).ProcessID;
        var gate = new PauseSkillLock();
        await using var submitting = h.Session(interceptor: gate);
        var pendingSubmit = Submission(submitting.Db).SubmitAsync(new(user, draft.Id, null, original.ReviewToken, true));
        Task<bool>? pendingWriter = null;
        try
        {
            // Submission holds the Candidate row and is paused just before requesting the skill.
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            async Task<bool> ChangeCandidate()
            {
                try
                {
                    await writer.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE candidate_profiles SET headline = {"Changed Developer"} WHERE id = {candidate}");
                    await writerTx.CommitAsync();
                    return true;
                }
                catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DeadlockDetected)
                {
                    await writerTx.RollbackAsync();
                    return false;
                }
            }
            pendingWriter = ChangeCandidate();
            // Observe a real lock wait before completing the cycle. This test runs on the same
            // disposable server/account and does not depend on a guessed sleep duration.
            await using var monitor = h.Session();
            await monitor.Db.Database.OpenConnectionAsync();
            var waiting = false;
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < deadline && !waiting && !pendingWriter.IsCompleted)
            {
                await using var cmd = monitor.Db.Database.GetDbConnection().CreateCommand();
                cmd.CommandText = "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE pid = @pid AND wait_event_type = 'Lock')";
                var parameter = cmd.CreateParameter(); parameter.ParameterName = "pid"; parameter.Value = writerPid; cmd.Parameters.Add(parameter);
                waiting = (bool)(await cmd.ExecuteScalarAsync())!;
                if (!waiting) await Task.Delay(50);
            }
            Assert.True(waiting, "The competing writer did not wait for the Candidate lock.");
        }
        finally { gate.Release.TrySetResult(true); }
        var submitted = await pendingSubmit.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.NotNull(pendingWriter);
        var writerCommitted = await pendingWriter!.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(writerCommitted, submitted.IsFailure);
        if (writerCommitted)
        {
            Assert.Equal("Applications.ConcurrentChange", submitted.Error.Code);
            await using (var check = h.Session())
            {
                Assert.Empty(await check.Db.Applications.ToArrayAsync());
                Assert.Empty(await check.Db.ApplicationSnapshots.ToArrayAsync());
                Assert.Empty(await check.Db.ApplicationStatusHistory.ToArrayAsync());
                var job = await check.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
                Assert.Equal(0, job.ApplicationsCount);
                Assert.Equal(JobStatus.Active, job.Status);
            }
            var fresh = await Offer();
            await using var retry = h.Session();
            var retried = await Submission(retry.Db).SubmitAsync(new(user, draft.Id, null, fresh.ReviewToken, true));
            Assert.True(retried.IsSuccess, retried.Error.Message);
        }
        await using (var check = h.Session())
        {
            Assert.Single(await check.Db.Applications.ToArrayAsync());
            Assert.Single(await check.Db.ApplicationSnapshots.ToArrayAsync());
            Assert.Single(await check.Db.ApplicationStatusHistory.ToArrayAsync());
            var job = await check.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
            Assert.Equal(1, job.ApplicationsCount);
            Assert.Equal(JobStatus.Full, job.Status);
            Assert.Equal(1, await check.Db.JobStatusHistory.CountAsync(x => x.JobId == draft.Id && x.NewStatus == JobStatus.Full));
            var snapshot = await check.Db.ApplicationSnapshots.SingleAsync();
            Assert.Contains(writerCommitted ? "Changed Developer" : "Developer", snapshot.CandidateData);
            Assert.Contains(writerCommitted ? "Changed Skill" : "Deadlock Skill", snapshot.CandidateData);
        }
    }

    [PostgresFact]
    public async Task ApplicationSubmission_RejectsReviewWhenReferencedSkillIsRenamed()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var user = Guid.NewGuid();
        var candidate = Guid.NewGuid();
        var skill = new Skill { Name = "Reference Skill", Slug = "reference-skill" };
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Skills.Add(skill);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "rename@example.com", Email = "rename@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateSkills.Add(new CandidateSkill { CandidateId = candidate, SkillId = skill.Id });
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        ApplicationReviewOffer offer;
        await using (var prepare = h.Session())
        {
            var result = await Submission(prepare.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            offer = result.Value;
        }
        await using var edit = h.Session();
        await using var tx = await edit.Db.Database.BeginTransactionAsync();
        await edit.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE skills SET name = {"Renamed Skill"} WHERE id = {skill.Id}");
        await using var submit = h.Session();
        var pending = Submission(submit.Db).SubmitAsync(new(user, draft.Id, null, offer.ReviewToken, true));
        await tx.CommitAsync();
        var resultAfterEdit = await pending.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(resultAfterEdit.IsFailure);
        Assert.Equal("Applications.ReviewStale", resultAfterEdit.Error.Code);
        await using var check = h.Session();
        Assert.Empty(await check.Db.Applications.ToArrayAsync());
    }

    [PostgresFact]
    public async Task ApplicationSubmission_LocksOnlyReferencedCityAndAllReferencedSkills()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var user = Guid.NewGuid();
        var candidate = Guid.NewGuid();
        var portfolio = Guid.NewGuid();
        var cities = new[] { new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" },
            new City { Name = "Other City", Slug = "other-city", State = "Test State", StateCode = "TS" } };
        var skills = Enumerable.Range(1, 4).Select(i => new Skill { Name = $"Reference Skill {i}", Slug = $"reference-skill-{i}" }).ToArray();
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            setup.Db.Cities.AddRange(cities);
            setup.Db.Skills.AddRange(skills);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "reference@example.com", Email = "reference@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = cities[0].Id, FullName = "Candidate", Headline = "Developer" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateSkills.Add(new CandidateSkill { CandidateId = candidate, SkillId = skills[0].Id });
            setup.Db.PortfolioLinks.Add(new PortfolioLink { Id = portfolio, CandidateId = candidate, Url = "https://example.com/project" });
            setup.Db.ShippedTitles.Add(new ShippedTitle { Id = Guid.NewGuid(), CandidateId = candidate, GameName = "Test Game", StudioName = "Test Studio", Role = "Developer", EngineSkillId = skills[2].Id });
            await setup.Db.SaveChangesAsync();
            setup.Db.PortfolioLinkSkills.Add(new PortfolioLinkSkill { PortfolioLinkId = portfolio, SkillId = skills[1].Id });
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        ApplicationReviewOffer offer;
        await using (var prepare = h.Session())
        {
            var result = await Submission(prepare.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            offer = result.Value;
        }
        var gate = new PauseEligibilityRead();
        await using var submitting = h.Session(interceptor: gate);
        var pending = Submission(submitting.Db).SubmitAsync(new(user, draft.Id, null, offer.ReviewToken, true));
        try
        {
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await using (var other = h.Session())
            {
                await other.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE cities SET name = {"Other City Updated"} WHERE id = {cities[1].Id}");
                await other.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE skills SET name = {"Other Skill Updated"} WHERE id = {skills[3].Id}");
            }
            async Task AssertBlocked(bool city, int id)
            {
                await using var writer = h.Session();
                await using var tx = await writer.Db.Database.BeginTransactionAsync();
                await writer.Db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '500ms'");
                var error = await Assert.ThrowsAsync<PostgresException>(async () =>
                {
                    if (city) await writer.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE cities SET name = {"Changed City"} WHERE id = {id}");
                    else await writer.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE skills SET name = {"Changed Skill"} WHERE id = {id}");
                });
                Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
                await tx.RollbackAsync();
            }
            await AssertBlocked(true, cities[0].Id);
            foreach (var skill in skills.Take(3)) await AssertBlocked(false, skill.Id);
        }
        finally { gate.Release.TrySetResult(true); }
        var submitted = await pending.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(submitted.IsSuccess, submitted.Error.Message);
    }

    [PostgresFact]
    public async Task ApplicationSubmission_RechecksAccountAndStudioChangesCommittedDuringSubmission()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var users = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            for (var i = 0; i < users.Length; i++)
                setup.Db.Users.Add(new ApplicationUser { Id = users[i], AccountType = AccountType.Candidate, UserName = $"recheck{i}@example.com", Email = $"recheck{i}@example.com" });
            await setup.Db.SaveChangesAsync();
            for (var i = 0; i < users.Length; i++)
                setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = Guid.NewGuid(), UserId = users[i], CityId = city.Id, FullName = $"Candidate {i}", Headline = "Developer" });
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        async Task<ApplicationReviewOffer> Offer(Guid user)
        {
            await using var session = h.Session();
            var result = await Submission(session.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            return result.Value;
        }
        var accountOffer = await Offer(users[0]);
        var studioOffer = await Offer(users[1]);
        await using (var edit = h.Session())
        await using (var tx = await edit.Db.Database.BeginTransactionAsync())
        await using (var submit = h.Session())
        {
            await edit.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET is_active = false WHERE id = {users[0]}");
            var pending = Submission(submit.Db).SubmitAsync(new(users[0], draft.Id, null, accountOffer.ReviewToken, true));
            await tx.CommitAsync();
            var result = await pending.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(result.IsFailure);
            Assert.Equal("Applications.CandidateRequired", result.Error.Code);
        }
        await using (var edit = h.Session())
        await using (var tx = await edit.Db.Database.BeginTransactionAsync())
        await using (var submit = h.Session())
        {
            await edit.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE studio_profiles SET verification_status = {"rejected"} WHERE id = {h.Studio}");
            var pending = Submission(submit.Db).SubmitAsync(new(users[1], draft.Id, null, studioOffer.ReviewToken, true));
            await tx.CommitAsync();
            var result = await pending.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(result.IsFailure);
            Assert.Equal("Applications.Unavailable", result.Error.Code);
        }
        await using var check = h.Session();
        Assert.Empty(await check.Db.Applications.ToArrayAsync());
    }

    [PostgresFact]
    public async Task ApplicationSubmission_LocksOnlyRelevantAccountAndStudio()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var user = Guid.NewGuid();
        var otherUser = Guid.NewGuid();
        var otherStudio = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "account@example.com", Email = "account@example.com" });
            setup.Db.Users.Add(new ApplicationUser { Id = otherUser, AccountType = AccountType.Studio, UserName = "other@example.com", Email = "other@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = Guid.NewGuid(), UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            setup.Db.StudioProfiles.Add(new StudioProfile { Id = otherStudio, OwnerUserId = otherUser, Name = "Other Studio", Slug = "other-studio" });
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        ApplicationReviewOffer offer;
        await using (var prepare = h.Session())
        {
            var result = await Submission(prepare.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            offer = result.Value;
        }
        var gate = new PauseEligibilityRead();
        await using var submitting = h.Session(interceptor: gate);
        var pending = Submission(submitting.Db).SubmitAsync(new(user, draft.Id, null, offer.ReviewToken, true));
        try
        {
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await using (var other = h.Session())
            {
                await other.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET is_active = false WHERE id = {otherUser}");
                await other.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE studio_profiles SET name = {"Other Studio Updated"} WHERE id = {otherStudio}");
            }
            async Task AssertBlocked(string table)
            {
                await using var same = h.Session();
                await using var tx = await same.Db.Database.BeginTransactionAsync();
                await same.Db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '500ms'");
                var error = await Assert.ThrowsAsync<PostgresException>(async () =>
                {
                    if (table == "user")
                        await same.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET is_active = false WHERE id = {user}");
                    else
                        await same.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE studio_profiles SET name = {"Changed"} WHERE id = {h.Studio}");
                });
                Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
                await tx.RollbackAsync();
            }
            await AssertBlocked("user");
            await AssertBlocked("studio");
        }
        finally { gate.Release.TrySetResult(true); }
        var submitted = await pending.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(submitted.IsSuccess, submitted.Error.Message);
    }

    [PostgresFact]
    public async Task ApplicationSubmission_SeesCommittedChildEditBeforeAcceptingReview()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var user = Guid.NewGuid();
        var candidate = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "edit@example.com", Email = "edit@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        ApplicationReviewOffer offer;
        await using (var prepare = h.Session())
        {
            var result = await Submission(prepare.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            offer = result.Value;
        }
        await using var edit = h.Session();
        await using var transaction = await edit.Db.Database.BeginTransactionAsync();
        edit.Db.CandidateEducation.Add(new CandidateEducation { Id = Guid.NewGuid(), CandidateId = candidate, Institution = "Test University", Degree = "Game Design" });
        await edit.Db.SaveChangesAsync(); // Trigger holds the Candidate lock until commit.
        await using var submit = h.Session();
        var pending = Submission(submit.Db).SubmitAsync(new(user, draft.Id, null, offer.ReviewToken, true));
        await transaction.CommitAsync();
        var resultAfterEdit = await pending.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(resultAfterEdit.IsFailure);
        Assert.Equal("Applications.ReviewStale", resultAfterEdit.Error.Code);
        await using var check = h.Session();
        Assert.Empty(await check.Db.Applications.ToArrayAsync());
    }

    [PostgresFact]
    public async Task CandidateApplicationLock_BlocksOwnChildWritesButNotOtherCandidates()
    {
        await using var h = await DatabaseHarness.Create();
        var users = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var candidates = new[] { Guid.NewGuid(), Guid.NewGuid() };
        await using (var setup = h.Session())
        {
            var city = new City { Name = "Locktown", Slug = "locktown", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            for (var i = 0; i < users.Length; i++)
                setup.Db.Users.Add(new ApplicationUser { Id = users[i], AccountType = AccountType.Candidate,
                    UserName = $"lock{i}@example.com", Email = $"lock{i}@example.com" });
            await setup.Db.SaveChangesAsync();
            for (var i = 0; i < users.Length; i++)
                setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidates[i], UserId = users[i], CityId = city.Id,
                    FullName = $"Candidate {i}", Headline = "Developer" });
            await setup.Db.SaveChangesAsync();
        }
        await using var holder = h.Session();
        await using var held = await holder.Db.Database.BeginTransactionAsync();
        await holder.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM candidate_profiles WHERE id = {candidates[0]} FOR UPDATE");
        await using (var other = h.Session())
        {
            await other.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO candidate_education (id, candidate_id, institution, degree) VALUES ({Guid.NewGuid()}, {candidates[1]}, {"Institution"}, {"Degree"})");
        }
        await using (var same = h.Session())
        {
            await using var tx = await same.Db.Database.BeginTransactionAsync();
            await same.Db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '500ms'");
            var error = await Assert.ThrowsAsync<PostgresException>(async () =>
                await same.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO candidate_studio_blocks (candidate_id, studio_id, created_at) VALUES ({candidates[0]}, {h.Studio}, now())"));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
            await tx.RollbackAsync();
        }
        await held.CommitAsync();
        await using (var retry = h.Session())
            await retry.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO candidate_studio_blocks (candidate_id, studio_id, created_at) VALUES ({candidates[0]}, {h.Studio}, now())");
    }

    [PostgresFact]
    public async Task ApplicationSubmission_WrappedDatabaseConflicts_RollBackAndAllowRetry()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var user = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "conflict@example.com", Email = "conflict@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = Guid.NewGuid(), UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            (await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).ApplicationCap = 1;
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        ApplicationReviewOffer offer;
        await using (var prepare = h.Session())
        {
            var result = await Submission(prepare.Db).PrepareAsync(user, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            offer = result.Value;
        }
        foreach (var sqlState in new[] { PostgresErrorCodes.DeadlockDetected, PostgresErrorCodes.SerializationFailure })
        {
            await using (var failing = h.Session(interceptor: new InjectWrappedConflictAfterSave(sqlState)))
            {
                var result = await Submission(failing.Db).SubmitAsync(new(user, draft.Id, null, offer.ReviewToken, true));
                Assert.True(result.IsFailure);
                Assert.Equal("Applications.ConcurrentChange", result.Error.Code);
                Assert.False(failing.Db.ChangeTracker.HasChanges());
            }
            await using var check = h.Session();
            Assert.Empty(await check.Db.Applications.ToArrayAsync());
            Assert.Empty(await check.Db.ApplicationSnapshots.ToArrayAsync());
            Assert.Empty(await check.Db.ApplicationStatusHistory.ToArrayAsync());
            var job = await check.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
            Assert.Equal(0, job.ApplicationsCount);
            Assert.Equal(JobStatus.Active, job.Status);
            Assert.Equal(0, await check.Db.JobStatusHistory.CountAsync(x => x.JobId == draft.Id && x.NewStatus == JobStatus.Full));
        }
        await using (var retry = h.Session())
        {
            var result = await Submission(retry.Db).SubmitAsync(new(user, draft.Id, null, offer.ReviewToken, true));
            Assert.True(result.IsSuccess, result.Error.Message);
            Assert.Equal(JobStatus.Full, (await retry.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).Status);
        }
    }

    [PostgresFact]
    public async Task ApplicationSubmission_FailureAfterSave_RollsBackApplicationAndFullTransition()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        var userId = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, UserName = "rollback@example.com", Email = "rollback@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = Guid.NewGuid(), UserId = userId, CityId = city.Id, FullName = "Test Candidate", Headline = "Game developer" });
            (await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).ApplicationCap = 1;
            await setup.Db.SaveChangesAsync();
        }
        var protector = new EphemeralDataProtectionProvider();
        var clock = new TestClock();
        ApplicationSubmissionService Submission(AppDbContext db) => new(db,
            new ApplicationReviewService(db, new ApplicationEligibilityService(db, clock)), clock, protector);
        ApplicationReviewOffer offer;
        await using (var prepare = h.Session())
        {
            var result = await Submission(prepare.Db).PrepareAsync(userId, draft.Id, null);
            Assert.True(result.IsSuccess, result.Error.Message);
            offer = result.Value;
        }
        await using (var failing = h.Session(interceptor: new FailAfterSave()))
        {
            await Assert.ThrowsAsync<InjectedFailure>(async () =>
                await Submission(failing.Db).SubmitAsync(new(userId, draft.Id, null, offer.ReviewToken, true)));
        }
        await using (var check = h.Session())
        {
            Assert.Empty(await check.Db.Applications.ToArrayAsync());
            Assert.Empty(await check.Db.ApplicationSnapshots.ToArrayAsync());
            Assert.Empty(await check.Db.ApplicationStatusHistory.ToArrayAsync());
            Assert.Equal(0, (await check.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).ApplicationsCount);
            Assert.Equal(JobStatus.Active, (await check.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).Status);
            Assert.Equal(0, await check.Db.JobStatusHistory.CountAsync(x => x.JobId == draft.Id && x.NewStatus == JobStatus.Full));
        }
        await using (var retry = h.Session())
        {
            var result = await Submission(retry.Db).SubmitAsync(new(userId, draft.Id, null, offer.ReviewToken, true));
            Assert.True(result.IsSuccess, result.Error.Message);
            Assert.Equal(JobStatus.Full, (await retry.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).Status);
        }
    }

    [PostgresFact]
    public async Task ApplicationReview_LoadsPrivateSnapshotAndRespectsBlocklist()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        await using var session = h.Session();
        var published = await session.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
        Assert.True(published.IsSuccess && published.Value.Applied);
        var userId = Guid.NewGuid();
        var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
        session.Db.Cities.Add(city);
        session.Db.Users.Add(new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, UserName = "review@example.com", Email = "review@example.com" });
        await session.Db.SaveChangesAsync();
        var candidate = new CandidateProfile { Id = Guid.NewGuid(), UserId = userId, CityId = city.Id, FullName = "Test Candidate", Headline = "Game developer", CurrentCtcLpa = 10, ShowCurrentCtc = false };
        session.Db.CandidateProfiles.Add(candidate);
        session.Db.ShippedTitles.Add(new ShippedTitle { Id = Guid.NewGuid(), CandidateId = candidate.Id, GameName = "Secret game", StudioName = "Secret studio", Role = "Developer", IsNda = true, HideStudioInPublic = true, Platforms = new[] { "pc" } });
        await session.Db.SaveChangesAsync();
        var clock = new TestClock();
        var eligibility = new ApplicationEligibilityService(session.Db, clock);
        var review = new ApplicationReviewService(session.Db, eligibility);
        var result = await review.ReviewAsync(userId, draft.Id, null);
        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Candidate.CurrentCtcLpa);
        Assert.Equal("Confidential Project (Under NDA)", Assert.Single(result.Value.Candidate.ShippedGames).GameName);
        Assert.Empty(await session.Db.Applications.ToArrayAsync());
        session.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidate.Id, StudioId = h.Studio });
        await session.Db.SaveChangesAsync();
        var blocked = await review.ReviewAsync(userId, draft.Id, null);
        Assert.True(blocked.IsFailure);
        Assert.Equal("Applications.Unavailable", blocked.Error.Code);
    }

    [PostgresFact]
    public async Task CandidateJobBlock_TranslatesToPostgresAndUnblocksImmediately()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        await using var session = h.Session();
        var published = await session.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
        Assert.True(published.IsSuccess && published.Value.Applied);
        var userId = Guid.NewGuid();
        var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
        session.Db.Cities.Add(city);
        session.Db.Users.Add(new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, UserName = "candidate@example.com", Email = "candidate@example.com" });
        await session.Db.SaveChangesAsync();
        var candidate = new CandidateProfile { Id = Guid.NewGuid(), UserId = userId, CityId = city.Id, FullName = "Test Candidate", Headline = "Game developer" };
        session.Db.CandidateProfiles.Add(candidate);
        await session.Db.SaveChangesAsync();
        var block = new CandidateStudioBlock { CandidateId = candidate.Id, StudioId = h.Studio };
        session.Db.CandidateStudioBlocks.Add(block);
        await session.Db.SaveChangesAsync();
        var service = new PublicJobQueryService(session.Db, new TestClock(), null!);
        Assert.Single((await service.SearchAsync(new())).Value.Items);
        Assert.Empty((await service.SearchAsync(new(), viewerUserId: userId)).Value.Items);
        Assert.Equal("PublicJobs.Unavailable", (await service.GetBySlugAsync(draft.Slug, viewerUserId: userId)).Error.Code);
        session.Db.CandidateStudioBlocks.Remove(block);
        await session.Db.SaveChangesAsync();
        Assert.Single((await service.SearchAsync(new(), viewerUserId: userId)).Value.Items);
        Assert.True((await service.GetBySlugAsync(draft.Slug, viewerUserId: userId)).IsSuccess);
    }

    [PostgresFact]
    public async Task SavedJobs_ConcurrentIdempotency_Privacy_BlockAndDraftDeletion()
    {
        await using var h = await DatabaseHarness.Create();
        var publishedJob = await h.Draft("Gameplay Developer Alpha");
        var otherDraft = await h.Draft("Audio Developer Beta");
        var userId = Guid.NewGuid();
        var candidateId = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, publishedJob.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, UserName = "save-candidate@example.com", Email = "save-candidate@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidateId, UserId = userId, CityId = city.Id, FullName = "Test Candidate", Headline = "Game developer" });
            // A legacy opposite profile must not grant a Studio-primary user access.
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = Guid.NewGuid(), UserId = h.Owner, CityId = city.Id, FullName = "Studio Owner", Headline = "Studio developer" });
            await setup.Db.SaveChangesAsync();
        }
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<Result> SaveInIndependentContext()
        {
            await using var session = h.Session();
            var service = new SavedJobService(session.Db, new PublicJobQueryService(session.Db, new TestClock(), null!), new TestClock());
            await gate.Task;
            return await service.SaveAsync(userId, publishedJob.Id);
        }
        var firstSave = SaveInIndependentContext();
        var secondSave = SaveInIndependentContext();
        gate.SetResult(true);
        var concurrent = await Task.WhenAll(firstSave, secondSave);
        Assert.All(concurrent, result => Assert.True(result.IsSuccess));
        await using var check = h.Session();
        var saves = new SavedJobService(check.Db, new PublicJobQueryService(check.Db, new TestClock(), null!), new TestClock());
        Assert.Equal(1, await check.Db.CandidateSavedJobs.CountAsync());
        Assert.True((await saves.SaveAsync(userId, publishedJob.Id)).IsSuccess);
        Assert.Equal("SavedJobs.Forbidden", (await saves.SaveAsync(h.Owner, publishedJob.Id)).Error.Code);
        Assert.Equal("SavedJobs.Forbidden", (await saves.ListAsync(h.Owner)).Error.Code);
        Assert.Equal("SavedJobs.Forbidden", (await saves.RemoveAsync(h.Owner, publishedJob.Id)).Error.Code);
        Assert.Equal("SavedJobs.Unavailable", (await saves.SaveAsync(userId, otherDraft.Id)).Error.Code);
        var deleted = await check.Service.DeleteDraftAsync(h.Owner, h.Studio, otherDraft.Id);
        Assert.True(deleted.IsSuccess);
        Assert.Equal(publishedJob.Id, Assert.Single((await saves.ListAsync(userId)).Value.Items).Job!.Id);
        var block = new CandidateStudioBlock { CandidateId = candidateId, StudioId = h.Studio };
        check.Db.CandidateStudioBlocks.Add(block); await check.Db.SaveChangesAsync();
        Assert.Empty((await saves.ListAsync(userId)).Value.Items);
        Assert.Equal("SavedJobs.Unavailable", (await saves.SaveAsync(userId, publishedJob.Id)).Error.Code);
        check.Db.CandidateStudioBlocks.Remove(block); await check.Db.SaveChangesAsync();
        Assert.NotNull(Assert.Single((await saves.ListAsync(userId)).Value.Items).Job);
        var studio = await check.Db.StudioProfiles.SingleAsync();
        studio.VerificationStatus = StudioVerificationStatus.Rejected; await check.Db.SaveChangesAsync();
        var unavailable = Assert.Single((await saves.ListAsync(userId)).Value.Items);
        Assert.Null(unavailable.Job);
        var json = System.Text.Json.JsonSerializer.Serialize(unavailable);
        Assert.DoesNotContain("Gameplay", json); Assert.DoesNotContain("Integration Studio", json);
        Assert.True((await saves.RemoveAsync(userId, publishedJob.Id)).IsSuccess);
        Assert.True((await saves.RemoveAsync(userId, publishedJob.Id)).IsSuccess);
        Assert.Empty((await saves.ListAsync(userId)).Value.Items);
    }

    [PostgresFact]
    public async Task SkillOnlyEdit_AdvancesParentXmin_AndRejectsOldSelection()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Gameplay Developer Alpha");
        await using var first = h.Session();
        var skills = draft.Content.Skills.Select(x => x with { MinProficiency = SkillProficiency.Expert }).ToArray();
        var updated = await first.Service.SaveAsync(new(h.Owner, h.Studio, draft.Content with { Skills = skills }, draft.Id, draft.Version));
        Assert.True(updated.IsSuccess);
        Assert.NotEqual(draft.Version, updated.Value.Version);
        await using var second = h.Session();
        var stale = await second.Service.SaveAsync(new(h.Owner, h.Studio, draft.Content, draft.Id, draft.Version));
        Assert.False(stale.IsSuccess);
        Assert.Equal("Jobs.StaleVersion", stale.Error.Code);
        Assert.All(await second.Db.JobSkills.AsNoTracking().ToArrayAsync(), x => Assert.Equal(SkillProficiency.Expert, x.MinProficiency));
    }

    [PostgresFact]
    public async Task ConcurrentDuplication_RespectsDraftQuota_WithoutChangingOriginalHistory()
    {
        await using var h = await DatabaseHarness.Create();
        var source = await h.Draft("Gameplay Developer Alpha");
        await using (var publish = h.Session())
        {
            var published = await publish.Service.TransitionAsync(new(h.Owner, h.Studio, source.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess);
            Assert.True(published.Value.Applied);
        }
        using var gate = new SemaphoreSlim(0, 2);
        async Task<bool> Copy()
        {
            await using var session = h.Session(new JobLifecycleOptions { MaxDraftsPerStudio = 1 });
            await session.Db.Database.OpenConnectionAsync();
            await gate.WaitAsync();
            var result = await session.Service.DuplicateAsync(h.Owner, h.Studio, source.Id);
            if (result.IsFailure) Assert.Equal("Jobs.DraftLimit", result.Error.Code);
            return result.IsSuccess;
        }
        var first = Copy(); var second = Copy(); gate.Release(2);
        var outcomes = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Single(outcomes.Where(x => x));
        await using var verify = h.Session();
        Assert.Equal(1, await verify.Db.Jobs.CountAsync(x => x.Status == JobStatus.Draft));
        Assert.Equal(2, await verify.Db.JobStatusHistory.CountAsync(x => x.JobId == source.Id));
        Assert.Single(await verify.Db.JobPublicationEvents.ToArrayAsync());
    }

    [PostgresFact]
    public async Task ConcurrentPublication_RespectsActiveSlotLimit()
    {
        await using var h = await DatabaseHarness.Create();
        var first = await h.Draft("Gameplay Developer Alpha");
        var second = await h.Draft("Gameplay Developer Beta");
        var limits = new JobLifecycleOptions { FreeActiveJobs = 1 };
        var outcomes = await Race(h, first, second, limits);
        Assert.Single(outcomes.Where(x => x.Applied));
        Assert.Contains(outcomes.SelectMany(x => x.Findings), x => x.Code == "Jobs.ActiveLimit");
        await AssertPublicationState(h, 1);
    }

    [PostgresFact]
    public async Task ConcurrentPublication_RespectsRollingPublicationQuota()
    {
        await using var h = await DatabaseHarness.Create();
        var first = await h.Draft("Gameplay Developer Alpha");
        var second = await h.Draft("Gameplay Developer Beta");
        var outcomes = await Race(h, first, second, new JobLifecycleOptions { PublicationsPer24Hours = 1 });
        Assert.Single(outcomes.Where(x => x.Applied));
        Assert.Contains(outcomes.SelectMany(x => x.Findings), x => x.Code == "Jobs.PostingLimit");
        await AssertPublicationState(h, 1);
    }

    [PostgresFact]
    public async Task ConcurrentIdenticalPublication_HasOnlyOneWinner()
    {
        await using var h = await DatabaseHarness.Create();
        var first = await h.Draft("Unity Gameplay Developer");
        var second = await h.Draft("Unity Gameplay Developer");
        var outcomes = await Race(h, first, second, new JobLifecycleOptions());
        Assert.Single(outcomes.Where(x => x.Applied));
        Assert.Contains(outcomes.SelectMany(x => x.Findings), x => x.Code == "Jobs.Duplicate");
        await AssertPublicationState(h, 1);
    }

    [PostgresFact]
    public async Task StaleXminEdit_DoesNotOverwriteNewerContent()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Unity Gameplay Developer");
        await using var first = h.Session();
        await using var second = h.Session();
        var saved = await first.Service.SaveAsync(new(h.Owner, h.Studio,
            draft.Content with { Title = "New Gameplay Developer" }, draft.Id, draft.Version));
        Assert.True(saved.IsSuccess, saved.Error.Message);
        Assert.NotEqual(draft.Version, saved.Value.Version);
        var stale = await second.Service.SaveAsync(new(h.Owner, h.Studio,
            draft.Content with { Title = "Stale Gameplay Developer" }, draft.Id, draft.Version));
        Assert.False(stale.IsSuccess);
        Assert.Equal("Jobs.StaleVersion", stale.Error.Code);
        await using var verify = h.Session();
        Assert.Equal("New Gameplay Developer", (await verify.Db.Jobs.SingleAsync()).Title);
        Assert.Single(await verify.Db.JobStatusHistory.ToArrayAsync());
    }

    [PostgresFact]
    public async Task FailureAfterSave_RollsBackJobHistoryAndPublicationEventTogether()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Unity Gameplay Developer");
        await using (var failing = h.Session(interceptor: new FailAfterSave()))
        {
            await Assert.ThrowsAsync<InjectedFailure>(() => failing.Service.TransitionAsync(
                new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish)));
        }
        await AssertPublicationState(h, 0);
        await using var retry = h.Session();
        var result = await retry.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
        Assert.True(result.IsSuccess, result.Error.Message);
        Assert.True(result.Value.Applied);
        await AssertPublicationState(h, 1);
    }

    private static async Task<JobLifecycleOutcome[]> Race(DatabaseHarness h, JobSnapshot a, JobSnapshot b, JobLifecycleOptions limits)
    {
        // Independent connections/DbContexts, released from a common start gate.
        using var gate = new SemaphoreSlim(0, 2);
        async Task<JobLifecycleOutcome> Publish(JobSnapshot job)
        {
            await using var session = h.Session(limits);
            await session.Db.Database.OpenConnectionAsync();
            await gate.WaitAsync();
            var result = await session.Service.TransitionAsync(new(h.Owner, h.Studio, job.Id, JobLifecycleAction.Publish));
            Assert.True(result.IsSuccess, result.Error.Message);
            return result.Value;
        }
        var first = Publish(a);
        var second = Publish(b);
        gate.Release(2);
        return await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(60));
    }

    private static async Task AssertPublicationState(DatabaseHarness h, int published)
    {
        await using var session = h.Session();
        Assert.Equal(published, await session.Db.Jobs.CountAsync(x => x.Status == JobStatus.Active));
        Assert.Equal(published, await session.Db.JobPublicationEvents.CountAsync());
        Assert.Equal(published, await session.Db.JobStatusHistory.CountAsync(x => x.NewStatus == JobStatus.Active));
        Assert.Equal(await session.Db.Jobs.CountAsync(), await session.Db.JobStatusHistory.CountAsync(x => x.NewStatus == JobStatus.Draft));
        Assert.Equal(await session.Db.Jobs.CountAsync() + published, await session.Db.JobStatusHistory.CountAsync());
    }

    private sealed class InjectedFailure : Exception { }
    private sealed class PauseSkillLock : DbCommandInterceptor
    {
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("SELECT id FROM skills WHERE id IN", StringComparison.OrdinalIgnoreCase) && Entered.TrySetResult(true))
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            return result;
        }
    }

    private sealed class PauseEligibilityRead : DbCommandInterceptor
    {
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("candidate_profiles", StringComparison.OrdinalIgnoreCase) &&
                command.CommandText.Contains("users", StringComparison.OrdinalIgnoreCase) && Entered.TrySetResult(true))
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            return result;
        }
    }

    // Simulates EF wrapping a PostgreSQL deadlock/serialization error after writes have been sent.
    private sealed class InjectWrappedConflictAfterSave(string sqlState) : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) => throw new DbUpdateException("Injected conflict",
                new PostgresException("Injected PostgreSQL conflict", "ERROR", "ERROR", sqlState));
    }

    private sealed class FailAfterSave : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) => throw new InjectedFailure();
    }

    [PostgresFact]
    public async Task Retention_PurgesAtomically_AndConcurrentRetriesAreSafe()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Retention test");
        var user = Guid.NewGuid(); var candidate = Guid.NewGuid(); var application = Guid.NewGuid();
        var now = new TestClock().UtcNow;
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "retention@example.com", Email = "retention@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            var job = await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
            job.Status = JobStatus.Expired; job.FirstPublishedAt = now.AddYears(-2); job.PublishedAt = now.AddYears(-2); job.ExpiresAt = now.AddMonths(-12); job.ApplicationsCount = 1;
            await setup.Db.SaveChangesAsync();
            setup.Db.Applications.Add(new JobApplication { Id = application, CandidateId = candidate, JobId = draft.Id,
                SubmittedAt = now.AddYears(-2), UpdatedAt = now.AddYears(-2), ConsentVersion = "v1", ConsentedAt = now.AddYears(-2) });
            setup.Db.ApplicationSnapshots.Add(new ApplicationSnapshot { ApplicationId = application, SnapshotVersion = 1,
                CandidateData = "{\"private\":\"secret\"}", JobData = "{}", Phone = "1234567890", ConsentVersion = "v1", ConsentedAt = now.AddYears(-2) });
            setup.Db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = application, NewStatus = ApplicationStatus.Submitted, ActorUserId = user, OccurredAt = now.AddYears(-2) });
            await setup.Db.SaveChangesAsync();
        }
        // Failure after database writes still rolls back the deletion, marker and audit together.
        await using (var failing = h.Session(interceptor: new FailAfterSave()))
            await Assert.ThrowsAsync<InjectedFailure>(() => new ApplicationRetentionService(failing.Db, new TestClock()).PurgeAsync(application));
        await using (var check = h.Session())
        {
            Assert.True(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == application));
            Assert.Null((await check.Db.Applications.SingleAsync(x => x.Id == application)).SnapshotPurgedAt);
            Assert.Empty(await check.Db.AuditLogs.Where(x => x.Action == "application.snapshot_purged").ToArrayAsync());
        }
        await using var first = h.Session(); await using var second = h.Session();
        var results = await Task.WhenAll(new ApplicationRetentionService(first.Db, new TestClock()).PurgeAsync(application),
            new ApplicationRetentionService(second.Db, new TestClock()).PurgeAsync(application));
        Assert.Contains(ApplicationRetentionService.Outcome.Purged, results);
        Assert.Contains(ApplicationRetentionService.Outcome.AlreadyPurged, results);
        await using (var check = h.Session())
        {
            Assert.False(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == application));
            Assert.Equal(now, (await check.Db.Applications.SingleAsync(x => x.Id == application)).SnapshotPurgedAt);
            Assert.Equal(1, (await check.Db.Jobs.SingleAsync(x => x.Id == draft.Id)).ApplicationsCount);
            var audit = Assert.Single(await check.Db.AuditLogs.Where(x => x.Action == "application.snapshot_purged").ToArrayAsync());
            Assert.Equal(AuditActorType.System, audit.ActorType);
            Assert.Null(audit.BeforeData); Assert.Null(audit.AfterData); Assert.Null(audit.Ip);
        }
    }

    [PostgresFact]
    public async Task Retention_RenewalAndMissingWithdrawalHistoryFailClosed()
    {
        await using var h = await DatabaseHarness.Create();
        var draft = await h.Draft("Retention renewal");
        var user = Guid.NewGuid(); var candidate = Guid.NewGuid(); var application = Guid.NewGuid();
        var now = new TestClock().UtcNow;
        await using (var setup = h.Session())
        {
            var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
            Assert.True(published.IsSuccess && published.Value.Applied);
            var city = new City { Name = "Testville", Slug = "testville", State = "Test State", StateCode = "TS" };
            setup.Db.Cities.Add(city);
            setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "renew@example.com", Email = "renew@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
            var job = await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
            job.Status = JobStatus.Active; job.ExpiresAt = now.AddMonths(1);
            await setup.Db.SaveChangesAsync();
            setup.Db.Applications.Add(new JobApplication { Id = application, CandidateId = candidate, JobId = draft.Id,
                SubmittedAt = now.AddYears(-2), UpdatedAt = now.AddYears(-2), ConsentVersion = "v1", ConsentedAt = now.AddYears(-2) });
            setup.Db.ApplicationSnapshots.Add(new ApplicationSnapshot { ApplicationId = application, SnapshotVersion = 1,
                CandidateData = "{}", JobData = "{}", ConsentVersion = "v1", ConsentedAt = now.AddYears(-2) });
            setup.Db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = application, NewStatus = ApplicationStatus.Submitted, ActorUserId = user, OccurredAt = now.AddYears(-2) });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal(ApplicationRetentionService.Outcome.NotDue, await new ApplicationRetentionService(session.Db, new TestClock()).PurgeAsync(application));
        await using (var setup = h.Session())
        {
            var app = await setup.Db.Applications.SingleAsync(x => x.Id == application);
            app.Status = ApplicationStatus.Withdrawn; // Missing withdrawal history is never permission to delete.
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal(ApplicationRetentionService.Outcome.Inconsistent, await new ApplicationRetentionService(session.Db, new TestClock()).PurgeAsync(application));
        await using (var setup = h.Session())
        {
            setup.Db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = application,
                PreviousStatus = ApplicationStatus.Submitted, NewStatus = ApplicationStatus.Withdrawn, ActorUserId = user, OccurredAt = now.AddMonths(-12) });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal(ApplicationRetentionService.Outcome.Purged, await new ApplicationRetentionService(session.Db, new TestClock()).PurgeAsync(application));
    }

    // Pause after writes, while the actual transaction and row locks are still open.
    private sealed class PauseAfterSave : SaveChangesInterceptor
    {
        public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (Entered.TrySetResult(true)) await Release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            return result;
        }
    }

    private static async Task AssertBlockedBy(Session monitor, int waitingPid, int blockingPid, Task pending)
    {
        await monitor.Db.Database.OpenConnectionAsync();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline && !pending.IsCompleted)
        {
            await using var command = monitor.Db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT @blocker = ANY(pg_blocking_pids(@waiter))";
            var waiter = command.CreateParameter(); waiter.ParameterName = "waiter"; waiter.Value = waitingPid; command.Parameters.Add(waiter);
            var blocker = command.CreateParameter(); blocker.ParameterName = "blocker"; blocker.Value = blockingPid; command.Parameters.Add(blocker);
            if ((bool)(await command.ExecuteScalarAsync())!) return;
            await Task.Delay(50);
        }
        Assert.Fail("The expected PostgreSQL row-lock wait was not observed.");
    }

    private static async Task<(Guid Job, Guid Application, Guid CandidateUser)> RetentionRaceFixture(DatabaseHarness h, bool alreadyWithdrawn = false)
    {
        var draft = await h.Draft("Retention race developer");
        var user = Guid.NewGuid(); var candidate = Guid.NewGuid(); var application = Guid.NewGuid();
        var now = new TestClock().UtcNow;
        await using var setup = h.Session();
        var published = await setup.Service.TransitionAsync(new(h.Owner, h.Studio, draft.Id, JobLifecycleAction.Publish));
        Assert.True(published.IsSuccess && published.Value.Applied);
        var city = new City { Name = "Raceville", Slug = "raceville", State = "Test State", StateCode = "TS" };
        setup.Db.Cities.Add(city);
        setup.Db.Users.Add(new ApplicationUser { Id = user, AccountType = AccountType.Candidate, UserName = "race@example.com", Email = "race@example.com" });
        await setup.Db.SaveChangesAsync();
        setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidate, UserId = user, CityId = city.Id, FullName = "Candidate", Headline = "Developer" });
        var job = await setup.Db.Jobs.SingleAsync(x => x.Id == draft.Id);
        job.Status = JobStatus.Expired; job.FirstPublishedAt = now.AddYears(-2); job.PublishedAt = now.AddYears(-2);
        job.ExpiresAt = now.AddMonths(-12); job.ApplicationsCount = alreadyWithdrawn ? 0 : 1;
        await setup.Db.SaveChangesAsync();
        setup.Db.Applications.Add(new JobApplication { Id = application, CandidateId = candidate, JobId = draft.Id,
            Status = alreadyWithdrawn ? ApplicationStatus.Withdrawn : ApplicationStatus.Submitted,
            SubmittedAt = now.AddYears(-2), UpdatedAt = now.AddYears(-2), ConsentVersion = "v1", ConsentedAt = now.AddYears(-2) });
        setup.Db.ApplicationSnapshots.Add(new ApplicationSnapshot { ApplicationId = application, SnapshotVersion = 1,
            CandidateData = "{\"private\":\"secret\"}", JobData = "{}", Phone = "1234567890", ConsentVersion = "v1", ConsentedAt = now.AddYears(-2) });
        setup.Db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = application,
            NewStatus = ApplicationStatus.Submitted, ActorUserId = user, OccurredAt = now.AddYears(-2) });
        if (alreadyWithdrawn)
            setup.Db.ApplicationStatusHistory.Add(new ApplicationStatusHistory { Id = Guid.NewGuid(), ApplicationId = application,
                PreviousStatus = ApplicationStatus.Submitted, NewStatus = ApplicationStatus.Withdrawn, ActorUserId = user, OccurredAt = now.AddMonths(-12) });
        await setup.Db.SaveChangesAsync();
        return (draft.Id, application, user);
    }

    [PostgresFact]
    public async Task CandidateSnapshotDeletion_IsOwnerOnlyAtomicAndIdempotent()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h, alreadyWithdrawn: true);
        await using (var session = h.Session())
        {
            var service = new WithdrawnApplicationSnapshotDeletionService(session.Db, new TestClock());
            Assert.True((await service.DeleteAsync(h.Owner, fixture.Application)).IsFailure);
            Assert.True((await service.DeleteAsync(Guid.NewGuid(), fixture.Application)).IsFailure);
        }
        await using (var failing = h.Session(interceptor: new FailAfterSave()))
            await Assert.ThrowsAsync<InjectedFailure>(() => new WithdrawnApplicationSnapshotDeletionService(failing.Db, new TestClock()).DeleteAsync(fixture.CandidateUser, fixture.Application));
        await using (var check = h.Session())
        {
            Assert.True(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
            Assert.Null((await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).SnapshotPurgedAt);
        }
        await using (var session = h.Session())
        {
            var service = new WithdrawnApplicationSnapshotDeletionService(session.Db, new TestClock());
            var deleted = await service.DeleteAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(deleted.IsSuccess && deleted.Value);
            var repeated = await service.DeleteAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(repeated.IsSuccess && !repeated.Value);
        }
        await using (var check = h.Session())
        {
            Assert.False(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
            var app = await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application);
            Assert.NotNull(app.SnapshotPurgedAt); Assert.Equal(ApplicationStatus.Withdrawn, app.Status);
            Assert.Equal("v1", app.ConsentVersion);
            Assert.Equal(2, await check.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == fixture.Application));
            Assert.Single(await check.Db.AuditLogs.Where(x => x.EntityId == fixture.Application.ToString() && x.Action == "application.snapshot_deleted_by_candidate").ToListAsync());
            var detail = await new CandidateApplicationDetailService(check.Db).GetAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(detail.IsSuccess && detail.Value.SnapshotPurged);
        }
    }

    [PostgresFact]
    public async Task AdminSnapshotDeletion_RequiresReviewedOwnedRequestAndIsAtomic()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h, alreadyWithdrawn: true);
        var request = Guid.NewGuid(); var admin = Guid.NewGuid(); var otherRequest = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var role = await setup.Db.Roles.SingleOrDefaultAsync(r => r.NormalizedName == "ADMIN");
            if (role is null) { role = new ApplicationRole { Id = Guid.NewGuid(), Name = "admin", NormalizedName = "ADMIN" }; setup.Db.Roles.Add(role); }
            setup.Db.Users.Add(new ApplicationUser { Id = admin, UserName = "admin-snapshot@example.com", Email = "admin-snapshot@example.com" });
            setup.Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = admin, RoleId = role.Id });
            setup.Db.AuditLogs.AddRange(
                new AuditLog { ActorUserId = fixture.CandidateUser, ActorType = AuditActorType.User, EntityType = "erasure_request", EntityId = request.ToString(), Action = "data.erasure_requested", CreatedAt = new TestClock().UtcNow },
                new AuditLog { ActorUserId = h.Owner, ActorType = AuditActorType.User, EntityType = "erasure_request", EntityId = otherRequest.ToString(), Action = "account.erasure_requested", CreatedAt = new TestClock().UtcNow });
            await setup.Db.SaveChangesAsync();
        }
        await using (var check = h.Session())
        {
            var service = new WithdrawnApplicationSnapshotDeletionService(check.Db, new TestClock());
            Assert.True((await service.DeleteForRequestAsync(admin, request, fixture.Application, "case reference")).IsFailure); // not reviewed
            Assert.True((await service.DeleteForRequestAsync(h.Owner, request, fixture.Application, "case reference")).IsFailure); // not admin
            Assert.True((await service.DeleteForRequestAsync(admin, otherRequest, fixture.Application, "case reference")).IsFailure);
        }
        await using (var setup = h.Session())
        {
            setup.Db.AuditLogs.AddRange(
                new AuditLog { ActorUserId = admin, ActorType = AuditActorType.Admin, EntityType = "erasure_request", EntityId = request.ToString(), Action = "account.erasure_request_reviewed", Reason = "reviewed", CreatedAt = new TestClock().UtcNow },
                new AuditLog { ActorUserId = admin, ActorType = AuditActorType.Admin, EntityType = "erasure_request", EntityId = otherRequest.ToString(), Action = "account.erasure_request_reviewed", Reason = "reviewed", CreatedAt = new TestClock().UtcNow });
            await setup.Db.SaveChangesAsync();
        }
        await using (var mismatch = h.Session())
            Assert.True((await new WithdrawnApplicationSnapshotDeletionService(mismatch.Db, new TestClock()).DeleteForRequestAsync(admin, otherRequest, fixture.Application, "case reference")).IsFailure);
        await using (var failing = h.Session(interceptor: new FailAfterSave()))
            await Assert.ThrowsAsync<InjectedFailure>(() => new WithdrawnApplicationSnapshotDeletionService(failing.Db, new TestClock()).DeleteForRequestAsync(admin, request, fixture.Application, "case reference"));
        await using (var check = h.Session())
        {
            Assert.True(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
            Assert.Null((await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).SnapshotPurgedAt);
            Assert.False(await check.Db.AuditLogs.AnyAsync(x => x.Action == "application.snapshot_deleted_by_admin"));
        }
        await using (var session = h.Session())
        {
            var service = new WithdrawnApplicationSnapshotDeletionService(session.Db, new TestClock());
            var deleted = await service.DeleteForRequestAsync(admin, request, fixture.Application, "case reference");
            Assert.True(deleted.IsSuccess && deleted.Value);
            var repeated = await service.DeleteForRequestAsync(admin, request, fixture.Application, "case reference");
            Assert.True(repeated.IsSuccess && !repeated.Value);
        }
        await using (var check = h.Session())
        {
            Assert.False(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
            Assert.NotNull((await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).SnapshotPurgedAt);
            var audit = Assert.Single(await check.Db.AuditLogs.Where(x => x.Action == "application.snapshot_deleted_by_admin").ToListAsync());
            Assert.Equal(admin, audit.ActorUserId); Assert.Equal("case reference", audit.Reason);
            Assert.Contains(request.ToString(), audit.AfterData!);
            Assert.Equal(2, await check.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == fixture.Application));
        }
    }

    [PostgresFact]
    public async Task CandidateSnapshotDeletion_DoesNotDeleteActiveApplications()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        await using var session = h.Session();
        var result = await new WithdrawnApplicationSnapshotDeletionService(session.Db, new TestClock()).DeleteAsync(fixture.CandidateUser, fixture.Application);
        Assert.True(result.IsFailure);
        Assert.True(await session.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
    }

    [PostgresFact]
    public async Task Retention_RenewalAndDeletion_LockBothOrdersAndRespectWithdrawalDeadline()
    {
        // Real lifecycle renewal holds the same Job lock as retention. The third case checks
        // that renewal does not cancel a separate, already-due withdrawal deadline.
        foreach (var scenario in new[] { (RenewFirst: true, Withdrawn: false), (RenewFirst: false, Withdrawn: false), (RenewFirst: true, Withdrawn: true) })
        {
            await using var h = await DatabaseHarness.Create();
            var fixture = await RetentionRaceFixture(h, scenario.Withdrawn);
            var pause = new PauseAfterSave();
            await using var renewal = h.Session(interceptor: scenario.RenewFirst ? pause : null);
            await using var retention = h.Session(interceptor: scenario.RenewFirst ? null : pause);
            await using var monitor = h.Session();
            await renewal.Db.Database.OpenConnectionAsync(); await retention.Db.Database.OpenConnectionAsync();
            var renewalPid = ((NpgsqlConnection)renewal.Db.Database.GetDbConnection()).ProcessID;
            var retentionPid = ((NpgsqlConnection)retention.Db.Database.GetDbConnection()).ProcessID;
            Task<Result<JobLifecycleOutcome>>? renewTask = null;
            Task<ApplicationRetentionService.Outcome>? purgeTask = null;
            try
            {
                if (scenario.RenewFirst)
                {
                    renewTask = renewal.Service.TransitionAsync(new(h.Owner, h.Studio, fixture.Job, JobLifecycleAction.Renew));
                    await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    purgeTask = new ApplicationRetentionService(retention.Db, new TestClock()).PurgeAsync(fixture.Application);
                    await AssertBlockedBy(monitor, retentionPid, renewalPid, purgeTask);
                }
                else
                {
                    purgeTask = new ApplicationRetentionService(retention.Db, new TestClock()).PurgeAsync(fixture.Application);
                    await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    renewTask = renewal.Service.TransitionAsync(new(h.Owner, h.Studio, fixture.Job, JobLifecycleAction.Renew));
                    await AssertBlockedBy(monitor, renewalPid, retentionPid, renewTask);
                }
            }
            finally { pause.Release.TrySetResult(true); }
            Assert.NotNull(renewTask); Assert.NotNull(purgeTask);
            var renewed = await renewTask!.WaitAsync(TimeSpan.FromSeconds(30));
            var outcome = await purgeTask!.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(renewed.IsSuccess && renewed.Value.Applied, renewed.IsFailure ? renewed.Error.Message : "Renewal rejected.");
            var expected = scenario.RenewFirst && !scenario.Withdrawn ? ApplicationRetentionService.Outcome.NotDue : ApplicationRetentionService.Outcome.Purged;
            Assert.Equal(expected, outcome);
            await using var check = h.Session();
            var job = await check.Db.Jobs.SingleAsync(x => x.Id == fixture.Job);
            Assert.Equal(JobStatus.Active, job.Status); Assert.True(job.ExpiresAt > new TestClock().UtcNow);
            var app = await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application);
            Assert.Equal(expected == ApplicationRetentionService.Outcome.Purged, app.SnapshotPurgedAt.HasValue);
            Assert.Equal(expected != ApplicationRetentionService.Outcome.Purged, await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
            Assert.Equal(expected == ApplicationRetentionService.Outcome.Purged ? 1 : 0,
                await check.Db.AuditLogs.CountAsync(x => x.Action == "application.snapshot_purged" && x.EntityId == fixture.Application.ToString()));
        }
    }

    [PostgresFact]
    public async Task Retention_WithdrawalAndDeletion_LockBothOrders()
    {
        // Withdrawal does not exist as a service yet. This transaction is a test-only model
        // of its required Job-then-application lock order, not proof of a future implementation.
        foreach (var withdrawalFirst in new[] { true, false })
        {
            await using var h = await DatabaseHarness.Create();
            var fixture = await RetentionRaceFixture(h);
            var pause = new PauseAfterSave();
            await using var writer = h.Session();
            await using var retention = h.Session(interceptor: withdrawalFirst ? null : pause);
            await using var monitor = h.Session();
            await writer.Db.Database.OpenConnectionAsync(); await retention.Db.Database.OpenConnectionAsync();
            var writerPid = ((NpgsqlConnection)writer.Db.Database.GetDbConnection()).ProcessID;
            var retentionPid = ((NpgsqlConnection)retention.Db.Database.GetDbConnection()).ProcessID;
            var now = new TestClock().UtcNow;
            var written = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseWriter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Withdraw()
            {
                await using var tx = await writer.Db.Database.BeginTransactionAsync();
                await writer.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM jobs WHERE id = {fixture.Job} FOR UPDATE");
                await writer.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT id FROM applications WHERE id = {fixture.Application} FOR UPDATE");
                await writer.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE applications SET status = 'withdrawn', updated_at = {now} WHERE id = {fixture.Application}");
                await writer.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE jobs SET applications_count = applications_count - 1 WHERE id = {fixture.Job}");
                var historyId = Guid.NewGuid();
                await writer.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO application_status_history (id, application_id, previous_status, new_status, actor_user_id, occurred_at) VALUES ({historyId}, {fixture.Application}, 'submitted', 'withdrawn', {fixture.CandidateUser}, {now})");
                written.TrySetResult(true);
                await releaseWriter.Task.WaitAsync(TimeSpan.FromSeconds(30));
                await tx.CommitAsync();
            }
            Task? withdrawTask = null;
            Task<ApplicationRetentionService.Outcome>? purgeTask = null;
            try
            {
                if (withdrawalFirst)
                {
                    withdrawTask = Withdraw();
                    await written.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    purgeTask = new ApplicationRetentionService(retention.Db, new TestClock()).PurgeAsync(fixture.Application);
                    await AssertBlockedBy(monitor, retentionPid, writerPid, purgeTask);
                }
                else
                {
                    purgeTask = new ApplicationRetentionService(retention.Db, new TestClock()).PurgeAsync(fixture.Application);
                    await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    withdrawTask = Withdraw();
                    await AssertBlockedBy(monitor, writerPid, retentionPid, withdrawTask);
                }
            }
            finally { pause.Release.TrySetResult(true); releaseWriter.TrySetResult(true); }
            Assert.NotNull(withdrawTask); Assert.NotNull(purgeTask);
            await withdrawTask!.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(ApplicationRetentionService.Outcome.Purged, await purgeTask!.WaitAsync(TimeSpan.FromSeconds(30)));
            await using var check = h.Session();
            var app = await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application);
            Assert.Equal(ApplicationStatus.Withdrawn, app.Status); Assert.NotNull(app.SnapshotPurgedAt);
            Assert.False(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
            Assert.Equal(2, await check.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == fixture.Application));
            Assert.Equal(0, (await check.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount);
            Assert.Equal(1, await check.Db.AuditLogs.CountAsync(x => x.Action == "application.snapshot_purged" && x.EntityId == fixture.Application.ToString()));
        }
    }

    [PostgresFact]
    public async Task Withdrawal_EnforcesOwnershipFinalStatusRollbackAndCapacity()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        await using (var setup = h.Session())
        {
            var job = await setup.Db.Jobs.SingleAsync(x => x.Id == fixture.Job);
            job.Status = JobStatus.Full; job.ApplicationCap = 1;
            await setup.Db.SaveChangesAsync();
        }
        await using (var unauthorized = h.Session())
        {
            var denied = await new ApplicationWithdrawalService(unauthorized.Db, new TestClock()).WithdrawAsync(h.Owner, fixture.Application);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.Unavailable", denied.Error.Code);
        }
        var otherUser = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            var cityId = await setup.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.CityId).SingleAsync();
            setup.Db.Users.Add(new ApplicationUser { Id = otherUser, AccountType = AccountType.Candidate, UserName = "other@example.com", Email = "other@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = Guid.NewGuid(), UserId = otherUser, CityId = cityId, FullName = "Other Candidate", Headline = "Developer" });
            await setup.Db.SaveChangesAsync();
        }
        await using (var unauthorized = h.Session())
        {
            var denied = await new ApplicationWithdrawalService(unauthorized.Db, new TestClock()).WithdrawAsync(otherUser, fixture.Application);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.Unavailable", denied.Error.Code);
        }
        await using (var setup = h.Session())
        {
            var user = await setup.Db.Users.SingleAsync(x => x.Id == fixture.CandidateUser);
            user.IsActive = false; await setup.Db.SaveChangesAsync();
        }
        await using (var disabled = h.Session())
        {
            var denied = await new ApplicationWithdrawalService(disabled.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.Unavailable", denied.Error.Code);
        }
        await using (var setup = h.Session())
        {
            var user = await setup.Db.Users.SingleAsync(x => x.Id == fixture.CandidateUser); user.IsActive = true;
            var app = await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application); app.Status = ApplicationStatus.Hired;
            await setup.Db.SaveChangesAsync();
        }
        await using (var hired = h.Session())
        {
            var denied = await new ApplicationWithdrawalService(hired.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.CannotWithdraw", denied.Error.Code);
        }
        await using (var setup = h.Session())
        {
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = ApplicationStatus.Submitted;
            await setup.Db.SaveChangesAsync();
        }
        await using (var failing = h.Session(interceptor: new FailAfterSave()))
            await Assert.ThrowsAsync<InjectedFailure>(() => new ApplicationWithdrawalService(failing.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application));
        await using (var check = h.Session())
        {
            Assert.Equal(ApplicationStatus.Submitted, (await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status);
            Assert.Equal(1, (await check.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount);
            Assert.Equal(1, await check.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == fixture.Application));
        }
        await using var first = h.Session(); await using var second = h.Session();
        var attempts = await Task.WhenAll(
            new ApplicationWithdrawalService(first.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application),
            new ApplicationWithdrawalService(second.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application));
        Assert.All(attempts, x => Assert.True(x.IsSuccess));
        Assert.Single(attempts.Where(x => x.Value.Applied)); Assert.Single(attempts.Where(x => !x.Value.Applied));
        await using (var check = h.Session())
        {
            var job = await check.Db.Jobs.SingleAsync(x => x.Id == fixture.Job);
            Assert.Equal(0, job.ApplicationsCount); Assert.Equal(JobStatus.Full, job.Status);
            Assert.Equal(ApplicationStatus.Withdrawn, (await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status);
            var history = await check.Db.ApplicationStatusHistory.Where(x => x.ApplicationId == fixture.Application).OrderBy(x => x.OccurredAt).ToArrayAsync();
            Assert.Equal(2, history.Length); Assert.Equal(ApplicationStatus.Submitted, history[1].PreviousStatus);
            Assert.Equal(ApplicationStatus.Withdrawn, history[1].NewStatus); Assert.Equal(fixture.CandidateUser, history[1].ActorUserId);
            Assert.True(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
        }
    }

    [PostgresFact]
    public async Task Withdrawal_InconsistentCapacityOrHistoryFailsClosed()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        await using (var setup = h.Session())
        {
            (await setup.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount = 0;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var result = await new ApplicationWithdrawalService(session.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(result.IsFailure); Assert.Equal("Applications.Inconsistent", result.Error.Code);
        }
        await using (var setup = h.Session())
        {
            (await setup.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount = 1;
            var history = await setup.Db.ApplicationStatusHistory.SingleAsync(x => x.ApplicationId == fixture.Application);
            history.NewStatus = ApplicationStatus.Rejected;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var result = await new ApplicationWithdrawalService(session.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(result.IsFailure); Assert.Equal("Applications.Inconsistent", result.Error.Code);
            Assert.Equal(ApplicationStatus.Submitted, (await session.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status);
            Assert.Equal(1, (await session.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount);
        }
    }

    [PostgresFact]
    public async Task Withdrawal_ActualServiceAndRetention_LockBothOrders()
    {
        foreach (var withdrawalFirst in new[] { true, false })
        {
            await using var h = await DatabaseHarness.Create();
            var fixture = await RetentionRaceFixture(h);
            var pause = new PauseAfterSave();
            await using var withdrawal = h.Session(interceptor: withdrawalFirst ? pause : null);
            await using var retention = h.Session(interceptor: withdrawalFirst ? null : pause);
            await using var monitor = h.Session();
            await withdrawal.Db.Database.OpenConnectionAsync(); await retention.Db.Database.OpenConnectionAsync();
            var withdrawalPid = ((NpgsqlConnection)withdrawal.Db.Database.GetDbConnection()).ProcessID;
            var retentionPid = ((NpgsqlConnection)retention.Db.Database.GetDbConnection()).ProcessID;
            Task<Result<HireGameDev.Application.Features.Applications.ApplicationWithdrawalResult>>? withdrawTask = null;
            Task<ApplicationRetentionService.Outcome>? purgeTask = null;
            try
            {
                if (withdrawalFirst)
                {
                    withdrawTask = new ApplicationWithdrawalService(withdrawal.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
                    await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    purgeTask = new ApplicationRetentionService(retention.Db, new TestClock()).PurgeAsync(fixture.Application);
                    await AssertBlockedBy(monitor, retentionPid, withdrawalPid, purgeTask);
                }
                else
                {
                    purgeTask = new ApplicationRetentionService(retention.Db, new TestClock()).PurgeAsync(fixture.Application);
                    await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    withdrawTask = new ApplicationWithdrawalService(withdrawal.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
                    await AssertBlockedBy(monitor, withdrawalPid, retentionPid, withdrawTask);
                }
            }
            finally { pause.Release.TrySetResult(true); }
            Assert.NotNull(withdrawTask); Assert.NotNull(purgeTask);
            var withdrawn = await withdrawTask!.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(withdrawn.IsSuccess && withdrawn.Value.Applied, withdrawn.IsFailure ? withdrawn.Error.Message : "Withdrawal was not applied.");
            Assert.Equal(ApplicationRetentionService.Outcome.Purged, await purgeTask!.WaitAsync(TimeSpan.FromSeconds(30)));
            await using var check = h.Session();
            var app = await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application);
            Assert.Equal(ApplicationStatus.Withdrawn, app.Status); Assert.NotNull(app.SnapshotPurgedAt);
            Assert.False(await check.Db.ApplicationSnapshots.AnyAsync(x => x.ApplicationId == fixture.Application));
            Assert.Equal(2, await check.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == fixture.Application));
            Assert.Equal(0, (await check.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount);
            Assert.Equal(1, await check.Db.AuditLogs.CountAsync(x => x.Action == "application.snapshot_purged" && x.EntityId == fixture.Application.ToString()));
        }
    }

    [PostgresFact]
    public async Task StatusAndWithdrawal_ActualServicesSerializeInBothOrders()
    {
        foreach (var statusFirst in new[] { true, false })
        {
            await using var h = await DatabaseHarness.Create();
            var fixture = await RetentionRaceFixture(h);
            var pause = new PauseAfterSave();
            await using var statusSession = h.Session(interceptor: statusFirst ? pause : null);
            await using var withdrawalSession = h.Session(interceptor: statusFirst ? null : pause);
            await using var monitor = h.Session();
            await statusSession.Db.Database.OpenConnectionAsync(); await withdrawalSession.Db.Database.OpenConnectionAsync();
            var statusPid = ((NpgsqlConnection)statusSession.Db.Database.GetDbConnection()).ProcessID;
            var withdrawalPid = ((NpgsqlConnection)withdrawalSession.Db.Database.GetDbConnection()).ProcessID;
            Task<Result>? statusTask = null;
            Task<Result<ApplicationWithdrawalResult>>? withdrawalTask = null;
            try
            {
                if (statusFirst)
                {
                    statusTask = new StudioApplicationStatusService(statusSession.Db, new TestClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Reviewing);
                    await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    withdrawalTask = new ApplicationWithdrawalService(withdrawalSession.Db, new LaterClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
                    await AssertBlockedBy(monitor, withdrawalPid, statusPid, withdrawalTask);
                }
                else
                {
                    withdrawalTask = new ApplicationWithdrawalService(withdrawalSession.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
                    await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
                    statusTask = new StudioApplicationStatusService(statusSession.Db, new LaterClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Reviewing);
                    await AssertBlockedBy(monitor, statusPid, withdrawalPid, statusTask);
                }
            }
            finally { pause.Release.TrySetResult(true); }
            Assert.NotNull(statusTask); Assert.NotNull(withdrawalTask);
            var status = await statusTask!.WaitAsync(TimeSpan.FromSeconds(30));
            var withdrawn = await withdrawalTask!.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(withdrawn.IsSuccess && withdrawn.Value.Applied);
            if (statusFirst) Assert.True(status.IsSuccess, status.Error.Message);
            else { Assert.True(status.IsFailure); Assert.Equal("Applications.Unavailable", status.Error.Code); }
            await using var check = h.Session();
            Assert.Equal(ApplicationStatus.Withdrawn, (await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status);
            Assert.Equal(0, (await check.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount);
            var history = await check.Db.ApplicationStatusHistory.Where(x => x.ApplicationId == fixture.Application).OrderBy(x => x.OccurredAt).ToArrayAsync();
            Assert.Equal(statusFirst ? 3 : 2, history.Length);
            Assert.Equal(ApplicationStatus.Withdrawn, history[^1].NewStatus);
            Assert.Equal(statusFirst ? ApplicationStatus.Reviewing : ApplicationStatus.Submitted, history[^1].PreviousStatus);
        }
    }

    [PostgresFact]
    public async Task StudioDetail_SeesCommittedWithdrawalAndNeverReadsUncommittedChanges()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var candidate = new CandidateApplicationSnapshot("Snapshot name", "Snapshot headline", default, "Snapshot city", default, 3, null,
            default, false, false, null, null, null, Array.Empty<ApplicationSkillSnapshot>(), Array.Empty<ApplicationExperienceSnapshot>(),
            Array.Empty<ApplicationEducationSnapshot>(), Array.Empty<ApplicationPortfolioSnapshot>(), Array.Empty<ApplicationGameSnapshot>());
        await using (var setup = h.Session())
        {
            var snapshot = await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application);
            snapshot.CandidateData = System.Text.Json.JsonSerializer.Serialize(candidate);
            snapshot.JobData = System.Text.Json.JsonSerializer.Serialize(new JobApplicationSnapshot("Job", "Studio", null, null));
            await setup.Db.SaveChangesAsync();
        }
        var pause = new PauseAfterSave();
        await using var writer = h.Session(interceptor: pause);
        Task<Result<ApplicationWithdrawalResult>>? pending = null;
        try
        {
            pending = new ApplicationWithdrawalService(writer.Db, new TestClock()).WithdrawAsync(fixture.CandidateUser, fixture.Application);
            await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await using var reader = h.Session();
            var beforeCommit = await new StudioApplicantDetailService(reader.Db).GetAsync(h.Owner, fixture.Application).WaitAsync(TimeSpan.FromSeconds(15));
            Assert.True(beforeCommit.IsSuccess, beforeCommit.Error.Message);
            Assert.Null(beforeCommit.Value.Phone);
        }
        finally { pause.Release.TrySetResult(true); }
        Assert.NotNull(pending); Assert.True((await pending!.WaitAsync(TimeSpan.FromSeconds(30))).IsSuccess);
        await using var after = h.Session();
        var unavailable = await new StudioApplicantDetailService(after.Db).GetAsync(h.Owner, fixture.Application);
        Assert.True(unavailable.IsFailure); Assert.Equal("Applications.Unavailable", unavailable.Error.Code);
        Assert.Empty((await new StudioApplicantListService(after.Db).ListAsync(h.Owner, fixture.Job)).Value.Items);
    }

    [PostgresFact]
    public async Task StudioDetail_RechecksCommittedBlockAndMembershipPerRequest()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var candidate = new CandidateApplicationSnapshot("Snapshot name", "Snapshot headline", default, "Snapshot city", default, 3, null,
            default, false, false, null, null, null, Array.Empty<ApplicationSkillSnapshot>(), Array.Empty<ApplicationExperienceSnapshot>(),
            Array.Empty<ApplicationEducationSnapshot>(), Array.Empty<ApplicationPortfolioSnapshot>(), Array.Empty<ApplicationGameSnapshot>());
        Guid candidateId;
        await using (var setup = h.Session())
        {
            candidateId = await setup.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.Id).SingleAsync();
            var snapshot = await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application);
            snapshot.CandidateData = System.Text.Json.JsonSerializer.Serialize(candidate);
            snapshot.JobData = System.Text.Json.JsonSerializer.Serialize(new JobApplicationSnapshot("Job", "Studio", null, null));
            await setup.Db.SaveChangesAsync();
        }
        await using (var blocker = h.Session())
        {
            await using var tx = await blocker.Db.Database.BeginTransactionAsync();
            await blocker.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO candidate_studio_blocks (candidate_id, studio_id) VALUES ({candidateId}, {h.Studio})");
            await using (var reader = h.Session())
            {
                var beforeCommit = await new StudioApplicantDetailService(reader.Db).GetAsync(h.Owner, fixture.Application).WaitAsync(TimeSpan.FromSeconds(15));
                Assert.True(beforeCommit.IsSuccess, beforeCommit.Error.Message);
            }
            await tx.CommitAsync();
        }
        await using (var reader = h.Session())
        {
            var blocked = await new StudioApplicantDetailService(reader.Db).GetAsync(h.Owner, fixture.Application);
            Assert.True(blocked.IsFailure); Assert.Equal("Applications.Unavailable", blocked.Error.Code);
        }
        await using (var setup = h.Session())
        {
            setup.Db.CandidateStudioBlocks.Remove(await setup.Db.CandidateStudioBlocks.SingleAsync());
            (await setup.Db.StudioMembers.SingleAsync(x => x.StudioId == h.Studio && x.UserId == h.Owner)).MemberRole = StudioMemberRole.Viewer;
            await setup.Db.SaveChangesAsync();
        }
        await using (var reader = h.Session())
        {
            var viewer = await new StudioApplicantDetailService(reader.Db).GetAsync(h.Owner, fixture.Application);
            Assert.True(viewer.IsSuccess, viewer.Error.Message); Assert.False(viewer.Value.CanChangeStatus);
        }
        await using (var setup = h.Session())
        {
            setup.Db.StudioMembers.Remove(await setup.Db.StudioMembers.SingleAsync(x => x.StudioId == h.Studio && x.UserId == h.Owner));
            await setup.Db.SaveChangesAsync();
        }
        await using (var reader = h.Session())
        {
            var revoked = await new StudioApplicantDetailService(reader.Db).GetAsync(h.Owner, fixture.Application);
            Assert.True(revoked.IsFailure); Assert.Equal("Applications.Unavailable", revoked.Error.Code);
        }
    }

    [PostgresFact]
    public async Task CandidateApplicationList_PaginatesWithoutReturningOtherCandidates()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var second = await h.Draft("Candidate page second job");
        var third = await h.Draft("Candidate page third job");
        await using (var setup = h.Session())
        {
            var candidateId = await setup.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.Id).SingleAsync();
            var submitted = new TestClock().UtcNow.AddYears(-2);
            foreach (var job in new[] { second.Id, third.Id })
                setup.Db.Applications.Add(new JobApplication { Id = Guid.NewGuid(), CandidateId = candidateId, JobId = job,
                    Status = ApplicationStatus.Submitted, SubmittedAt = submitted, UpdatedAt = submitted });
            await setup.Db.SaveChangesAsync();
        }
        await using var session = h.Session();
        var service = new CandidateApplicationListService(session.Db);
        var first = await service.ListAsync(fixture.CandidateUser, 1, 2);
        var next = await service.ListAsync(fixture.CandidateUser, 2, 2);
        Assert.True(first.IsSuccess && next.IsSuccess);
        Assert.Equal(2, first.Value.Items.Count); Assert.True(first.Value.HasMore);
        Assert.Single(next.Value.Items); Assert.False(next.Value.HasMore);
        Assert.Equal(3, first.Value.Items.Concat(next.Value.Items).Select(x => x.ApplicationId).Distinct().Count());
        Assert.Equal("Applications.InvalidPage", (await service.ListAsync(fixture.CandidateUser, 0, 2)).Error.Code);
        Assert.Equal("Applications.InvalidPage", (await service.ListAsync(fixture.CandidateUser, 1, 101)).Error.Code);
        Assert.Equal("Applications.InvalidPage", (await service.ListAsync(fixture.CandidateUser, int.MaxValue, 100)).Error.Code);
        var other = await service.ListAsync(h.Owner, 1, 2);
        Assert.True(other.IsSuccess); Assert.Empty(other.Value.Items); Assert.False(other.Value.HasMore);
    }

    [PostgresFact]
    public async Task CandidateApplicationList_OnlyReturnsActiveOwnersApplications()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        await using (var session = h.Session())
        {
            var list = new CandidateApplicationListService(session.Db);
            var own = await list.ListAsync(fixture.CandidateUser);
            Assert.True(own.IsSuccess); Assert.Equal(fixture.Application, Assert.Single(own.Value.Items).ApplicationId);
            Assert.Empty((await list.ListAsync(h.Owner)).Value.Items);
            Assert.Empty((await list.ListAsync(Guid.NewGuid())).Value.Items);
        }
        await using (var setup = h.Session())
        {
            (await setup.Db.Users.SingleAsync(x => x.Id == fixture.CandidateUser)).IsActive = false;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Empty((await new CandidateApplicationListService(session.Db).ListAsync(fixture.CandidateUser)).Value.Items);
    }

    [PostgresFact]
    public async Task LegacyMatch_UsesSubmittedProfileCurrentJobAndRechecksAccess()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var profile = new CandidateApplicationSnapshot("Snapshot name", "Developer", default, "Snapshot city", default, 3,
            null, default, true, false, null, null, null,
            new[] { new ApplicationSkillSnapshot("Unity", SkillProficiency.Strong, null, null, true) },
            Array.Empty<ApplicationExperienceSnapshot>(), Array.Empty<ApplicationEducationSnapshot>(),
            Array.Empty<ApplicationPortfolioSnapshot>(), Array.Empty<ApplicationGameSnapshot>());
        await using (var setup = h.Session())
        {
            var skill = new Skill { Name = "Unity", Slug = "legacy-match-unity" };
            setup.Db.Skills.Add(skill); await setup.Db.SaveChangesAsync();
            setup.Db.JobSkills.RemoveRange(await setup.Db.JobSkills.Where(x => x.JobId == fixture.Job).ToListAsync());
            setup.Db.JobSkills.Add(new JobSkill { JobId = fixture.Job, SkillId = skill.Id, IsRequired = true, MinProficiency = SkillProficiency.Working });
            var job = await setup.Db.Jobs.SingleAsync(x => x.Id == fixture.Job); job.MinYears = 2; job.WorkMode = JobWorkMode.Remote;
            var snapshot = await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application);
            snapshot.CandidateData = System.Text.Json.JsonSerializer.Serialize(profile);
            snapshot.JobData = System.Text.Json.JsonSerializer.Serialize(new JobApplicationSnapshot("Job", "Studio", null, null));
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var studio = await new StudioApplicantDetailService(session.Db).GetAsync(h.Owner, fixture.Application);
            var candidate = await new CandidateApplicationDetailService(session.Db).GetAsync(fixture.CandidateUser, fixture.Application);
            Assert.True(studio.IsSuccess && candidate.IsSuccess);
            Assert.Equal(100, studio.Value.CurrentJobFit!.Percentage);
            Assert.Equal(studio.Value.CurrentJobFit.Percentage, candidate.Value.FitScore!.Percentage);
            Assert.True(candidate.Value.UsesCurrentJobRequirements);
            var list = await new StudioApplicantListService(session.Db).ListAsync(h.Owner, fixture.Job);
            Assert.True(list.IsSuccess);
            var card = Assert.Single(list.Value.Items);
            Assert.Equal(studio.Value.CurrentJobFit.Percentage, card.FitScore!.Percentage);
            Assert.True(card.UsesCurrentJobRequirements);
            Assert.Empty((await new StudioApplicantListService(session.Db).ListAsync(Guid.NewGuid(), fixture.Job)).Value.Items);
            Assert.Null(await LegacyApplicationMatch.GetAsync(session.Db, Guid.NewGuid(), fixture.Application, profile,
                new JobApplicationSnapshot("Job", "Studio", null, null), default));
        }
        await using (var setup = h.Session())
        {
            var candidateId = await setup.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.Id).SingleAsync();
            setup.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidateId, StudioId = h.Studio });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Null(await LegacyApplicationMatch.GetAsync(session.Db, h.Owner, fixture.Application, profile,
                new JobApplicationSnapshot("Job", "Studio", null, null), default));
    }

    [PostgresFact]
    public async Task StudioApplicantDetail_RestrictsSnapshotAndPhoneForEveryRequest()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var viewer = Guid.NewGuid(); var outsider = Guid.NewGuid();
        var candidateSnapshot = new CandidateApplicationSnapshot("Snapshot name", "Snapshot headline", default, "Snapshot city",
            default, 3, null, default, false, false, null, null, null,
            Array.Empty<ApplicationSkillSnapshot>(), Array.Empty<ApplicationExperienceSnapshot>(), Array.Empty<ApplicationEducationSnapshot>(),
            Array.Empty<ApplicationPortfolioSnapshot>(), Array.Empty<ApplicationGameSnapshot>());
        await using (var setup = h.Session())
        {
            foreach (var item in new[] { (viewer, "detailviewer"), (outsider, "detailoutsider") })
                setup.Db.Users.Add(new ApplicationUser { Id = item.Item1, AccountType = AccountType.Studio, UserName = item.Item2 + "@example.com", Email = item.Item2 + "@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.StudioMembers.Add(new StudioMember { StudioId = h.Studio, UserId = viewer, MemberRole = StudioMemberRole.Viewer });
            var snapshot = await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application);
            snapshot.Phone = "+14155552671";
            var phoneOwner = await setup.Db.CandidateProfiles.SingleAsync(x => x.UserId == fixture.CandidateUser);
            phoneOwner.Phone = "+14155552671";
            phoneOwner.ShowPhoneToStudios = false;
            snapshot.CandidateData = System.Text.Json.JsonSerializer.Serialize(candidateSnapshot);
            snapshot.JobData = System.Text.Json.JsonSerializer.Serialize(new JobApplicationSnapshot("Snapshot job", "Snapshot studio", null, null));
            await setup.Db.SaveChangesAsync();
        }
        await using (var setup = h.Session())
        {
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = ApplicationStatus.Shortlisted;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Null((await new StudioApplicantDetailService(session.Db).GetAsync(h.Owner, fixture.Application)).Value.Phone);
        await using (var setup = h.Session())
        {
            (await setup.Db.CandidateProfiles.SingleAsync(x => x.UserId == fixture.CandidateUser)).ShowPhoneToStudios = true;
            await setup.Db.SaveChangesAsync();
        }
        foreach (var status in new[] { ApplicationStatus.Submitted, ApplicationStatus.Reviewing, ApplicationStatus.Rejected, ApplicationStatus.Shortlisted, ApplicationStatus.Hired })
        {
            await using (var setup = h.Session())
            {
                (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = status;
                await setup.Db.SaveChangesAsync();
            }
            foreach (var actor in new[] { h.Owner, viewer })
            {
                await using var session = h.Session();
                var result = await new StudioApplicantDetailService(session.Db).GetAsync(actor, fixture.Application);
                Assert.True(result.IsSuccess, result.Error.Message);
                Assert.Equal("Snapshot name", result.Value.Candidate.FullName);
                Assert.Equal(actor == h.Owner, result.Value.CanChangeStatus);
                Assert.Equal("Snapshot job", result.Value.Job.JobTitle);
                Assert.Equal(status is ApplicationStatus.Shortlisted or ApplicationStatus.Hired ? "+14155552671" : null, result.Value.Phone);
            }
        }
        // Revocation affects the existing shortlisted/hired snapshot on the next read.
        await using (var setup = h.Session())
        {
            (await setup.Db.CandidateProfiles.SingleAsync(x => x.UserId == fixture.CandidateUser)).ShowPhoneToStudios = false;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Null((await new StudioApplicantDetailService(session.Db).GetAsync(h.Owner, fixture.Application)).Value.Phone);
        // Changing a number prevents a previously submitted number from being exposed.
        await using (var setup = h.Session())
        {
            var profile = await setup.Db.CandidateProfiles.SingleAsync(x => x.UserId == fixture.CandidateUser);
            profile.Phone = "+442079460123"; profile.ShowPhoneToStudios = true;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Null((await new StudioApplicantDetailService(session.Db).GetAsync(h.Owner, fixture.Application)).Value.Phone);
        foreach (var actor in new[] { outsider, fixture.CandidateUser })
        {
            await using var session = h.Session();
            var result = await new StudioApplicantDetailService(session.Db).GetAsync(actor, fixture.Application);
            Assert.True(result.IsFailure); Assert.Equal("Applications.Unavailable", result.Error.Code);
        }
        await using (var setup = h.Session())
        {
            var candidateId = await setup.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.Id).SingleAsync();
            setup.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidateId, StudioId = h.Studio });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal("Applications.Unavailable", (await new StudioApplicantDetailService(session.Db).GetAsync(viewer, fixture.Application)).Error.Code);
        await using (var setup = h.Session())
        {
            setup.Db.CandidateStudioBlocks.Remove(await setup.Db.CandidateStudioBlocks.SingleAsync());
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = ApplicationStatus.Withdrawn;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal("Applications.Unavailable", (await new StudioApplicantDetailService(session.Db).GetAsync(viewer, fixture.Application)).Error.Code);
        await using (var setup = h.Session())
        {
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = ApplicationStatus.Submitted;
            (await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application)).SnapshotVersion = 99;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal("Applications.Unavailable", (await new StudioApplicantDetailService(session.Db).GetAsync(viewer, fixture.Application)).Error.Code);
        await using (var setup = h.Session())
        {
            var snapshot = await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application);
            snapshot.SnapshotVersion = 1; snapshot.CandidateData = "{}";
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal("Applications.Unavailable", (await new StudioApplicantDetailService(session.Db).GetAsync(viewer, fixture.Application)).Error.Code);
        await using (var setup = h.Session())
        {
            var snapshot = await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application);
            snapshot.CandidateData = System.Text.Json.JsonSerializer.Serialize(candidateSnapshot with { Portfolio = new ApplicationPortfolioSnapshot[] { null! } });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal("Applications.Unavailable", (await new StudioApplicantDetailService(session.Db).GetAsync(viewer, fixture.Application)).Error.Code);
        await using (var setup = h.Session())
        {
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).SnapshotPurgedAt = new TestClock().UtcNow;
            (await setup.Db.ApplicationSnapshots.SingleAsync(x => x.ApplicationId == fixture.Application)).CandidateData = System.Text.Json.JsonSerializer.Serialize(candidateSnapshot);
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Equal("Applications.Unavailable", (await new StudioApplicantDetailService(session.Db).GetAsync(viewer, fixture.Application)).Error.Code);
    }

    [PostgresFact]
    public async Task StudioApplicantList_PaginatesAndRechecksAccess()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var now = new TestClock().UtcNow.AddYears(-2);
        await using (var setup = h.Session())
        {
            var cityId = await setup.Db.Cities.Where(x => x.Slug == "raceville").Select(x => x.Id).SingleAsync();
            for (var i = 0; i < 3; i++)
            {
                var userId = Guid.NewGuid(); var candidateId = Guid.NewGuid(); var applicationId = Guid.NewGuid();
                setup.Db.Users.Add(new ApplicationUser { Id = userId, AccountType = AccountType.Candidate, UserName = $"listpage{i}@example.com", Email = $"listpage{i}@example.com" });
                setup.Db.CandidateProfiles.Add(new CandidateProfile { Id = candidateId, UserId = userId, CityId = cityId, FullName = "Candidate", Headline = "Developer" });
                setup.Db.Applications.Add(new JobApplication { Id = applicationId, CandidateId = candidateId, JobId = fixture.Job,
                    Status = ApplicationStatus.Submitted, SubmittedAt = now, UpdatedAt = now, ConsentVersion = "v1", ConsentedAt = now });
                setup.Db.ApplicationSnapshots.Add(new ApplicationSnapshot { ApplicationId = applicationId, SnapshotVersion = 1,
                    CandidateData = "{}", JobData = "{}", ConsentVersion = "v1", ConsentedAt = now });
            }
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var service = new StudioApplicantListService(session.Db);
            var first = await service.ListAsync(h.Owner, fixture.Job, 1, 2);
            var second = await service.ListAsync(h.Owner, fixture.Job, 2, 2);
            var third = await service.ListAsync(h.Owner, fixture.Job, 3, 2);
            Assert.True(first.IsSuccess && second.IsSuccess && third.IsSuccess);
            Assert.Equal(2, first.Value.Items.Count); Assert.True(first.Value.HasMore);
            Assert.Equal(2, second.Value.Items.Count); Assert.False(second.Value.HasMore);
            Assert.Empty(third.Value.Items); Assert.False(third.Value.HasMore);
            Assert.Equal(4, first.Value.Items.Concat(second.Value.Items).Select(x => x.ApplicationId).Distinct().Count());
            Assert.Equal("Applications.InvalidPage", (await service.ListAsync(h.Owner, fixture.Job, 0, 2)).Error.Code);
            Assert.Equal("Applications.InvalidPage", (await service.ListAsync(h.Owner, fixture.Job, 1, 101)).Error.Code);
            Assert.Equal("Applications.InvalidPage", (await service.ListAsync(h.Owner, fixture.Job, int.MaxValue, 100)).Error.Code);
            var outsider = await service.ListAsync(Guid.NewGuid(), fixture.Job, 2, 2);
            Assert.True(outsider.IsSuccess); Assert.Empty(outsider.Value.Items); Assert.False(outsider.Value.HasMore);
        }
        await using (var setup = h.Session())
        {
            setup.Db.StudioMembers.Remove(await setup.Db.StudioMembers.SingleAsync(x => x.StudioId == h.Studio && x.UserId == h.Owner));
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var afterRevocation = await new StudioApplicantListService(session.Db).ListAsync(h.Owner, fixture.Job, 2, 2);
            Assert.True(afterRevocation.IsSuccess); Assert.Empty(afterRevocation.Value.Items); Assert.False(afterRevocation.Value.HasMore);
        }
    }

    [PostgresFact]
    public async Task StudioApplicantList_FiltersRolesBlocksWithdrawalAndPurgedSnapshots()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var viewer = Guid.NewGuid(); var recruiter = Guid.NewGuid(); var outsider = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            foreach (var item in new[] { (viewer, "listviewer"), (recruiter, "listrecruiter"), (outsider, "listoutsider") })
                setup.Db.Users.Add(new ApplicationUser { Id = item.Item1, AccountType = AccountType.Studio, UserName = item.Item2 + "@example.com", Email = item.Item2 + "@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.StudioMembers.Add(new StudioMember { StudioId = h.Studio, UserId = viewer, MemberRole = StudioMemberRole.Viewer });
            setup.Db.StudioMembers.Add(new StudioMember { StudioId = h.Studio, UserId = recruiter, MemberRole = StudioMemberRole.Recruiter });
            await setup.Db.SaveChangesAsync();
        }
        foreach (var actor in new[] { h.Owner, viewer, recruiter })
        {
            await using var session = h.Session();
            var result = await new StudioApplicantListService(session.Db).ListAsync(actor, fixture.Job);
            Assert.True(result.IsSuccess, result.Error.Message);
            Assert.Equal(fixture.Application, Assert.Single(result.Value.Items).ApplicationId);
        }
        foreach (var actor in new[] { outsider, fixture.CandidateUser })
        {
            await using var session = h.Session();
            var result = await new StudioApplicantListService(session.Db).ListAsync(actor, fixture.Job);
            Assert.True(result.IsSuccess); Assert.Empty(result.Value.Items);
        }
        await using (var setup = h.Session())
        {
            var candidateId = await setup.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.Id).SingleAsync();
            setup.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidateId, StudioId = h.Studio });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Empty((await new StudioApplicantListService(session.Db).ListAsync(viewer, fixture.Job)).Value.Items);
        await using (var setup = h.Session())
        {
            setup.Db.CandidateStudioBlocks.Remove(await setup.Db.CandidateStudioBlocks.SingleAsync());
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = ApplicationStatus.Withdrawn;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Empty((await new StudioApplicantListService(session.Db).ListAsync(viewer, fixture.Job)).Value.Items);
        await using (var setup = h.Session())
        {
            var app = await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application);
            app.Status = ApplicationStatus.Submitted; app.SnapshotPurgedAt = new TestClock().UtcNow;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
            Assert.Empty((await new StudioApplicantListService(session.Db).ListAsync(viewer, fixture.Job)).Value.Items);
    }

    [PostgresFact]
    public async Task StudioApplicationStatus_EnforcesRolesBlocksHistoryAndFinalStates()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        var viewer = Guid.NewGuid(); var recruiter = Guid.NewGuid(); var outsider = Guid.NewGuid();
        await using (var setup = h.Session())
        {
            foreach (var item in new[] { (viewer, "viewer"), (recruiter, "recruiter"), (outsider, "outsider") })
                setup.Db.Users.Add(new ApplicationUser { Id = item.Item1, AccountType = AccountType.Studio, UserName = item.Item2 + "@example.com", Email = item.Item2 + "@example.com" });
            await setup.Db.SaveChangesAsync();
            setup.Db.StudioMembers.Add(new StudioMember { StudioId = h.Studio, UserId = viewer, MemberRole = StudioMemberRole.Viewer });
            setup.Db.StudioMembers.Add(new StudioMember { StudioId = h.Studio, UserId = recruiter, MemberRole = StudioMemberRole.Recruiter });
            await setup.Db.SaveChangesAsync();
        }
        foreach (var actor in new[] { viewer, outsider, fixture.CandidateUser })
        {
            await using var session = h.Session();
            var denied = await new StudioApplicationStatusService(session.Db, new TestClock()).ChangeStatusAsync(actor, fixture.Application, ApplicationStatus.Reviewing);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.Unavailable", denied.Error.Code);
        }
        await using (var setup = h.Session())
        {
            var candidateId = await setup.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.Id).SingleAsync();
            setup.Db.CandidateStudioBlocks.Add(new CandidateStudioBlock { CandidateId = candidateId, StudioId = h.Studio });
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var denied = await new StudioApplicationStatusService(session.Db, new TestClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Reviewing);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.Unavailable", denied.Error.Code);
        }
        await using (var setup = h.Session())
        {
            setup.Db.CandidateStudioBlocks.Remove(await setup.Db.CandidateStudioBlocks.SingleAsync());
            await setup.Db.SaveChangesAsync();
        }
        await using (var failing = h.Session(interceptor: new FailAfterSave()))
            await Assert.ThrowsAsync<InjectedFailure>(() => new StudioApplicationStatusService(failing.Db, new TestClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Reviewing));
        await using (var check = h.Session())
        {
            Assert.Equal(ApplicationStatus.Submitted, (await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status);
            Assert.Equal(1, await check.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == fixture.Application));
        }
        await using (var session = h.Session())
        {
            var invalid = await new StudioApplicationStatusService(session.Db, new TestClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Hired);
            Assert.True(invalid.IsFailure); Assert.Equal("Applications.InvalidTransition", invalid.Error.Code);
            var result = await new StudioApplicationStatusService(session.Db, new TestClock()).ChangeStatusAsync(recruiter, fixture.Application, ApplicationStatus.Shortlisted);
            Assert.True(result.IsSuccess, result.Error.Message);
        }
        await using (var check = h.Session())
        {
            var app = await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application);
            Assert.Equal(ApplicationStatus.Shortlisted, app.Status);
            var history = await check.Db.ApplicationStatusHistory.Where(x => x.ApplicationId == fixture.Application).OrderBy(x => x.OccurredAt).ToArrayAsync();
            Assert.Equal(2, history.Length); Assert.Equal(recruiter, history[1].ActorUserId); Assert.Equal(ApplicationStatus.Shortlisted, history[1].NewStatus);
            Assert.Equal(1, (await check.Db.Jobs.SingleAsync(x => x.Id == fixture.Job)).ApplicationsCount);
        }
        await using (var setup = h.Session())
        {
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = ApplicationStatus.Hired;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var denied = await new StudioApplicationStatusService(session.Db, new TestClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Rejected);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.InvalidTransition", denied.Error.Code);
        }
        await using (var setup = h.Session())
        {
            (await setup.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status = ApplicationStatus.Withdrawn;
            await setup.Db.SaveChangesAsync();
        }
        await using (var session = h.Session())
        {
            var denied = await new StudioApplicationStatusService(session.Db, new TestClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Reviewing);
            Assert.True(denied.IsFailure); Assert.Equal("Applications.Unavailable", denied.Error.Code);
        }
    }

    [PostgresFact]
    public async Task StudioApplicationStatus_BlockCommittedBeforeStatusChangeIsEnforced()
    {
        await using var h = await DatabaseHarness.Create();
        var fixture = await RetentionRaceFixture(h);
        await using var blocker = h.Session(); await using var transition = h.Session(); await using var monitor = h.Session();
        var candidateId = await blocker.Db.CandidateProfiles.Where(x => x.UserId == fixture.CandidateUser).Select(x => x.Id).SingleAsync();
        await using var tx = await blocker.Db.Database.BeginTransactionAsync();
        // The trigger locks the Candidate row until the block transaction commits.
        await blocker.Db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO candidate_studio_blocks (candidate_id, studio_id) VALUES ({candidateId}, {h.Studio})");
        var blockerPid = ((NpgsqlConnection)blocker.Db.Database.GetDbConnection()).ProcessID;
        await transition.Db.Database.OpenConnectionAsync();
        var waitingPid = ((NpgsqlConnection)transition.Db.Database.GetDbConnection()).ProcessID;
        var pending = new StudioApplicationStatusService(transition.Db, new TestClock()).ChangeStatusAsync(h.Owner, fixture.Application, ApplicationStatus.Reviewing);
        try { await AssertBlockedBy(monitor, waitingPid, blockerPid, pending); }
        finally { await tx.CommitAsync(); }
        var result = await pending.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(result.IsFailure); Assert.Equal("Applications.Unavailable", result.Error.Code);
        await using var check = h.Session();
        Assert.Equal(ApplicationStatus.Submitted, (await check.Db.Applications.SingleAsync(x => x.Id == fixture.Application)).Status);
        Assert.Equal(1, await check.Db.ApplicationStatusHistory.CountAsync(x => x.ApplicationId == fixture.Application));
    }

    private sealed class DatabaseHarness : IAsyncDisposable
    {
        private readonly string _admin;
        private readonly string _name = "hgd_test_" + Guid.NewGuid().ToString("N");
        private string Connection => new NpgsqlConnectionStringBuilder(_admin) { Database = _name, Pooling = false }.ConnectionString;
        public Guid Owner { get; } = Guid.NewGuid();
        public Guid Studio { get; } = Guid.NewGuid();
        private int[] _skills = Array.Empty<int>();
        private DatabaseHarness(string admin) => _admin = admin;

        public static async Task<DatabaseHarness> Create()
        {
            var h = new DatabaseHarness(Environment.GetEnvironmentVariable("HGD_TEST_POSTGRES")!);
            await using (var connection = new NpgsqlConnection(h._admin))
            {
                await connection.OpenAsync();
                await using var create = new NpgsqlCommand($"CREATE DATABASE \"{h._name}\"", connection);
                await create.ExecuteNonQueryAsync();
            }
            try
            {
                await using var session = h.Session();
                // Exercise checked-in migrations, constraints and xmin, not EnsureCreated/InMemory.
                await session.Db.Database.MigrateAsync();
                session.Db.Users.Add(new ApplicationUser { Id = h.Owner, AccountType = AccountType.Studio,
                    UserName = "studio@example.com", Email = "studio@example.com" });
                session.Db.StudioProfiles.Add(new StudioProfile { Id = h.Studio, OwnerUserId = h.Owner,
                    Name = "Integration Studio", Slug = "integration-studio", VerificationStatus = StudioVerificationStatus.Verified });
                session.Db.StudioMembers.Add(new StudioMember { StudioId = h.Studio, UserId = h.Owner, MemberRole = StudioMemberRole.Owner });
                var skills = Enumerable.Range(1, 3).Select(i => new Skill { Name = $"Integration Skill {i}", Slug = $"integration-skill-{i}" }).ToArray();
                session.Db.Skills.AddRange(skills);
                await session.Db.SaveChangesAsync();
                h._skills = skills.Select(x => x.Id).ToArray();
                return h;
            }
            catch { await h.DisposeAsync(); throw; }
        }

        public Session Session(JobLifecycleOptions? limits = null, IInterceptor? interceptor = null) => new(Connection, limits, interceptor);
        public async Task<JobSnapshot> Draft(string title)
        {
            await using var session = Session();
            var content = JobPublishRulesTests.Valid() with { Title = title,
                Skills = _skills.Select(id => new JobSkillInput(id, true, SkillProficiency.Working)).ToArray() };
            var result = await session.Service.SaveAsync(new(Owner, Studio, content));
            Assert.True(result.IsSuccess, result.Error.Message);
            return result.Value;
        }
        public async ValueTask DisposeAsync()
        {
            // Only the generated, unique database is ever dropped. Never delete the supplied database.
            await using var connection = new NpgsqlConnection(_admin);
            await connection.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_name}\" WITH (FORCE)", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private sealed class Session : IAsyncDisposable
    {
        public AppDbContext Db { get; }
        public JobLifecycleService Service { get; }
        private readonly MemoryCache _cache = new(new MemoryCacheOptions());
        public Session(string connection, JobLifecycleOptions? limits, IInterceptor? interceptor)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).UseSnakeCaseNamingConvention();
            if (interceptor is not null) options.AddInterceptors(interceptor);
            var clock = new TestClock();
            Db = new(options.Options, clock);
            var policy = Options.Create(limits ?? new JobLifecycleOptions());
            var audit = new NullAudit();
            var checker = new JobPublishChecker(Db, new SettingsService(Db, _cache, audit, clock), new JobDuplicateDetector(Db, clock, policy));
            Service = new(Db, clock, checker, audit, policy);
        }
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); _cache.Dispose(); }
    }
    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);
    }
    private sealed class LaterClock : IClock
    {
        public DateTimeOffset UtcNow => new TestClock().UtcNow.AddSeconds(1);
    }
    private sealed class WorkflowWithdrawalClock : IClock
    {
        public DateTimeOffset UtcNow => new TestClock().UtcNow.AddSeconds(2);
    }
    private sealed class NullAudit : IAuditLogger
    {
        public void Enqueue(AuditLogEntry entry) { }
        public Task LogAsync(AuditLogEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
