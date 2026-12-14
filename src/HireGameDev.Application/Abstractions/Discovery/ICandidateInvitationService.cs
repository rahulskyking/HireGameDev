using HireGameDev.Application.Common;
using HireGameDev.Domain.Rules;

namespace HireGameDev.Application.Abstractions.Discovery;

public sealed record InvitationJobOption(Guid Id, string Title);
public sealed record CandidateInvitationItem(Guid Id, string StudioName, string JobTitle, string JobSlug, CandidateInvitationStatus Status, DateTimeOffset SentAt, bool JobAvailable);
public sealed record StudioInvitationItem(string JobTitle, CandidateInvitationStatus Status, DateTimeOffset SentAt);
public interface ICandidateInvitationService
{
    Task<Result<IReadOnlyList<InvitationJobOption>>> GetEligibleJobsAsync(Guid actor, Guid studioId, Guid candidateId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<StudioInvitationItem>>> GetStudioHistoryAsync(Guid actor, Guid studioId, Guid candidateId, CancellationToken ct = default);
    Task<Result> SendAsync(Guid actor, Guid studioId, Guid candidateId, Guid jobId, CancellationToken ct = default);
    Task<Result<IReadOnlyList<CandidateInvitationItem>>> GetInboxAsync(Guid actor, CancellationToken ct = default);
    Task<Result> RespondAsync(Guid actor, Guid invitationId, CandidateInvitationStatus response, CancellationToken ct = default);
}
