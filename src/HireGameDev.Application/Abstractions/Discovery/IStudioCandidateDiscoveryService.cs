using HireGameDev.Application.Common;
using HireGameDev.Domain.Enums;

namespace HireGameDev.Application.Abstractions.Discovery;

public sealed record CandidateDiscoverySearch
{
    public string? Keyword { get; init; }
    public DisciplineCategory? Category { get; init; }
    public int? CityId { get; init; }
    public int? SkillId { get; init; }
    public decimal? MinimumYears { get; init; }
    public bool RemoteOnly { get; init; }
    public int Page { get; init; } = 1;
}
public sealed record CandidateDiscoveryItem(Guid Id, string Name, string Headline, DisciplineCategory Category,
    SeniorityLevel Seniority, decimal YearsExperience, string? City, CandidateAvailability Availability, bool OpenToRemote);
public sealed record CandidateDiscoveryPage(IReadOnlyList<CandidateDiscoveryItem> Items, int Page, bool HasMore);
public sealed record CandidateDiscoverySkill(string Name, SkillProficiency Proficiency);
public sealed record CandidateDiscoveryExperience(string Company, string Title, DateOnly StartDate, DateOnly? EndDate, bool IsCurrent, string? Description);
public sealed record CandidateDiscoveryEducation(string Institution, string Degree, string? Field, short? StartYear, short? EndYear);
public sealed record CandidateDiscoveryPortfolio(string? Title, PortfolioLinkType LinkType, string Url);
public sealed record CandidateDiscoveryGame(string Name, string Studio, string Role, short? ReleaseYear, string? StoreUrl);
public sealed record CandidateDiscoverySalary(decimal Amount, string Currency, SalaryPeriod Period);
public sealed record CandidateDiscoveryDetail(Guid Id, string Name, string Headline, DisciplineCategory Category,
    SeniorityLevel Seniority, decimal YearsExperience, string? City, CandidateAvailability Availability,
    bool OpenToRemote, bool WillingToRelocate, string? Bio, IReadOnlyList<CandidateDiscoverySkill> Skills)
{
    public CandidateDiscoverySalary? ExpectedSalary { get; init; }
    public IReadOnlyList<CandidateDiscoveryExperience> Experience { get; init; } = [];
    public IReadOnlyList<CandidateDiscoveryEducation> Education { get; init; } = [];
    public IReadOnlyList<CandidateDiscoveryPortfolio> Portfolio { get; init; } = [];
    public IReadOnlyList<CandidateDiscoveryGame> Games { get; init; } = [];
}

// Studio discovery is live, not an application snapshot. Actor and Studio are trusted server values.
public interface IStudioCandidateDiscoveryService
{
    Task<Result<CandidateDiscoveryPage>> SearchAsync(Guid actorUserId, Guid studioId, CandidateDiscoverySearch search, CancellationToken cancellationToken = default);
    Task<Result<CandidateDiscoveryDetail>> GetAsync(Guid actorUserId, Guid studioId, Guid candidateId, CancellationToken cancellationToken = default);
}
