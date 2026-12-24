using HireGameDev.Infrastructure.Email;
using Xunit;

namespace HireGameDev.UnitTests.Infrastructure;

public sealed class TransactionalEmailTemplateTests
{
    [Fact]
    public void WrapPreservesEncodedContentAndLinkInsideBrandedEmailFrame()
    {
        const string body = "<p>Hi &lt;Example&gt;</p><a href=\"https://localhost/confirm?code=a&amp;user=b\">Confirm email</a>";
        var result = TransactionalEmailTemplate.Wrap(body);
        Assert.Contains("HireGameDev", result);
        Assert.Contains("role=\"presentation\"", result);
        Assert.Contains("max-width:560px", result);
        Assert.Contains("#7047c7", result);
        Assert.Contains(body, result);
        Assert.DoesNotContain("<script", result, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NullContentIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => TransactionalEmailTemplate.Wrap(null!));
    }
}
