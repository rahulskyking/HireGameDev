using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;

namespace HireGameDev.Domain.Rules;

/// <summary>Resolves current compensation without exchange or annualization. Invalid global data fails closed.</summary>
public static class CandidateCurrentSalary
{
    public static SalaryAmount? Resolve(CandidateProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.CurrentSalaryAmount.HasValue || profile.CurrentSalaryCurrency is not null || profile.CurrentSalaryPeriod.HasValue)
            return profile.CurrentSalaryAmount.HasValue && profile.CurrentSalaryPeriod.HasValue &&
                SalaryAmount.TryCreate(profile.CurrentSalaryAmount.Value, profile.CurrentSalaryCurrency, profile.CurrentSalaryPeriod.Value, out var global) ? global : null;
        return profile.CurrentCtcLpa.HasValue && SalaryAmount.TryFromLegacyInr(profile.CurrentCtcLpa.Value, JobPayUnit.Lpa, out var legacy) ? legacy : null;
    }

    public static bool IsValidEntry(decimal? amount, string? currency, SalaryPeriod? period) =>
        amount is null || (amount >= 0m && amount <= 9999999999999999.99m && decimal.Round(amount.Value, 2) == amount &&
            SupportedCurrencies.IsSupportedForNewEntry(currency) && period.HasValue && Enum.IsDefined(period.Value));
}
