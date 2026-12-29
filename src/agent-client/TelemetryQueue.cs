namespace iWebIT.SecureBrowser.AgentClient;

public sealed class TelemetryEventQueue
{
    private readonly object _gate = new();
    private readonly int _capacity;
    private readonly Queue<BrowserEvent> _events = new();
    private readonly HashSet<string> _eventIds = new(StringComparer.Ordinal);

    public TelemetryEventQueue(int capacity = 2048)
    {
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity));

        _capacity = capacity;
    }

    public int Count
    {
        get
        {
            lock (_gate)
                return _events.Count;
        }
    }

    public bool Enqueue(BrowserEvent browserEvent)
    {
        ArgumentNullException.ThrowIfNull(browserEvent);

        if (string.IsNullOrWhiteSpace(browserEvent.EventId))
            throw new ArgumentException("EventId obrigatório.", nameof(browserEvent));

        lock (_gate)
        {
            if (_eventIds.Contains(browserEvent.EventId))
                return false;

            if (_events.Count >= _capacity)
                return false;

            _events.Enqueue(browserEvent);
            _eventIds.Add(browserEvent.EventId);
            return true;
        }
    }

    public IReadOnlyList<BrowserEvent> PeekBatch(int maximum)
    {
        if (maximum < 1)
            throw new ArgumentOutOfRangeException(nameof(maximum));

        lock (_gate)
            return _events.Take(maximum).ToArray();
    }

    public void Acknowledge(IEnumerable<BrowserEvent> acknowledgedEvents)
    {
        ArgumentNullException.ThrowIfNull(acknowledgedEvents);

        var acknowledgedIds = acknowledgedEvents
            .Where(item => item is not null)
            .Select(item => item.EventId)
            .ToHashSet(StringComparer.Ordinal);

        if (acknowledgedIds.Count == 0)
            return;

        lock (_gate)
        {
            while (_events.Count > 0 &&
                   acknowledgedIds.Contains(_events.Peek().EventId))
            {
                var removed = _events.Dequeue();
                _eventIds.Remove(removed.EventId);
            }
        }
    }
}

public sealed record TelemetryNavigationOptions(
    int PolicyVersion,
    string BrowserVersion,
    string? UserName = null);

public static class TelemetryEventFactory
{
    public static BrowserEvent CreateNavigationEvent(
        string rawUrl,
        NavigationResult decision,
        TelemetryNavigationOptions options,
        DateTimeOffset occurredAt,
        string? eventId = null)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(options);

        Uri? uri = null;
        if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme == Uri.UriSchemeHttp ||
             parsed.Scheme == Uri.UriSchemeHttps))
        {
            uri = parsed;
        }

        return new BrowserEvent(
            eventId ?? Guid.NewGuid().ToString("N"),
            "navigation",
            occurredAt,
            uri?.Host.TrimEnd('.').ToLowerInvariant(),
            decision.Decision.ToString().ToLowerInvariant(),
            options.PolicyVersion,
            options.BrowserVersion,
            options.UserName);
    }
}
