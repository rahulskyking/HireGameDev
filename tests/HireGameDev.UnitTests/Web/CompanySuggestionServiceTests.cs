using System.Net;
using System.Text;
using HireGameDev.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HireGameDev.UnitTests.Web;

public sealed class CompanySuggestionServiceTests
{
    [Fact]
    public async Task ExactCompanyWebsiteName_IsSuggestedDespiteNonGamingDescription()
    {
        var service = CreateService("""{"search":[{"label":"Nazara Technologies","description":"Indian sports website"}]}""");
        Assert.Equal(new[] { "Nazara Technologies" }, await service.SearchAsync("Nazara Technologies", CancellationToken.None));
    }

    [Fact]
    public async Task NonExactCompanyWebsiteName_IsNotSuggested()
    {
        var service = CreateService("""{"search":[{"label":"Nazara Technologies","description":"Indian sports website"}]}""");
        Assert.Empty(await service.SearchAsync("Nazara", CancellationToken.None));
    }

    [Fact]
    public async Task PersonOrPlace_IsNotSuggestedForAnExactMatch()
    {
        var service = CreateService("""{"search":[{"label":"Nazara Technologies","description":"fictional character"}]}""");
        Assert.Empty(await service.SearchAsync("Nazara Technologies", CancellationToken.None));
    }

    [Fact]
    public async Task NormalGameStudio_IsStillSuggested()
    {
        var service = CreateService("""{"search":[{"label":"Ubisoft","description":"French video game company"}]}""");
        Assert.Equal(new[] { "Ubisoft" }, await service.SearchAsync("Ubis", CancellationToken.None));
    }

    [Fact]
    public async Task MissingDescription_GameIndustryBusiness_IsSuggestedFromClaims()
    {
        var search = """{"search":[{"id":"Q16251010","label":"GameEon"}]}""";
        var claims = """{"entities":{"Q16251010":{"claims":{"P31":[{"mainsnak":{"datavalue":{"value":{"id":"Q4830453"}}}}],"P452":[{"mainsnak":{"datavalue":{"value":{"id":"Q941594"}}}}]}}}}""";
        var service = new CompanySuggestionService(new FakeFactory(new HttpClient(new FakeHandler(search, claims))), NullLogger<CompanySuggestionService>.Instance);
        Assert.Equal(new[] { "GameEon" }, await service.SearchAsync("GameE", CancellationToken.None));
    }

    [Fact]
    public async Task MissingDescription_WithoutGameIndustry_IsNotSuggested()
    {
        var search = """{"search":[{"id":"Q16251010","label":"GameEon"}]}""";
        var claims = """{"entities":{"Q16251010":{"claims":{"P31":[{"mainsnak":{"datavalue":{"value":{"id":"Q4830453"}}}}]}}}}""";
        var service = new CompanySuggestionService(new FakeFactory(new HttpClient(new FakeHandler(search, claims))), NullLogger<CompanySuggestionService>.Instance);
        Assert.Empty(await service.SearchAsync("GameEon", CancellationToken.None));
    }

    private static CompanySuggestionService CreateService(string json) =>
        new(new FakeFactory(new HttpClient(new FakeHandler(json))), NullLogger<CompanySuggestionService>.Instance);

    private sealed class FakeFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class FakeHandler(string json, string? claims = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(request.RequestUri!.Query.Contains("wbgetentities") && claims is not null ? claims : json, Encoding.UTF8, "application/json") });
    }
}
