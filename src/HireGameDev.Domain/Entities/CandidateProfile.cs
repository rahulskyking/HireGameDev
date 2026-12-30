using HireGameDev.Domain.Common;
using HireGameDev.Domain.Enums;

namespace HireGameDev.Domain.Entities;

public sealed class CandidateProfile : IAuditableEntity, ISoftDeletable
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    // Independent, explicit opt-in for public portfolio sharing.
    public string? PublicPortfolioSlug { get; set; }
    public bool PublicPortfolioPublished { get; set; }
    public int PublicPortfolioFields { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string Headline { get; set; } = string.Empty;

    public DisciplineCategory PrimaryCategory { get; set; } = DisciplineCategory.Programming;

    public string? PhotoPath { get; set; }

    /// <summary>
    /// E.164 formatted optional phone number. It is hidden by default and never disclosed in discovery.
    /// </summary>
    public string? Phone { get; set; }

    public DateTimeOffset? PhoneVerifiedAt { get; set; }

    /// <summary>Opt-in for sharing the submitted phone with an authorized studio after shortlist or hire.</summary>
    public bool ShowPhoneToStudios { get; set; }

    public int CityId { get; set; }

    public City? City { get; set; }

    public SeniorityLevel Seniority { get; set; } = SeniorityLevel.Fresher;

    public decimal YearsExperience { get; set; }

    /// <summary>
    /// Optional current compensation in INR Lakhs Per Annum. Never shown to studios unless ShowCurrentCtc is true.
    /// </summary>
    public decimal? CurrentCtcLpa { get; set; }

    public decimal? CurrentSalaryAmount { get; set; }
    public string? CurrentSalaryCurrency { get; set; }
    public SalaryPeriod? CurrentSalaryPeriod { get; set; }

    public bool ShowCurrentCtc { get; set; }

    /// <summary>
    /// Expected compensation in INR Lakhs Per Annum (> 0). Nullable on Step 1-4 onboarding drafts; required in Step 5.
    /// </summary>
    public decimal? ExpectedCtcLpa { get; set; }

    // Reserved for the global salary rollout. Legacy INR/LPA remains authoritative
    // until all writers, snapshots and authorized studio reads switch together.
    public decimal? ExpectedSalaryAmount { get; set; }
    public string? ExpectedSalaryCurrency { get; set; }
    public SalaryPeriod? ExpectedSalaryPeriod { get; set; }

    /// <summary>
    /// Notice period in days (0, 15, 30, 45, 60, 90). Nullable on Step 1-4 onboarding drafts; required in Step 5.
    /// </summary>
    public short? NoticePeriodDays { get; set; }

    public bool OpenToRemote { get; set; }

    public bool WillingToRelocate { get; set; }

    public CandidateAvailability Availability { get; set; } = CandidateAvailability.ActivelyLooking;

    public string? Bio { get; set; }

    public short Completeness { get; set; }

    /// <summary>
    /// Tracks highest onboarding wizard step reached (1..5).
    /// </summary>
    public short OnboardingStep { get; set; } = 1;

    public bool IsDiscoverable { get; set; } = true;

    public DateTimeOffset? BoostedUntil { get; set; }

    public DateTimeOffset LastActiveAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<CandidateSkill> Skills { get; set; } = new List<CandidateSkill>();

    public ICollection<CandidateExperience> Experiences { get; set; } = new List<CandidateExperience>();

    public ICollection<CandidateEducation> Education { get; set; } = new List<CandidateEducation>();

    public ICollection<ShippedTitle> ShippedTitles { get; set; } = new List<ShippedTitle>();

    public ICollection<PortfolioLink> PortfolioLinks { get; set; } = new List<PortfolioLink>();
}
