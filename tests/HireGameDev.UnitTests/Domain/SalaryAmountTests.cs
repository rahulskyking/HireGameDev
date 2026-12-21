using HireGameDev.Domain.Enums;
using HireGameDev.Domain.Rules;
using Xunit;

namespace HireGameDev.UnitTests.Domain;

public sealed class SalaryAmountTests
{
    [Fact]
    public void LegacyLpaAndMonthlyInr_PreserveMeaning()
    {
        Assert.True(SalaryAmount.TryFromLegacyInr(10.5m, JobPayUnit.Lpa, out var yearly));
        Assert.Equal(1_050_000m, yearly!.Amount);
        Assert.Equal("INR", yearly.Currency);
        Assert.Equal(SalaryPeriod.Yearly, yearly.Period);
        Assert.True(SalaryAmount.TryFromLegacyInr(50_000m, JobPayUnit.MonthlyInr, out var monthly));
        Assert.Equal(50_000m, monthly!.Amount);
        Assert.Equal(SalaryPeriod.Monthly, monthly.Period);
    }

    [Fact]
    public void InvalidValuesAreRejectedWithoutRoundingOrSilentNormalization()
    {
        Assert.False(SalaryAmount.TryCreate(-1m, "USD", SalaryPeriod.Yearly, out _));
        Assert.False(SalaryAmount.TryCreate(1m, "usd", SalaryPeriod.Yearly, out _));
        Assert.False(SalaryAmount.TryCreate(1m, "US", SalaryPeriod.Yearly, out _));
        Assert.False(SalaryAmount.TryCreate(1m, "U1D", SalaryPeriod.Yearly, out _));
        Assert.False(SalaryAmount.TryCreate(1m, "USD", (SalaryPeriod)999, out _));
        Assert.False(SalaryAmount.TryFromLegacyInr(decimal.MaxValue, JobPayUnit.Lpa, out _));
        Assert.False(SalaryAmount.TryFromLegacyInr(1m, (JobPayUnit)999, out _));
        Assert.True(SalaryAmount.TryCreate(123.456m, "USD", SalaryPeriod.Hourly, out var precise));
        Assert.Equal(123.456m, precise!.Amount);
    }

    [Fact]
    public void ComparisonsRequireSameCurrencyAndPeriod()
    {
        Assert.True(SalaryAmount.TryCreate(50m, "USD", SalaryPeriod.Hourly, out var value));
        Assert.True(SalaryAmount.TryCreate(60m, "USD", SalaryPeriod.Hourly, out var higher));
        Assert.True(SalaryAmount.TryCreate(60m, "INR", SalaryPeriod.Hourly, out var otherCurrency));
        Assert.True(SalaryAmount.TryCreate(60m, "USD", SalaryPeriod.Yearly, out var otherPeriod));
        Assert.True(value!.TryCompare(higher, out var comparison));
        Assert.True(comparison < 0);
        Assert.False(value.TryCompare(otherCurrency, out _));
        Assert.False(value.TryCompare(otherPeriod, out _));
        Assert.False(value.TryCompare(null, out _));
    }
}
