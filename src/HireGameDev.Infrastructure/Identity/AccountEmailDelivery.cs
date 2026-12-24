using Microsoft.Extensions.Logging;

namespace HireGameDev.Infrastructure.Identity;

internal static class AccountEmailDelivery
{
    // Keep an already-created account recoverable and account recovery responses neutral
    // when a provider is unavailable or its quota is exhausted. Do not log message tokens.
    internal static async Task<bool> TrySendAsync(
        Func<Task> send, string purpose, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            await send();
            return true;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Account email failed ({Purpose}); check the email provider and quota.", purpose);
            return false;
        }
    }
}
