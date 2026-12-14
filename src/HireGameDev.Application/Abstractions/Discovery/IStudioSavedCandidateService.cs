using HireGameDev.Application.Common;

namespace HireGameDev.Application.Abstractions.Discovery;

public sealed record StudioSavedCandidatePage(IReadOnlyList<CandidateDiscoveryItem> Items, int Page, bool HasMore);

/// <summary>Studio-private references; does not reveal contact details or create an application.</summary>
public interface IStudioSavedCandidateService
{
    Task<Result<StudioSavedCandidatePage>> ListAsync(Guid actorUserId, Guid studioId, int page, CancellationToken cancellationToken = default);
    Task<Result<bool>> IsSavedAsync(Guid actorUserId, Guid studioId, Guid candidateId, CancellationToken cancellationToken = default);
    Task<Result> SaveAsync(Guid actorUserId, Guid studioId, Guid candidateId, CancellationToken cancellationToken = default);
    Task<Result> RemoveAsync(Guid actorUserId, Guid studioId, Guid candidateId, CancellationToken cancellationToken = default);
}
