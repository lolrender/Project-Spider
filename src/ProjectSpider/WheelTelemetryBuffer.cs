namespace ProjectSpider;

/// <summary>Bounded, thread-safe history of calibrated wheel input for diagnostics.</summary>
public sealed class WheelTelemetryBuffer
{
    private readonly object _sync = new();
    private readonly WheelTelemetrySample[] _samples;
    private int _next;
    private int _count;

    public WheelTelemetryBuffer(int capacity = 360)
    {
        if (capacity < 2) throw new ArgumentOutOfRangeException(nameof(capacity));
        _samples = new WheelTelemetrySample[capacity];
    }

    public void Add(double steering, double throttle, double brake)
    {
        var sample = new WheelTelemetrySample(DateTimeOffset.UtcNow,
            Math.Clamp(steering, -1, 1), Math.Clamp(throttle, 0, 100), Math.Clamp(brake, 0, 100));
        lock (_sync)
        {
            _samples[_next] = sample;
            _next = (_next + 1) % _samples.Length;
            _count = Math.Min(_count + 1, _samples.Length);
        }
    }

    public WheelTelemetrySample[] Snapshot()
    {
        lock (_sync)
        {
            var result = new WheelTelemetrySample[_count];
            var start = (_next - _count + _samples.Length) % _samples.Length;
            for (var i = 0; i < _count; i++)
                result[i] = _samples[(start + i) % _samples.Length];
            return result;
        }
    }

    public int CountReportsSince(TimeSpan interval)
    {
        var cutoff = DateTimeOffset.UtcNow - interval;
        lock (_sync)
        {
            var count = 0;
            for (var i = 0; i < _count; i++)
            {
                var index = (_next - 1 - i + _samples.Length) % _samples.Length;
                if (_samples[index].Timestamp < cutoff) break;
                count++;
            }
            return count;
        }
    }
}

public readonly record struct WheelTelemetrySample(
    DateTimeOffset Timestamp, double Steering, double Throttle, double Brake);
