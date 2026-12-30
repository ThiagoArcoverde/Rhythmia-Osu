namespace Rhythmia.Commands;

/// <summary>Keeps one person from spending the API quota that everybody shares.</summary>
public sealed class UserCooldown(TimeSpan interval, TimeProvider? timeProvider = null)
{
    private const int PruneAt = 1000;
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<ulong, DateTimeOffset> until = new();

    /// <summary>Starts the interval, or returns how long is left of the current one.</summary>
    public TimeSpan? Start(ulong userId)
    {
        var now = clock.GetUtcNow();
        lock (until)
        {
            if (until.TryGetValue(userId, out var end) && end > now)
                return end - now;
            if (until.Count >= PruneAt)
                foreach (var expired in until.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToArray())
                    until.Remove(expired);
            until[userId] = now + interval;
            return null;
        }
    }

    public void Reset(ulong userId)
    {
        lock (until) until.Remove(userId);
    }
}
