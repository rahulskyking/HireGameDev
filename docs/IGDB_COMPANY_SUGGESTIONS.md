# IGDB company suggestions

The provider is disabled by default. Before enabling it, confirm that HireGameDev's use is covered by IGDB/Twitch terms, including commercial use, caching and attribution. The free IGDB API is described as non-commercial; planned paid plans may require an agreement. Do not enable merely because credentials exist.

Configure `Igdb__Enabled=true`, `Igdb__ClientId`, and `Igdb__ClientSecret` through the deployment's secret configuration (or local .NET user secrets). Never commit secrets. Restart the application after changing settings. A Twitch application with IGDB API access is required. Token acquisition is server-side; access tokens are kept in memory and refreshed before expiry. Searches are sent to IGDB and Wikidata; the profile UI discloses this. A custom name always remains available.

Each application instance caches successful query results in memory for 30 minutes and limits its own IGDB request rate. This is not a distributed rate limit: multi-instance deployments must implement shared throttling within IGDB's limits before enabling. Upstream failures return other available sources and are recorded in application logs; results are not proof of employment. Check the provider's current cache and attribution rules before enabling.
