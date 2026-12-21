using HireGameDev.Domain.Entities;
using HireGameDev.Domain.Enums;

namespace HireGameDev.Domain.Rules;

/// <summary>
/// Read an expected salary without changing its meaning. Global fields take precedence
/// only when complete and valid. A partial or invalid global value is not treated as a
/// reason to expose a potentially stale legacy amount.
/// </summary>
public static class CandidateExpectedSalary
{
    public static SalaryAmount? Resolve(CandidateProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var hasGlobalData = profile.ExpectedSalaryAmount.HasValue ||
                            profile.ExpectedSalaryCurrency is not null ||
                            profile.ExpectedSalaryPeriod.HasValue;
        if (hasGlobalData)
        {
            if (profile.ExpectedSalaryAmount is not > 0m || !profile.ExpectedSalaryPeriod.HasValue)
                return null;

            return SalaryAmount.TryCreate(profile.ExpectedSalaryAmount.Value, profile.ExpectedSalaryCurrency,
                profile.ExpectedSalaryPeriod.Value, out var global) ? global : null;
        }

        if (profile.ExpectedCtcLpa is not > 0m) return null;
        return SalaryAmount.TryFromLegacyInr(profile.ExpectedCtcLpa.Value, JobPayUnit.Lpa, out var legacy)
            ? legacy : null;
    }
}
