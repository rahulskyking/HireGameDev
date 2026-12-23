using HireGameDev.Domain.Enums;
using HireGameDev.Web.Portals;
using Xunit;

namespace HireGameDev.UnitTests.Web;

public sealed class RegistrationRoleTests
{
    [Theory]
    [InlineData(PortalSite.Landing, null, AccountType.Candidate)]
    [InlineData(PortalSite.Landing, "candidate", AccountType.Candidate)]
    [InlineData(PortalSite.Landing, "studio", AccountType.Studio)]
    [InlineData(PortalSite.Landing, "STUDIO", AccountType.Studio)]
    [InlineData(PortalSite.Landing, "unknown", AccountType.Candidate)]
    [InlineData(PortalSite.Jobs, "studio", AccountType.Candidate)]
    [InlineData(PortalSite.Studio, "candidate", AccountType.Studio)]
    public void RoleIsChosenByPortalAndRegistrationPage(PortalSite portal, string? type, AccountType expected)
    {
        Assert.Equal(expected, RegistrationRole.Resolve(portal, type));
    }
}
