using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace HireGameDev.Web.Services;

// Optional IGDB provider. Credentials and tokens stay on the server.
public sealed class IgdbCompanySuggestionService(IHttpClientFactory clients, IConfiguration configuration, ILogger<IgdbCompanySuggestionService> logger)
{
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 300 });
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private readonly SemaphoreSlim _queryLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpiresAt;
    private DateTimeOffset _nextQueryAt;

    public async Task<string[]> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var id = configuration["Igdb:ClientId"];
        var secret = configuration["Igdb:ClientSecret"];
        if (!configuration.GetValue<bool>("Igdb:Enabled"))
        {
            logger.LogDebug("IGDB company suggestions are disabled");
            return [];
        }
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(secret))
        {
            logger.LogWarning("IGDB company suggestions are enabled but credentials are not configured");
            return [];
        }
        var key = query.ToLowerInvariant();
        if (_cache.TryGetValue(key, out string[]? cached) && cached is not null) return cached;
        // Bound the queue and rate per instance. Results remain optional under load.
        if (!await _queryLock.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken)) return [];
        try
        {
            if (_cache.TryGetValue(key, out cached) && cached is not null) return cached;
            var token = await GetTokenAsync(id, secret, cancellationToken);
            if (token is null) return [];
            var delay = _nextQueryAt - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.FromSeconds(2)) return [];
            if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken);
            _nextQueryAt = DateTimeOffset.UtcNow.AddMilliseconds(300);
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.igdb.com/v4/companies");
            request.Headers.Add("Client-ID", id);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            // Apicalypse strings must not permit query-language injection.
            var escaped = query.Replace("\\", "\\\\").Replace("\"", "\\\"");
            request.Content = new StringContent($"search \"{escaped}\"; fields name; limit 15;", Encoding.UTF8, "text/plain");
            using var response = await clients.CreateClient("igdb").SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                await _tokenLock.WaitAsync(cancellationToken);
                try { if (_token == token) { _token = null; _tokenExpiresAt = default; } }
                finally { _tokenLock.Release(); }
            }
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter?.Delta ??
                    (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(30);
                _nextQueryAt = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(retry.TotalSeconds, 1, 300));
            }
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("IGDB company search returned HTTP {StatusCode}", (int)response.StatusCode);
                return [];
            }
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (json.RootElement.ValueKind != JsonValueKind.Array) return [];
            var names = new List<string>();
            foreach (var item in json.RootElement.EnumerateArray())
                if (item.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String && name.GetString() is { Length: > 0 and <= 160 } value && !string.IsNullOrWhiteSpace(value)) names.Add(value);
            var result = names.Distinct(StringComparer.OrdinalIgnoreCase).Take(15).ToArray();
            // Avoid holding an empty upstream result for half an hour while the catalogue changes.
            if (result.Length > 0)
                _cache.Set(key, result, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30), Size = 1 });
            else logger.LogDebug("IGDB company search returned no matches");
            return result;
        }
        catch (HttpRequestException ex) { logger.LogWarning(ex, "IGDB company search connection failed"); return []; }
        catch (JsonException ex) { logger.LogWarning(ex, "IGDB company search returned invalid JSON"); return []; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { logger.LogWarning("IGDB company search timed out"); return []; }
        finally { _queryLock.Release(); }
    }

    private async Task<string?> GetTokenAsync(string id, string secret, CancellationToken cancellationToken)
    {
        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_token is not null && _tokenExpiresAt > DateTimeOffset.UtcNow) return _token;
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = id, ["client_secret"] = secret, ["grant_type"] = "client_credentials"
            });
            using var response = await clients.CreateClient("igdb").PostAsync("https://id.twitch.tv/oauth2/token", content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("IGDB authentication returned HTTP {StatusCode}", (int)response.StatusCode);
                return null;
            }
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (!json.RootElement.TryGetProperty("access_token", out var token) || token.ValueKind != JsonValueKind.String ||
                !json.RootElement.TryGetProperty("expires_in", out var expires) || !expires.TryGetInt32(out var seconds) || seconds <= 60) return null;
            _token = token.GetString();
            _tokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(seconds - 60);
            return _token;
        }
        finally { _tokenLock.Release(); }
    }
}
