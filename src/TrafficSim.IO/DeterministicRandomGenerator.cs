using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.IO;

/// <summary>
/// Cross-platform bit-exact SplitMix64 pseudo-random number generator implementing IRandomGenerator.
/// Guarantees 100% deterministic simulation replay across machines for any integer Seed (Criterion 2.3).
/// </summary>
public sealed class DeterministicRandomGenerator : IRandomGenerator
{
    private ulong _state;

    public int Seed { get; private set; }

    public DeterministicRandomGenerator(int seed = 202641)
    {
        Reset(seed);
    }

    public void Reset(int seed)
    {
        Seed = seed;
        // Golden-ratio Weyl sequence initialization ensuring non-zero state for any int seed
        _state = unchecked((ulong)seed + 0x9E3779B97F4A7C15UL);
    }

    public double NextDouble()
    {
        ulong z = NextUInt64();
        // Convert top 53 bits to IEEE-754 double in [0.0, 1.0)
        return (z >> 11) * (1.0 / (1UL << 53));
    }

    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
        {
            throw new InvalidParameterException(nameof(maxExclusive), "maxExclusive must be greater than minInclusive.");
        }

        ulong span = (ulong)((long)maxExclusive - minInclusive);
        ulong sample = NextUInt64() % span;
        return (int)(minInclusive + (long)sample);
    }

    private ulong NextUInt64()
    {
        ulong z = (_state += 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
