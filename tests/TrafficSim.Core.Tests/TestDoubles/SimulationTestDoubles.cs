using TrafficSim.Core.Common;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.Core.Tests.TestDoubles;

/// <summary>
/// Test Double #1 (Spy): Records all Observer callbacks from SimulationRunner without touching WinForms UI.
/// </summary>
public sealed class SpySimulationObserver : ISimulationObserver
{
    public List<StepMetricsSnapshot> ReceivedSnapshots { get; } = new();
    public int ResetCallCount { get; private set; }
    public TrafficSimulationException? LastError { get; private set; }
    public bool DetectedAnyPhaseConflict { get; private set; }

    public void OnStepCompleted(Intersection intersection, StepMetricsSnapshot snapshot)
    {
        if (snapshot.NorthSouthLight != LightColor.Red && snapshot.EastWestLight != LightColor.Red)
        {
            DetectedAnyPhaseConflict = true;
        }
        ReceivedSnapshots.Add(snapshot);
    }

    public void OnSimulationReset(Intersection intersection, StepMetricsSnapshot initialSnapshot)
    {
        ResetCallCount++;
        ReceivedSnapshots.Clear();
        ReceivedSnapshots.Add(initialSnapshot);
    }

    public void OnSimulationError(TrafficSimulationException error)
    {
        LastError = error;
    }
}

/// <summary>
/// Test Double #2 (Fake): Deterministic scripted RNG returning exact boundary values for BVA testing.
/// </summary>
public sealed class ScriptedFakeRandomGenerator : IRandomGenerator
{
    private readonly double[] _scriptedValues;
    private int _cursor;

    public int Seed { get; private set; }

    public ScriptedFakeRandomGenerator(params double[] scriptedValues)
    {
        _scriptedValues = scriptedValues.Length > 0 ? scriptedValues : [0.5];
    }

    public void Reset(int seed)
    {
        Seed = seed;
        _cursor = 0;
    }

    public double NextDouble()
    {
        double val = _scriptedValues[_cursor % _scriptedValues.Length];
        _cursor++;
        return val;
    }

    public int NextInt(int minInclusive, int maxExclusive)
    {
        double u = NextDouble();
        return minInclusive + (int)(u * (maxExclusive - minInclusive));
    }
}

/// <summary>
/// Test Double #3 (Stub): In-memory scenario repository isolating configuration tests from file system I/O.
/// </summary>
public sealed class InMemoryScenarioRepositoryStub : IScenarioRepository
{
    private readonly Dictionary<string, SimulationConfig> _store = new(StringComparer.OrdinalIgnoreCase);

    public void SeedConfig(string virtualPath, SimulationConfig config) => _store[virtualPath] = config;

    public SimulationConfig LoadConfig(string filePath)
    {
        if (!_store.TryGetValue(filePath, out SimulationConfig? cfg))
        {
            throw new ConfigurationException($"Virtual file '{filePath}' not found in stub.");
        }
        cfg.Validate();
        return cfg;
    }

    public void SaveConfig(string filePath, SimulationConfig config)
    {
        config.Validate();
        _store[filePath] = config;
    }
}
