using HireGameDev.Domain.Enums;

namespace HireGameDev.Web.Portals;

/// <summary>Determines registration type from the served portal and requested page.</summary>
public static class RegistrationRole
{
    public static AccountType Resolve(PortalSite portal, string? type) => portal switch
    {
        PortalSite.Studio => AccountType.Studio,
        PortalSite.Jobs => AccountType.Candidate,
        _ => string.Equals(type, "studio", StringComparison.OrdinalIgnoreCase) ? AccountType.Studio : AccountType.Candidate
    };
}
