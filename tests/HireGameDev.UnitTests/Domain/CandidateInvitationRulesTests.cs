using HireGameDev.Domain.Enums;
using HireGameDev.Domain.Rules;
using Xunit;

namespace HireGameDev.UnitTests.Domain;

public sealed class CandidateInvitationRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Send_RequiresWriterVisibleCandidateAndOpenJobWithoutPriorContact()
    {
        bool CanSend(StudioMemberRole role = StudioMemberRole.Recruiter, bool visible = true,
            bool owned = true, JobStatus status = JobStatus.Active, DateTimeOffset? expiry = null,
            bool capacity = true, bool application = false, bool prior = false) =>
            CandidateInvitationRules.CanStudioSend(role, visible, owned, status, expiry ?? Now.AddDays(1), Now, capacity, application, prior);

        Assert.True(CanSend());
        Assert.True(CanSend(role: StudioMemberRole.Owner));
        Assert.False(CanSend(role: StudioMemberRole.Viewer));
        Assert.False(CanSend(role: (StudioMemberRole)99));
        Assert.False(CanSend(visible: false));
        Assert.False(CanSend(owned: false));
        Assert.False(CanSend(status: JobStatus.Paused));
        Assert.False(CanSend(expiry: Now));
        Assert.False(CanSend(capacity: false));
        Assert.False(CanSend(application: true));
        Assert.False(CanSend(prior: true));
        Assert.False(CandidateInvitationRules.CanStudioSend(StudioMemberRole.Owner, true, true, JobStatus.Active, null, Now, true, false, false));
    }

    [Fact]
    public void OnlyPendingInvitationCanBeAnsweredOrWithdrawn()
    {
        foreach (var status in Enum.GetValues<CandidateInvitationStatus>())
        {
            Assert.Equal(status == CandidateInvitationStatus.Pending, CandidateInvitationRules.CanCandidateRespond(status));
            Assert.Equal(status == CandidateInvitationStatus.Pending, CandidateInvitationRules.CanStudioWithdraw(StudioMemberRole.Owner, status));
            Assert.False(CandidateInvitationRules.CanStudioWithdraw(StudioMemberRole.Viewer, status));
        }
        Assert.False(CandidateInvitationRules.CanCandidateRespond((CandidateInvitationStatus)99));
    }
}
