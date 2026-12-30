using HireGameDev.Application.Features.Applications;
using HireGameDev.Application.Abstractions.Applications;
using HireGameDev.Domain.Enums;
using Xunit;

namespace HireGameDev.UnitTests.Application;

public sealed class ApplicationFitScoreTests
{
    private static CandidateApplicationSnapshot Candidate(params ApplicationSkillSnapshot[] skills) => new(
        "Candidate", "Developer", default, "City", default, 3, null, default, true, false, null, null, null,
        skills, Array.Empty<ApplicationExperienceSnapshot>(), Array.Empty<ApplicationEducationSnapshot>(),
        Array.Empty<ApplicationPortfolioSnapshot>(), Array.Empty<ApplicationGameSnapshot>());
    private static ApplicationJobSkillSnapshot Requirement(string name) => new(name, SkillProficiency.Working);
    private static ApplicationSkillSnapshot Skill(string name, SkillProficiency level) => new(name, level, null, null, false);
    private static JobApplicationSnapshot Job(ApplicationJobSkillSnapshot[] required, ApplicationJobSkillSnapshot[] preferred,
        decimal? years = 2, JobWorkMode? mode = JobWorkMode.Remote, bool? sameCity = null) =>
        new("Job", "Studio", null, null, required, new(preferred, years, mode, sameCity));

    [Fact]
    public void ScoreUsesWeightedComparableCriteriaAndIsNotAnOutcomePrediction()
    {
        var fit = ApplicationFitScore.Create(Candidate(Skill("Unity", SkillProficiency.Strong), Skill("C#", SkillProficiency.Beginner)),
            Job(new[] { Requirement("Unity") }, new[] { Requirement("C#") }))!;
        Assert.Equal(85, fit.Percentage); // required 45 + preferred 0 + experience 25 + work 15
        Assert.Equal(100, fit.Coverage);
    }

    [Fact]
    public void MissingSkillsEarnNoPointsAndRemainUnknown()
    {
        var fit = ApplicationFitScore.Create(Candidate(Skill("Unity", SkillProficiency.Strong)),
            Job(new[] { Requirement("Unity"), Requirement("C#") }, Array.Empty<ApplicationJobSkillSnapshot>()))!;
        Assert.Equal(74, fit.Coverage); // 62.5 of 85 applicable weight
        Assert.Equal(74, fit.Percentage); // 62.5 earned of 85 applicable weight
        Assert.Null(fit.Criteria.Single(x => x.Label == "Required: C#").Fraction);
    }

    [Fact]
    public void LowCoverageUsesAllApplicableCriteria()
    {
        var fit = ApplicationFitScore.Create(Candidate(), Job(new[] { Requirement("Unity") }, Array.Empty<ApplicationJobSkillSnapshot>()))!;
        Assert.Equal(47, fit.Percentage);
        Assert.True(fit.Coverage < 70);
    }

    [Fact]
    public void ZeroScoreIsDisplayedWithoutAnArtificialMinimum()
    {
        var fit = ApplicationFitScore.Create(Candidate(Skill("Unity", SkillProficiency.Beginner)),
            Job(new[] { Requirement("Unity") }, Array.Empty<ApplicationJobSkillSnapshot>(), years: 5, mode: null))!;
        Assert.Equal(0, fit.Percentage);
        Assert.Equal(100, fit.Coverage);
    }

    [Fact]
    public void UnknownCriteriaEarnNoPoints()
    {
        var fit = ApplicationFitScore.Create(Candidate(),
            Job(new[] { Requirement("Unity") }, Array.Empty<ApplicationJobSkillSnapshot>(), years: null, mode: null))!;
        Assert.Equal(0, fit.Percentage);
        Assert.Equal(0, fit.Coverage);
    }

    [Fact]
    public void DifferentLocationIsUnknownRatherThanAnAutomaticMismatch()
    {
        var fit = ApplicationFitScore.Create(Candidate(Skill("Unity", SkillProficiency.Strong)),
            Job(new[] { Requirement("Unity") }, Array.Empty<ApplicationJobSkillSnapshot>(), mode: JobWorkMode.Onsite, sameCity: false))!;
        Assert.Null(fit.Criteria.Single(x => x.Label == "Work preferences").Fraction);
    }

    [Fact]
    public void ThreeRequiredSkillsAndUnknownLocationUseAllApplicableWeight()
    {
        var fit = ApplicationFitScore.Create(Candidate(Skill("Blender", SkillProficiency.Strong)),
            Job(new[] { Requirement("Blender"), Requirement("Gameplay Programmer"), Requirement("3D Game Animator") },
                Array.Empty<ApplicationJobSkillSnapshot>(), mode: JobWorkMode.Onsite, sameCity: false))!;
        Assert.Equal(47, fit.Percentage); // (15 + 25) / 85
        Assert.Equal(47, fit.Coverage);
        Assert.Equal(2, fit.Criteria.Count(x => x.Label.StartsWith("Required: ") && x.Fraction is null));
    }

    [Fact]
    public void RequiredAndPreferredSkillsShareTheirWeightsAndExtraSkillsDoNotPenalize()
    {
        var candidate = Candidate(Skill("Blender", SkillProficiency.Strong), Skill("Unity", SkillProficiency.Beginner),
            Skill("Photoshop", SkillProficiency.Working), Skill("Extra", SkillProficiency.Working));
        var fit = ApplicationFitScore.Create(candidate, Job(
            new[] { Requirement("Blender"), Requirement("Unity"), Requirement("C#") },
            new[] { Requirement("Photoshop"), Requirement("Unreal") }))!;
        Assert.Equal(63, fit.Percentage); // 62.5 / 100, rounded away from zero
        Assert.Equal(78, fit.Coverage); // 77.5 / 100
        Assert.Equal(0m, fit.Criteria.Single(x => x.Label == "Required: Unity").Fraction);
        Assert.Null(fit.Criteria.Single(x => x.Label == "Required: C#").Fraction);
    }

    [Fact]
    public void NoApplicableCriteriaHasNoScore()
    {
        var fit = ApplicationFitScore.Create(Candidate(), Job(Array.Empty<ApplicationJobSkillSnapshot>(),
            Array.Empty<ApplicationJobSkillSnapshot>(), years: null, mode: null))!;
        Assert.Null(fit.Percentage);
        Assert.Equal(0, fit.Coverage);
    }

    [Fact]
    public void DefaultRecommendationPolicyUsesNewScoreAndUnchangedCoverageThreshold()
    {
        var fit = ApplicationFitScore.Create(Candidate(Skill("Blender", SkillProficiency.Strong)),
            Job(new[] { Requirement("Blender"), Requirement("Gameplay Programmer"), Requirement("3D Game Animator") },
                Array.Empty<ApplicationJobSkillSnapshot>(), mode: JobWorkMode.Onsite, sameCity: false))!;
        Assert.False(RecommendationPolicy.Default.Allows(fit));
        Assert.Equal(60, RecommendationPolicy.Default.MinimumScore);
        Assert.Equal(70, RecommendationPolicy.Default.MinimumCoverage);
    }

    [Fact]
    public void PreviousSnapshotsCannotInventRequirements()
    {
        Assert.Null(ApplicationFitScore.Create(Candidate(), new("Job", "Studio", null, null, Array.Empty<ApplicationJobSkillSnapshot>())));
    }
}
