using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;
using HireGameDev.Domain.Rules;
using Xunit;

namespace HireGameDev.UnitTests.Domain;

public sealed class CandidateCurrentSalaryTests
{
    [Fact]
    public void Resolve_PreservesLegacyAndFailsClosedForPartialGlobalData()
    {
        var profile = new CandidateProfile { CurrentCtcLpa = 12.34m };
        var legacy = CandidateCurrentSalary.Resolve(profile)!;
        Assert.Equal(1234000m, legacy.Amount);
        Assert.Equal("INR", legacy.Currency);
        Assert.Equal(SalaryPeriod.Yearly, legacy.Period);
        profile.CurrentSalaryAmount = 0m;
        Assert.Null(CandidateCurrentSalary.Resolve(profile));
        profile.CurrentSalaryCurrency = "USD";
        profile.CurrentSalaryPeriod = SalaryPeriod.Hourly;
        Assert.Equal(0m, CandidateCurrentSalary.Resolve(profile)!.Amount);
    }

    [Fact]
    public void EntryValidation_RejectsUnsupportedInvalidOrOverpreciseValues()
    {
        Assert.True(CandidateCurrentSalary.IsValidEntry(null, null, null));
        Assert.True(CandidateCurrentSalary.IsValidEntry(0m, "USD", SalaryPeriod.Monthly));
        Assert.False(CandidateCurrentSalary.IsValidEntry(-1m, "USD", SalaryPeriod.Monthly));
        Assert.False(CandidateCurrentSalary.IsValidEntry(1.001m, "USD", SalaryPeriod.Monthly));
        Assert.False(CandidateCurrentSalary.IsValidEntry(1m, "XXX", SalaryPeriod.Monthly));
        Assert.False(CandidateCurrentSalary.IsValidEntry(1m, "USD", (SalaryPeriod)999));
    }
}
