using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Common;

/// <summary>
/// Immutable Value Object capturing macroscopic &amp; microscopic KPIs at discrete step k (time t_k).
/// </summary>
public sealed class StepMetricsSnapshot
{
    public int StepIndex { get; }
    public double TimeSeconds { get; }
    public string ActivePhaseName { get; }
    public LightColor NorthSouthLight { get; }
    public LightColor EastWestLight { get; }
    public double PhaseRemainingSeconds { get; }
    public int NorthSouthQueueCount { get; }
    public int EastWestQueueCount { get; }
    public int ActiveVehicleCount { get; }
    public int TotalSpawnedCount { get; }
    public int TotalExitedCount { get; }
    public double MeanSpeedMps { get; }
    public double AverageWaitTimeSeconds { get; }
    public double ThroughputVehiclesPerMin { get; }
    public string PolicyName { get; }

    public int TotalQueueCount => NorthSouthQueueCount + EastWestQueueCount;

    public StepMetricsSnapshot(
        int stepIndex,
        double timeSeconds,
        string activePhaseName,
        LightColor northSouthLight,
        LightColor eastWestLight,
        double phaseRemainingSeconds,
        int northSouthQueueCount,
        int eastWestQueueCount,
        int activeVehicleCount,
        int totalSpawnedCount,
        int totalExitedCount,
        double meanSpeedMps,
        double averageWaitTimeSeconds,
        double throughputVehiclesPerMin,
        string policyName)
    {
        if (stepIndex < 0)
        {
            throw new InvalidParameterException(nameof(stepIndex), "Step index must be >= 0.");
        }
        StepIndex = stepIndex;
        TimeSeconds = NumericGuard.EnsureNonNegative(timeSeconds, nameof(timeSeconds));
        ActivePhaseName = activePhaseName ?? "Unknown";
        NorthSouthLight = northSouthLight;
        EastWestLight = eastWestLight;
        PhaseRemainingSeconds = NumericGuard.EnsureNonNegative(phaseRemainingSeconds, nameof(phaseRemainingSeconds));
        NorthSouthQueueCount = Math.Max(0, northSouthQueueCount);
        EastWestQueueCount = Math.Max(0, eastWestQueueCount);
        ActiveVehicleCount = Math.Max(0, activeVehicleCount);
        TotalSpawnedCount = Math.Max(0, totalSpawnedCount);
        TotalExitedCount = Math.Max(0, totalExitedCount);
        MeanSpeedMps = NumericGuard.EnsureNonNegative(meanSpeedMps, nameof(meanSpeedMps));
        AverageWaitTimeSeconds = NumericGuard.EnsureNonNegative(averageWaitTimeSeconds, nameof(averageWaitTimeSeconds));
        ThroughputVehiclesPerMin = NumericGuard.EnsureNonNegative(throughputVehiclesPerMin, nameof(throughputVehiclesPerMin));
        PolicyName = policyName ?? "Default";
    }

    /// <summary>
    /// Verifies vehicle conservation law: N_spawned == N_active + N_exited.
    /// </summary>
    public bool IsConservationSatisfied() => TotalSpawnedCount == (ActiveVehicleCount + TotalExitedCount);
}
