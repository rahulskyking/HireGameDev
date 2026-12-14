using HireGameDev.Domain.Rules;
using Xunit;

namespace HireGameDev.UnitTests.Domain;

public sealed class NotificationRulesTests
{
    [Theory]
    [InlineData(NotificationKind.InvitationReceived, NotificationAudience.Candidate)]
    [InlineData(NotificationKind.ApplicationStatusChanged, NotificationAudience.Candidate)]
    [InlineData(NotificationKind.InvitationResponded, NotificationAudience.Studio)]
    [InlineData(NotificationKind.ApplicationReceived, NotificationAudience.Studio)]
    public void EventsHaveExpectedAudience(NotificationKind kind, NotificationAudience audience) =>
        Assert.Equal(audience, NotificationRules.AudienceFor(kind));

    [Fact]
    public void UnknownEventDoesNotDefaultToAnAudience() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NotificationRules.AudienceFor((NotificationKind)999));
}
