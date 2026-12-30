namespace HireGameDev.Application.Features.Candidates;

[Flags]
public enum PublicPortfolioFields
{
    None = 0, Name = 1, Headline = 2, Photo = 4, Location = 8, About = 16,
    Skills = 32, Experience = 64, Games = 128, Portfolio = 256, Availability = 512
}

public sealed record PublicPortfolioSettings(string? Slug, bool Published, PublicPortfolioFields Fields);
public sealed record PublicPortfolioGame(string Name, string Studio, string Role, short? Year);
public sealed record PublicPortfolioExperience(string Title, string Company, DateOnly Start, DateOnly? End, bool Current, string? Description);
public sealed record PublicPortfolioLink(string Title, string Url);
public sealed record PublicPortfolioPage(Guid CandidateId, string? Name, string? Headline, bool HasPhoto,
    string? Location, string? About, string? Availability, IReadOnlyList<string> Skills,
    IReadOnlyList<PublicPortfolioExperience> Experience, IReadOnlyList<PublicPortfolioGame> Games,
    IReadOnlyList<PublicPortfolioLink> Links);
