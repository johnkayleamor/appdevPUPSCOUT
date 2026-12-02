namespace appdevPUPSCOUT.Services;

// Simple in-memory 3-per-hour limit for accepted report submissions.
// Duplicate posts are rejected before this is called, so they do not count.
public class ReportSubmissionLimiter
{
    private const int PermitLimit = 3;
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private readonly Dictionary<string, List<DateTime>> _attempts = new();
    private readonly object _lock = new();

    public bool TryAcquire(string key)
    {
        var now = DateTime.UtcNow;

        lock (_lock)
        {
            if (!_attempts.TryGetValue(key, out var times))
            {
                times = new List<DateTime>();
                _attempts[key] = times;
            }

            times.RemoveAll(t => now - t >= Window);
            if (times.Count >= PermitLimit)
            {
                return false;
            }

            times.Add(now);
            return true;
        }
    }
}
