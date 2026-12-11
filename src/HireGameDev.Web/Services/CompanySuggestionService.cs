using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace HireGameDev.Web.Services;

// Best-effort suggestions, never a source of employment verification.
public sealed class CompanySuggestionService(IHttpClientFactory clients, ILogger<CompanySuggestionService> logger)
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 300 });
    private readonly SemaphoreSlim _requests = new(2, 2);

    public async Task<string[]> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var key = query.ToLowerInvariant();
        if (_cache.TryGetValue(key, out string[]? cached) && cached is not null) return cached;
        if (!await _requests.WaitAsync(0, cancellationToken)) return [];
        try
        {
            if (_cache.TryGetValue(key, out cached) && cached is not null) return cached;
            var url = "https://www.wikidata.org/w/api.php?action=wbsearchentities&type=item&language=en&format=json&limit=20&search=" + Uri.EscapeDataString(query);
            using var response = await clients.CreateClient("wikidata").GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Wikidata company search returned HTTP {StatusCode}", (int)response.StatusCode);
                return [];
            }
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (!json.RootElement.TryGetProperty("search", out var search) || search.ValueKind != JsonValueKind.Array) return [];
            var results = new List<string>();
            var undescribed = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in search.EnumerateArray())
            {
                if (!item.TryGetProperty("label", out var label) || label.ValueKind != JsonValueKind.String) continue;
                var name = label.GetString();
                if (string.IsNullOrWhiteSpace(name) || name.Length > 160) continue;
                var text = item.TryGetProperty("description", out var description) && description.ValueKind == JsonValueKind.String
                    ? description.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(text) && name.StartsWith(query, StringComparison.OrdinalIgnoreCase) &&
                    item.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() is { } entityId &&
                    entityId.Length is >= 2 and <= 20 && entityId[0] == 'Q' && entityId.Skip(1).All(char.IsAsciiDigit) && undescribed.Count < 5)
                    undescribed.TryAdd(entityId, name);
                var gameCompany =
                    (text.Contains("video game", StringComparison.OrdinalIgnoreCase) || text.Contains("game development", StringComparison.OrdinalIgnoreCase)) &&
                    (text.Contains("company", StringComparison.OrdinalIgnoreCase) || text.Contains("developer", StringComparison.OrdinalIgnoreCase) || text.Contains("publisher", StringComparison.OrdinalIgnoreCase) || text.Contains("studio", StringComparison.OrdinalIgnoreCase));
                // Wikidata descriptions can be stale or describe a company's website rather than its business.
                // Only accept such a result when the full name is an exact match and looks like an organization.
                // These are suggestions, not verified company records or proof of employment.
                var exactOrganizationWebsite = string.Equals(name.Trim(), query.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    text.Contains("website", StringComparison.OrdinalIgnoreCase) &&
                    new[] { " technologies", " technology", " games", " studio", " studios", " software", " limited", " ltd" }
                        .Any(suffix => name.TrimEnd().EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
                if (gameCompany || exactOrganizationWebsite) results.Add(name);
            }
            var claimsComplete = true;
            if (undescribed.Count > 0)
            {
                try
                {
                    var ids = string.Join("|", undescribed.Keys);
                    var claimsUrl = "https://www.wikidata.org/w/api.php?action=wbgetentities&props=claims&format=json&ids=" + Uri.EscapeDataString(ids);
                    using var claimsResponse = await clients.CreateClient("wikidata").GetAsync(claimsUrl, cancellationToken);
                    if (!claimsResponse.IsSuccessStatusCode) claimsComplete = false;
                    else
                    {
                        using var claimsStream = await claimsResponse.Content.ReadAsStreamAsync(cancellationToken);
                        using var claimsJson = await JsonDocument.ParseAsync(claimsStream, cancellationToken: cancellationToken);
                        if (!claimsJson.RootElement.TryGetProperty("entities", out var entities) || entities.ValueKind != JsonValueKind.Object) claimsComplete = false;
                        else foreach (var (entityId, name) in undescribed)
                        {
                            if (entities.TryGetProperty(entityId, out var entity) && entity.TryGetProperty("claims", out var claims) &&
                                HasClaim(claims, "P31", "Q4830453") && HasClaim(claims, "P452", "Q941594")) results.Add(name);
                        }
                    }
                }
                catch (HttpRequestException) { claimsComplete = false; }
                catch (JsonException) { claimsComplete = false; }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { claimsComplete = false; }
            }
            var value = results.Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToArray();
            // Don't cache partial results if the claims lookup failed.
            if (claimsComplete) _cache.Set(key, value, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1), Size = 1 });
            return value;
        }
        catch (HttpRequestException ex) { logger.LogWarning(ex, "Wikidata company search connection failed"); return []; }
        catch (JsonException ex) { logger.LogWarning(ex, "Wikidata company search returned invalid JSON"); return []; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Wikidata company search timed out");
            return [];
        }
        finally { _requests.Release(); }
    }

    private static bool HasClaim(JsonElement claims, string property, string expectedId)
    {
        if (claims.ValueKind != JsonValueKind.Object || !claims.TryGetProperty(property, out var statements) || statements.ValueKind != JsonValueKind.Array) return false;
        foreach (var statement in statements.EnumerateArray())
        {
            if (statement.ValueKind != JsonValueKind.Object ||
                (statement.TryGetProperty("rank", out var rank) && rank.ValueKind == JsonValueKind.String && rank.GetString() == "deprecated") ||
                !statement.TryGetProperty("mainsnak", out var snak) || snak.ValueKind != JsonValueKind.Object ||
                !snak.TryGetProperty("datavalue", out var data) || data.ValueKind != JsonValueKind.Object ||
                !data.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object ||
                !value.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String) continue;
            if (id.GetString() == expectedId) return true;
        }
        return false;
    }
}
