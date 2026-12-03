namespace GameTranslatorIT.Server;

/// <summary>Limitatore semplice in memoria, sufficiente per un servizio locale.</summary>
public sealed class RateLimiter
{
    private readonly object _gate = new();
    private readonly Queue<DateTimeOffset> _events = new();
    private readonly int _limit;
    private readonly TimeSpan _window;

    public RateLimiter(int limit, TimeSpan window)
    {
        _limit = Math.Max(1, limit);
        _window = window;
    }

    public bool TryAcquire()
    {
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow;
            while (_events.Count > 0 && now - _events.Peek() > _window)
                _events.Dequeue();

            if (_events.Count >= _limit) return false;
            _events.Enqueue(now);
            return true;
        }
    }

    public void Reset()
    {
        lock (_gate) _events.Clear();
    }

    public TimeSpan RetryAfter
    {
        get
        {
            lock (_gate)
            {
                if (_events.Count == 0) return TimeSpan.Zero;
                var remaining = _window - (DateTimeOffset.UtcNow - _events.Peek());
                return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
            }
        }
    }
}
