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
            foreach (var item in search.EnumerateArray())
            {
                if (!item.TryGetProperty("label", out var label) || !item.TryGetProperty("description", out var description)) continue;
                var name = label.GetString();
                var text = description.GetString() ?? "";
                // Search is general-purpose; descriptions are a conservative heuristic, not a guarantee.
                if (string.IsNullOrWhiteSpace(name) || name.Length > 160 ||
                    !(text.Contains("video game", StringComparison.OrdinalIgnoreCase) || text.Contains("game development", StringComparison.OrdinalIgnoreCase)) ||
                    !(text.Contains("company", StringComparison.OrdinalIgnoreCase) || text.Contains("developer", StringComparison.OrdinalIgnoreCase) || text.Contains("publisher", StringComparison.OrdinalIgnoreCase) || text.Contains("studio", StringComparison.OrdinalIgnoreCase))) continue;
                results.Add(name);
            }
            var value = results.Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToArray();
            _cache.Set(key, value, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1), Size = 1 });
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
}
