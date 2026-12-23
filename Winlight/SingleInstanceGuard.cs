namespace Winlight;

/// <summary>
/// Lets one Winlight run per Windows session. A second launch asks the first to show its window and then exits.
/// </summary>
internal sealed class SingleInstanceGuard : IDisposable
{
    private readonly EventWaitHandle _showRequested;
    private readonly Mutex _instanceMarker;
    private RegisteredWaitHandle? _registration;

    private SingleInstanceGuard(EventWaitHandle showRequested, Mutex instanceMarker)
    {
        _showRequested = showRequested;
        _instanceMarker = instanceMarker;
    }

    /// <summary>
    /// Returns null, after signalling the running instance, when there already is one.
    /// </summary>
    public static SingleInstanceGuard? TryAcquire(string name = "Winlight")
    {
        // The event comes first, so a request made while the first instance is still starting is kept until it listens.
        var showRequested = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.ShowRequested");
        var instanceMarker = new Mutex(false, $@"Local\{name}.Instance", out var isFirstInstance);
        if (isFirstInstance)
        {
            return new SingleInstanceGuard(showRequested, instanceMarker);
        }

        showRequested.Set();
        instanceMarker.Dispose();
        showRequested.Dispose();
        return null;
    }

    /// <summary>
    /// Calls back on a background thread each time another launch asks this instance to show itself.
    /// </summary>
    public void OnShowRequested(Action callback)
        => _registration = ThreadPool.RegisterWaitForSingleObject(
            _showRequested,
            (_, _) => callback(),
            state: null,
            Timeout.Infinite,
            executeOnlyOnce: false);

    public void Dispose()
    {
        _registration?.Unregister(null);
        _instanceMarker.Dispose();
        _showRequested.Dispose();
    }
}
