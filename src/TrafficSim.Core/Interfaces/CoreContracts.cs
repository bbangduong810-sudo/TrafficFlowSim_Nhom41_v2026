using TrafficSim.Core.Common;
using TrafficSim.Core.Controllers;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Interfaces;

/// <summary>
/// Abstraction for deterministic pseudo-random number generation (DIP &amp; Seed reproducibility).
/// </summary>
public interface IRandomGenerator
{
    int Seed { get; }
    void Reset(int seed);
    double NextDouble();
    int NextInt(int minInclusive, int maxExclusive);
}

/// <summary>
/// Creational GoF Pattern (Factory Method): Creates heterogeneous urban vehicles without coupling runner to concrete classes.
/// </summary>
public interface IVehicleFactory
{
    Vehicle CreateVehicle(
        int id,
        ApproachDirection direction,
        double initialPositionS,
        double initialSpeedMps,
        double spawnTimeSeconds,
        IRandomGenerator rng);
}

/// <summary>
/// Behavioral GoF Pattern (State): Represents a discrete signal phase in the intersection state machine.
/// </summary>
public interface ITrafficLightState
{
    string PhaseName { get; }
    SignalAxis ActiveAxis { get; }
    LightColor NorthSouthAspect { get; }
    LightColor EastWestAspect { get; }

    void Enter(TrafficLightController controller);
    void Tick(TrafficLightController controller, double dt);
}

/// <summary>
/// Behavioral GoF Pattern (Strategy): Swappable traffic signal control algorithm at runtime (Open/Closed Principle).
/// </summary>
public interface ISignalControlPolicy
{
    string PolicyCode { get; }
    string DisplayName { get; }

    /// <summary>
    /// Computes target green duration (seconds) when transitioning into a green phase for the given axis.
    /// </summary>
    double ComputeGreenDuration(SignalAxis axis, Intersection intersection, SignalTimingPlan basePlan);

    /// <summary>
    /// Determines whether an active green phase should terminate early (e.g., Gap-Out or Max-Pressure switch).
    /// </summary>
    bool ShouldTerminateGreenEarly(
        SignalAxis activeAxis,
        double elapsedGreenSeconds,
        Intersection intersection,
        SignalTimingPlan basePlan);

    void ObserveStep(Intersection intersection, double dt);
    void Reset();
}

/// <summary>
/// Behavioral GoF Pattern (Observer): Decouples simulation engine updates from UI views, charts, and loggers.
/// </summary>
public interface ISimulationObserver
{
    void OnStepCompleted(Intersection intersection, StepMetricsSnapshot snapshot);
    void OnSimulationReset(Intersection intersection, StepMetricsSnapshot initialSnapshot);
    void OnSimulationError(TrafficSimulationException error);
}

/// <summary>
/// Persistence abstraction for reading/writing JSON scenario configurations and presets.
/// </summary>
public interface IScenarioRepository
{
    SimulationConfig LoadConfig(string filePath);
    void SaveConfig(string filePath, SimulationConfig config);
}

/// <summary>
/// Export abstraction for writing step-by-step numerical simulation series to CSV.
/// </summary>
public interface IResultExporter
{
    void ExportMetricsCsv(string filePath, IReadOnlyList<StepMetricsSnapshot> snapshots);
}
