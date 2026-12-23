using Xunit;

namespace Winlight.Tests;

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void TryAcquire_WhileHeld_ReturnsNullAndAsksHolderToShow()
    {
        var name = "Winlight.Tests." + Guid.NewGuid().ToString("N");
        using var showRequested = new ManualResetEventSlim();
        using var first = SingleInstanceGuard.TryAcquire(name);
        Assert.NotNull(first);

        // The second launch may come before the first instance is ready to listen.
        Assert.Null(SingleInstanceGuard.TryAcquire(name));
        first.OnShowRequested(showRequested.Set);

        Assert.True(showRequested.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void TryAcquire_AfterHolderExits_Succeeds()
    {
        var name = "Winlight.Tests." + Guid.NewGuid().ToString("N");
        SingleInstanceGuard.TryAcquire(name)!.Dispose();

        using var next = SingleInstanceGuard.TryAcquire(name);

        Assert.NotNull(next);
    }
}
