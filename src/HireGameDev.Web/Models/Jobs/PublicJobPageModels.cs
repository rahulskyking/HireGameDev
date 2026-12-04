using System.Globalization;
using HireGameDev.Application.Features.Jobs;
using HireGameDev.Application.Features.ReferenceData;
using HireGameDev.Domain.Enums;
using Microsoft.AspNetCore.Http;

namespace HireGameDev.Web.Models.Jobs;

public sealed record PublicJobBrowsePage(PublicJobSearch Search, PublicJobSearchPage? Results,
    IReadOnlyList<CityLookupItem> Cities, IReadOnlyList<SkillLookupItem> Skills,
    string CanonicalUrl, string RegistrationUrl,
    IReadOnlyDictionary<Guid, HireGameDev.Application.Features.Applications.ApplicationFitScore>? FitScores = null,
    bool ShowMatches = false, IReadOnlySet<Guid>? SavedJobIds = null,
    IReadOnlyDictionary<Guid, HireGameDev.Application.Abstractions.Applications.CandidateJobApplicationState>? Applications = null,
    PublicJobCard? FeaturedJob = null);
public sealed record PublicJobDetailPage(PublicJobDetail Job, string CanonicalUrl, string RegistrationUrl, bool? IsSaved = null, HireGameDev.Application.Features.Applications.ApplicationFitScore? FitScore = null, bool ShowFitUnavailable = false, HireGameDev.Application.Abstractions.Applications.CandidateJobApplicationState? Application = null, string? BrowseReturnUrl = null);

public static class PublicJobUi
{
    // Navigation hint only: allow the local job listing, never another host or path.
    public static bool IsSafeBrowseReturnUrl(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 4096 &&
        (value == "/jobs" || value.StartsWith("/jobs?", StringComparison.Ordinal) || value.StartsWith("/jobs#", StringComparison.Ordinal)) &&
        !value.Contains('\\') && !value.Any(char.IsControl);

    public static bool HasFilters(PublicJobSearch search) => !string.IsNullOrWhiteSpace(search.Keyword) ||
        search.StudioId.HasValue || search.Category.HasValue || search.JobType.HasValue || search.WorkMode.HasValue || search.CityId.HasValue ||
        search.ExperienceYears.HasValue || (search.SkillIds?.Count ?? 0) > 0 || search.FresherFriendlyOnly || search.Sort != PublicJobSort.Newest || search.PageSize != 20;
    public static string Type(JobType type) => type switch
    { JobType.FullTime => "Full-time", JobType.PartTime => "Part-time", JobType.Contract => "Contract", _ => "Internship" };
    public static string Category(DisciplineCategory category) => category switch
    { DisciplineCategory.Programming => "Programming", DisciplineCategory.Art => "Art & animation", DisciplineCategory.Design => "Game design", DisciplineCategory.Audio => "Audio", DisciplineCategory.Qa => "Quality assurance", DisciplineCategory.Production => "Production", _ => category.ToString() };
    public static string WorkMode(JobWorkMode mode) => mode switch
    { JobWorkMode.Onsite => "On-site", JobWorkMode.Hybrid => "Hybrid", JobWorkMode.Remote => "Remote", _ => mode.ToString() };
    public static string Salary(PublicJobCard job) => $"₹{Number(job.SalaryMin)}–{Number(job.SalaryMax)} " +
        (job.PayUnit == JobPayUnit.Lpa ? "LPA" : "/ month");
    public static string Experience(PublicJobCard job) => Number(job.MinYears) +
        (job.MaxYears.HasValue ? "–" + Number(job.MaxYears.Value) : "+") + " years";
    private static string Number(decimal number) => number.ToString("0.##", CultureInfo.InvariantCulture);
    public static string PageUrl(PublicJobSearch search, int page, Guid? searchRun = null)
    {
        var values = new List<KeyValuePair<string, string?>>();
        void Add(string name, object? value) { if (value is not null) values.Add(new(name, Convert.ToString(value, CultureInfo.InvariantCulture))); }
        if (!string.IsNullOrWhiteSpace(search.Keyword)) Add("Keyword", search.Keyword.Trim());
        Add("StudioId", search.StudioId); Add("Category", search.Category); Add("JobType", search.JobType); Add("WorkMode", search.WorkMode);
        Add("CityId", search.CityId); Add("ExperienceYears", search.ExperienceYears);
        foreach (var skill in (search.SkillIds ?? Array.Empty<int>()).Distinct().OrderBy(x => x)) Add("SkillIds", skill);
        if (search.FresherFriendlyOnly) Add("FresherFriendlyOnly", "true");
        if (search.Sort != PublicJobSort.Newest) Add("Sort", search.Sort);
        if (search.PageSize != 20) Add("PageSize", search.PageSize);
        if (page > 1) Add("Page", page);
        if (searchRun.HasValue) Add("searchRun", searchRun.Value);
        return "/jobs" + QueryString.Create(values);
    }
}
