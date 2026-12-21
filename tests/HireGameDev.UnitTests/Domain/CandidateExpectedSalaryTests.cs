using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;
using HireGameDev.Domain.Rules;
using Xunit;

namespace HireGameDev.UnitTests.Domain;

public sealed class CandidateExpectedSalaryTests
{
    [Fact]
    public void LegacyInrLpaIsReadAsInrYearlyWithoutMutatingProfile()
    {
        var profile = new CandidateProfile { ExpectedCtcLpa = 12.5m };
        var salary = CandidateExpectedSalary.Resolve(profile);
        Assert.NotNull(salary);
        Assert.Equal(1_250_000m, salary.Amount);
        Assert.Equal("INR", salary.Currency);
        Assert.Equal(SalaryPeriod.Yearly, salary.Period);
        Assert.Equal(12.5m, profile.ExpectedCtcLpa);
        Assert.Null(profile.ExpectedSalaryAmount);
    }

    [Fact]
    public void GlobalValueWinsWithoutConvertingOrUsingTheLegacyValue()
    {
        var profile = new CandidateProfile { ExpectedCtcLpa = 12m, ExpectedSalaryAmount = 75m,
            ExpectedSalaryCurrency = "USD", ExpectedSalaryPeriod = SalaryPeriod.Hourly };
        var salary = CandidateExpectedSalary.Resolve(profile);
        Assert.NotNull(salary);
        Assert.Equal(75m, salary.Amount);
        Assert.Equal("USD", salary.Currency);
        Assert.Equal(SalaryPeriod.Hourly, salary.Period);
    }

    [Fact]
    public void InvalidOrIncompleteGlobalValueFailsClosedRatherThanShowingStaleLegacyValue()
    {
        var profile = new CandidateProfile { ExpectedCtcLpa = 12m, ExpectedSalaryAmount = 50m };
        Assert.Null(CandidateExpectedSalary.Resolve(profile));
        profile.ExpectedSalaryCurrency = "usd";
        profile.ExpectedSalaryPeriod = SalaryPeriod.Yearly;
        Assert.Null(CandidateExpectedSalary.Resolve(profile));
        profile.ExpectedSalaryCurrency = "USD";
        profile.ExpectedSalaryAmount = 0m;
        Assert.Null(CandidateExpectedSalary.Resolve(profile));
        profile.ExpectedSalaryAmount = 50m;
        profile.ExpectedSalaryPeriod = (SalaryPeriod)999;
        Assert.Null(CandidateExpectedSalary.Resolve(profile));
    }

    [Fact]
    public void MissingExpectationIsNotRepresentedAsZero()
    {
        Assert.Null(CandidateExpectedSalary.Resolve(new CandidateProfile()));
        Assert.Null(CandidateExpectedSalary.Resolve(new CandidateProfile { ExpectedCtcLpa = 0m }));
    }

    [Fact]
    public void PreviouslySupportedCurrencyRemainsReadable()
    {
        var profile = new CandidateProfile { ExpectedSalaryAmount = 100m,
            ExpectedSalaryCurrency = "BGN", ExpectedSalaryPeriod = SalaryPeriod.Monthly };
        Assert.False(SupportedCurrencies.IsSupportedForNewEntry("BGN"));
        Assert.Equal("BGN", CandidateExpectedSalary.Resolve(profile)!.Currency);
    }
}
