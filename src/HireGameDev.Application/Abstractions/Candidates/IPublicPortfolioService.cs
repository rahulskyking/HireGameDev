using HireGameDev.Application.Features.Candidates;
using HireGameDev.Application.Abstractions.Storage;

namespace HireGameDev.Application.Abstractions.Candidates;

public interface IPublicPortfolioService
{
    Task<PublicPortfolioSettings?> GetSettingsAsync(Guid userId, CancellationToken ct = default);
    Task<bool> SaveFieldsAsync(Guid userId, PublicPortfolioFields fields, CancellationToken ct = default);
    Task<bool> SetPublishedAsync(Guid userId, bool published, CancellationToken ct = default);
    Task<PublicPortfolioPage?> GetPreviewAsync(Guid userId, CancellationToken ct = default);
    Task<PublicPortfolioPage?> GetPublicAsync(string slug, CancellationToken ct = default);
    Task<StoredObjectReadResult?> OpenPublicPhotoAsync(string slug, CancellationToken ct = default);
}
