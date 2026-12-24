using HireGameDev.Infrastructure.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace HireGameDev.UnitTests.Infrastructure;

public sealed class AccountEmailDeliveryTests
{
    [Fact]
    public async Task SuccessfulSendReturnsTrue()
    {
        Assert.True(await AccountEmailDelivery.TrySendAsync(
            () => Task.CompletedTask, "confirmation", NullLogger.Instance, default));
    }

    [Fact]
    public async Task ProviderFailureReturnsFalse()
    {
        Assert.False(await AccountEmailDelivery.TrySendAsync(
            () => Task.FromException(new HttpRequestException("quota")), "confirmation", NullLogger.Instance, default));
    }

    [Fact]
    public async Task RequestCancellationIsNotSwallowed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AccountEmailDelivery.TrySendAsync(
            () => Task.FromCanceled(cts.Token), "confirmation", NullLogger.Instance, cts.Token));
    }
}
