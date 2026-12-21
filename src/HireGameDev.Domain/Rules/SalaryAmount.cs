using HireGameDev.Domain.Enums;

namespace HireGameDev.Domain.Rules;

/// <summary>
/// A monetary amount with its original currency and period. This type does not perform
/// currency conversion or estimate hours worked. Currency syntax validation is not an
/// active-currency catalog: callers must additionally check their supported catalog.
/// </summary>
public sealed record SalaryAmount
{
    private SalaryAmount(decimal amount, string currency, SalaryPeriod period)
    {
        Amount = amount;
        Currency = currency;
        Period = period;
    }

    public decimal Amount { get; }
    public string Currency { get; }
    public SalaryPeriod Period { get; }

    public static bool TryCreate(decimal amount, string? currency, SalaryPeriod period, out SalaryAmount? result)
    {
        result = null;
        if (amount < 0 || currency is null || currency.Length != 3 ||
            currency.Any(c => c is < 'A' or > 'Z') || !Enum.IsDefined(period))
            return false;

        result = new SalaryAmount(amount, currency, period);
        return true;
    }

    /// <summary>Convert only the representation of existing INR salaries, without exchange rates.</summary>
    public static bool TryFromLegacyInr(decimal amount, JobPayUnit unit, out SalaryAmount? result)
    {
        result = null;
        if (amount < 0) return false;
        try
        {
            return unit switch
            {
                JobPayUnit.Lpa => TryCreate(checked(amount * 100_000m), "INR", SalaryPeriod.Yearly, out result),
                JobPayUnit.MonthlyInr => TryCreate(amount, "INR", SalaryPeriod.Monthly, out result),
                _ => false
            };
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    /// <summary>Compare only identical currencies and periods. False means not comparable.</summary>
    public bool TryCompare(SalaryAmount? other, out int comparison)
    {
        comparison = 0;
        if (other is null || Currency != other.Currency || Period != other.Period) return false;
        comparison = Amount.CompareTo(other.Amount);
        return true;
    }
}
