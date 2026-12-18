using System.ComponentModel.DataAnnotations;
using HireGameDev.Web.Models.Candidate;
using Xunit;

namespace HireGameDev.UnitTests.Web;

public sealed class CandidateOnboardingPhoneTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("+919876543210", true)]
    [InlineData("9876543210", false)]
    [InlineData("+123", false)]
    [InlineData("+1234567890123456", false)]
    public void OptionalPhone_UsesInternationalFormat(string? phone, bool valid)
    {
        var input = new Step1BasicsInputModel { Phone = phone };
        var results = new List<ValidationResult>();
        var context = new ValidationContext(input) { MemberName = nameof(input.Phone) };
        Assert.Equal(valid, Validator.TryValidateProperty(phone, context, results));
    }
}
