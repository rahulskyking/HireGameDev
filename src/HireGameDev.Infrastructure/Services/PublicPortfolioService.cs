using System.Text.RegularExpressions;
using HireGameDev.Application.Abstractions.Candidates;
using HireGameDev.Application.Abstractions.Storage;
using HireGameDev.Application.Features.Candidates;
using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;
using HireGameDev.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HireGameDev.Infrastructure.Services;

internal sealed class PublicPortfolioService(AppDbContext db, IFileStorageService storage) : IPublicPortfolioService
{
    private const PublicPortfolioFields All = PublicPortfolioFields.Name | PublicPortfolioFields.Headline | PublicPortfolioFields.Photo |
        PublicPortfolioFields.Location | PublicPortfolioFields.About | PublicPortfolioFields.Skills | PublicPortfolioFields.Experience |
        PublicPortfolioFields.Games | PublicPortfolioFields.Portfolio | PublicPortfolioFields.Availability;

    private IQueryable<CandidateProfile> ActiveProfiles() => db.CandidateProfiles.Where(p => p.DeletedAt == null &&
        db.Users.Any(u => u.Id == p.UserId && u.IsActive && u.DeletedAt == null));

    private static PublicPortfolioSettings Settings(CandidateProfile p) =>
        new(p.PublicPortfolioSlug, p.PublicPortfolioPublished, (PublicPortfolioFields)p.PublicPortfolioFields);

    public async Task<PublicPortfolioSettings?> GetSettingsAsync(Guid userId, CancellationToken ct = default)
    {
        var p = await ActiveProfiles().AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        return p is null ? null : Settings(p);
    }

    public async Task<bool> SaveFieldsAsync(Guid userId, PublicPortfolioFields fields, CancellationToken ct = default)
    {
        // A name is mandatory because the permanent readable URL itself contains it.
        if ((fields & ~All) != 0 || !fields.HasFlag(PublicPortfolioFields.Name)) return false;
        var p = await ActiveProfiles().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (p is null) return false;
        if (p.PublicPortfolioSlug is null)
        {
            var name = Regex.Replace(p.FullName.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (name.Length > 40) name = name[..40].TrimEnd('-');
            if (name.Length == 0) name = "developer";
            p.PublicPortfolioSlug = $"{name}-{p.Id:N}";
        }
        p.PublicPortfolioFields = (int)fields;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> SetPublishedAsync(Guid userId, bool published, CancellationToken ct = default)
    {
        var p = await ActiveProfiles().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (p is null || (published && (p.PublicPortfolioSlug is null || ((PublicPortfolioFields)p.PublicPortfolioFields & PublicPortfolioFields.Name) == 0))) return false;
        p.PublicPortfolioPublished = published;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private IQueryable<CandidateProfile> PageQuery() => ActiveProfiles().AsNoTracking()
        .Include(p => p.City).Include(p => p.Skills).ThenInclude(s => s.Skill)
        .Include(p => p.Experiences).Include(p => p.ShippedTitles).Include(p => p.PortfolioLinks).AsSplitQuery();

    public async Task<PublicPortfolioPage?> GetPreviewAsync(Guid userId, CancellationToken ct = default)
    {
        var p = await PageQuery().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        return p is null ? null : Project(p);
    }

    public async Task<PublicPortfolioPage?> GetPublicAsync(string slug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 80) return null;
        var p = await PageQuery().FirstOrDefaultAsync(p => p.PublicPortfolioPublished && p.PublicPortfolioSlug == slug, ct);
        return p is null ? null : Project(p);
    }

    public async Task<StoredObjectReadResult?> OpenPublicPhotoAsync(string slug, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > 80) return null;
        var p = await ActiveProfiles().AsNoTracking().Where(p => p.PublicPortfolioPublished && p.PublicPortfolioSlug == slug &&
            (p.PublicPortfolioFields & (int)PublicPortfolioFields.Photo) != 0).Select(p => p.PhotoPath).FirstOrDefaultAsync(ct);
        return string.IsNullOrWhiteSpace(p) ? null : await storage.OpenReadAsync(p, StorageVisibility.Private, ct);
    }

    private static PublicPortfolioPage Project(CandidateProfile p)
    {
        var f = (PublicPortfolioFields)p.PublicPortfolioFields;
        bool Has(PublicPortfolioFields field) => f.HasFlag(field);
        return new PublicPortfolioPage(p.Id,
            Has(PublicPortfolioFields.Name) ? p.FullName : null,
            Has(PublicPortfolioFields.Headline) ? p.Headline : null,
            Has(PublicPortfolioFields.Photo) && !string.IsNullOrWhiteSpace(p.PhotoPath),
            Has(PublicPortfolioFields.Location) ? p.City?.Name : null,
            Has(PublicPortfolioFields.About) ? p.Bio : null,
            Has(PublicPortfolioFields.Availability) ? p.Availability switch
            {
                CandidateAvailability.ActivelyLooking => "Actively looking",
                CandidateAvailability.OpenToOffers => "Open to offers",
                _ => "Not looking"
            } : null,
            Has(PublicPortfolioFields.Skills) ? p.Skills.Where(s => s.Skill != null).Select(s => s.Skill!.Name).OrderBy(x => x).ToArray() : [],
            Has(PublicPortfolioFields.Experience) ? p.Experiences.OrderByDescending(e => e.StartDate)
                .Select(e => new PublicPortfolioExperience(e.Title, e.CompanyName, e.StartDate, e.EndDate, e.IsCurrent, e.Description)).ToArray() : [],
            Has(PublicPortfolioFields.Games) ? p.ShippedTitles.OrderBy(t => t.SortOrder)
                .Select(t => new PublicPortfolioGame(t.IsNda ? "Confidential project" : t.GameName,
                    t.IsNda && t.HideStudioInPublic ? "Confidential studio" : t.StudioName, t.Role, t.ReleaseYear)).ToArray() : [],
            Has(PublicPortfolioFields.Portfolio) ? p.PortfolioLinks.OrderBy(l => l.SortOrder)
                .Where(l => Uri.TryCreate(l.Url, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))
                .Select(l => new PublicPortfolioLink(string.IsNullOrWhiteSpace(l.Title) ? l.LinkType.ToString() : l.Title, l.Url)).ToArray() : []);
    }
}
