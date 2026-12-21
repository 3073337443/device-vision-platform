namespace DeviceVision.Collector.Services;

/// <summary>
/// Deterministic signal generator used by the simulator. Values hover below the warning threshold
/// and occasionally spike above the critical threshold to exercise the alarm pipeline.
/// </summary>
public sealed class SimulatedSignalGenerator
{
    public double NextValue(CollectorDevice device, DateTime atUtc, int tick, double calibrationOffset = 0)
    {
        var seed = StableHash(device.Code);
        var warning = device.WarningThreshold;
        var critical = device.CriticalThreshold;

        var baseValue = warning.HasValue ? warning.Value * 0.82 : 40 + (seed % 20);
        var amplitude = warning.HasValue ? Math.Max(0.01, warning.Value * 0.06) : 3;
        var phase = (seed % 100) / 10.0;

        var wave = Math.Sin((atUtc.TimeOfDay.TotalSeconds / 25.0) + phase) * amplitude;
        var noise = (PseudoRandom(seed, tick) - 0.5) * amplitude * 0.5;
        var value = baseValue + wave + noise + calibrationOffset;

        if (tick > 0 && (tick + seed) % 41 == 0)
        {
            value = critical.HasValue
                ? critical.Value * 1.03
                : warning.HasValue ? warning.Value * 1.08 : baseValue * 1.3;
        }

        return Math.Round(value, 3);
    }

    private static int StableHash(string text)
    {
        unchecked
        {
            var hash = 2166136261u;
            foreach (var ch in text)
            {
                hash ^= ch;
                hash *= 16777619u;
            }
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    private static double PseudoRandom(int seed, int tick)
    {
        var x = Math.Sin(seed * 12.9898 + tick * 78.233) * 43758.5453;
        return x - Math.Floor(x);
    }
}
