using System.Diagnostics;

namespace Zenith.Core.Diagnostics;

public readonly record struct DeviceActivitySnapshot(
    long TotalX,
    long TotalY,
    long ReportCount,
    int LastX,
    int LastY,
    long LastTimestampTicks);

/// <summary>
/// Lock-free per-device counters updated on the raw-input thread.
/// The UI reads snapshots on a slower timer, so rendering never blocks input.
/// </summary>
public sealed class DeviceActivityStats
{
    private long _totalX;
    private long _totalY;
    private long _reportCount;
    private int _lastX;
    private int _lastY;
    private long _lastTimestampTicks;

    public void Add(int deltaX, int deltaY, long timestampTicks)
    {
        Interlocked.Add(ref _totalX, deltaX);
        Interlocked.Add(ref _totalY, deltaY);
        Interlocked.Increment(ref _reportCount);
        Interlocked.Exchange(ref _lastX, deltaX);
        Interlocked.Exchange(ref _lastY, deltaY);
        Interlocked.Exchange(ref _lastTimestampTicks, timestampTicks);
    }

    public DeviceActivitySnapshot Snapshot()
    {
        return new DeviceActivitySnapshot(
            Interlocked.Read(ref _totalX),
            Interlocked.Read(ref _totalY),
            Interlocked.Read(ref _reportCount),
            Volatile.Read(ref _lastX),
            Volatile.Read(ref _lastY),
            Interlocked.Read(ref _lastTimestampTicks));
    }

    public void Reset()
    {
        Interlocked.Exchange(ref _totalX, 0);
        Interlocked.Exchange(ref _totalY, 0);
        Interlocked.Exchange(ref _reportCount, 0);
        Interlocked.Exchange(ref _lastX, 0);
        Interlocked.Exchange(ref _lastY, 0);
        Interlocked.Exchange(ref _lastTimestampTicks, 0);
    }
}

/// <summary>Small rolling event counter for movement/message rate diagnostics.</summary>
public sealed class RollingRateCounter
{
    private readonly object _sync = new();
    private long _startTimestamp = Stopwatch.GetTimestamp();
    private long _count;

    public void Add(long amount = 1)
    {
        Interlocked.Add(ref _count, amount);
    }

    public double TakeRate(long nowTimestamp, bool reset)
    {
        lock (_sync)
        {
            var count = Interlocked.Read(ref _count);
            var elapsed = Stopwatch.GetElapsedTime(_startTimestamp, nowTimestamp).TotalSeconds;
            var rate = elapsed <= 0.0001 ? 0 : count / elapsed;

            if (reset)
            {
                Interlocked.Exchange(ref _count, 0);
                _startTimestamp = nowTimestamp;
            }

            return rate;
        }
    }
}
