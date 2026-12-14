using HireGameDev.Domain.Enums;

namespace HireGameDev.Domain.Rules;

/// <summary>
/// Pure decisions for unsolicited job invitations. These are not authorization or
/// persistence: callers must read current permissions, visibility, blocks and job state,
/// enforce abuse limits and duplicate prevention atomically, and recheck on every action.
/// An invitation never creates an application or grants access to contact information.
/// </summary>
public static class CandidateInvitationRules
{
    public static bool CanStudioSend(
        StudioMemberRole role,
        bool profileCurrentlyVisible,
        bool jobBelongsToStudio,
        JobStatus jobStatus,
        DateTimeOffset? jobExpiresAt,
        DateTimeOffset now,
        bool jobHasCapacity,
        bool hasExistingApplication,
        bool hasPreviousInvitation) =>
        (role is StudioMemberRole.Owner or StudioMemberRole.Recruiter) &&
        profileCurrentlyVisible && jobBelongsToStudio && jobStatus == JobStatus.Active &&
        jobExpiresAt.HasValue && jobExpiresAt.Value > now && jobHasCapacity &&
        !hasExistingApplication && !hasPreviousInvitation;

    public static bool CanCandidateRespond(CandidateInvitationStatus status) => status == CandidateInvitationStatus.Pending;

    public static bool CanStudioWithdraw(StudioMemberRole role, CandidateInvitationStatus status) =>
        (role is StudioMemberRole.Owner or StudioMemberRole.Recruiter) && status == CandidateInvitationStatus.Pending;
}

/// <summary>Separate from application and shortlist status.</summary>
public enum CandidateInvitationStatus
{
    Pending = 0,
    Interested = 1,
    Declined = 2,
    Withdrawn = 3
}
