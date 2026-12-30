namespace AFMReforge.App;

/// <summary>Remembers when the screen last asked for alerts, so the program window can show it.</summary>
public sealed class AlertWatch
{
    private long _lastTicks;

    public void Seen() => Interlocked.Exchange(ref _lastTicks, DateTimeOffset.UtcNow.UtcTicks);

    public DateTimeOffset? Last
        => Interlocked.Read(ref _lastTicks) is var ticks && ticks > 0 ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;
}
