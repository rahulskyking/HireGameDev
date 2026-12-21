using HireGameDev.Domain.Rules;
using Xunit;

namespace HireGameDev.UnitTests.Domain;

public sealed class SupportedCurrenciesTests
{
    [Fact]
    public void CatalogIsUniqueOrderedAndHasRecognizableNames()
    {
        var currencies = SupportedCurrencies.All;
        Assert.True(currencies.Count > 100);
        Assert.Equal(currencies.Count, currencies.Select(x => x.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(currencies.OrderBy(x => x.Code, StringComparer.Ordinal).Select(x => x.Code), currencies.Select(x => x.Code));
        Assert.All(currencies, item =>
        {
            Assert.Matches("^[A-Z]{3}$", item.Code);
            Assert.False(string.IsNullOrWhiteSpace(item.Name));
            Assert.True(SupportedCurrencies.IsSupportedForNewEntry(item.Code));
        });
    }

    [Theory]
    [InlineData("INR", true)]
    [InlineData("USD", true)]
    [InlineData("EUR", true)]
    [InlineData("GBP", true)]
    [InlineData("JPY", true)]
    [InlineData("BGN", false)]
    [InlineData("XXX", false)]
    [InlineData("usd", false)]
    [InlineData(null, false)]
    public void NewEntryValidationUsesExplicitSupportedCodes(string? code, bool supported)
    {
        Assert.Equal(supported, SupportedCurrencies.IsSupportedForNewEntry(code));
    }

    [Fact]
    public void HistoricalCurrencyCanStillBeRepresentedWhenNotCurrentlySupported()
    {
        Assert.True(SalaryAmount.TryCreate(10m, "BGN", HireGameDev.Domain.Enums.SalaryPeriod.Yearly, out var oldSalary));
        Assert.Equal("BGN", oldSalary!.Currency);
        Assert.False(SupportedCurrencies.IsSupportedForNewEntry(oldSalary.Currency));
    }
}
