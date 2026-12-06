using TrafficSim.Core.Common;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.Core.Controllers;

/// <summary>
/// Policy 1: Classical Pre-timed Fixed-Cycle Traffic Control.
/// Complexity per step: O(1). Serves as deterministic baseline.
/// </summary>
public sealed class FixedCyclePolicy : ISignalControlPolicy
{
    public string PolicyCode => "FIXED";
    public string DisplayName => "Fixed-Cycle Pre-timed";

    public double ComputeGreenDuration(SignalAxis axis, Intersection intersection, SignalTimingPlan basePlan)
    {
        ArgumentNullException.ThrowIfNull(basePlan);
        return basePlan.GetGreenDuration(axis);
    }

    public bool ShouldTerminateGreenEarly(
        SignalAxis activeAxis,
        double elapsedGreenSeconds,
        Intersection intersection,
        SignalTimingPlan basePlan) => false;

    public void ObserveStep(Intersection intersection, double dt)
    {
        // Stateless pre-timed controller requires no online demand estimation
    }

    public void Reset()
    {
    }
}

/// <summary>
/// Policy 2: Webster (1958) Minimum-Delay Cycle &amp; Critical Flow-Ratio Split Optimization.
/// Computes C_opt = (1.5 * L + 5) / (1 - Y) and allocates effective green g_i = (y_i / Y) * (C_opt - L),
/// updating flow estimates online via exponential moving average (EMA).
/// </summary>
public sealed class WebsterOptimalPolicy : ISignalControlPolicy
{
    private const double MaxSafeSaturationSumY = 0.90;
    private const double MinCycleSeconds = 24.0;
    private const double MaxCycleSeconds = 130.0;

    private readonly double _emaSmoothingAlpha;
    private double _smoothedDemandNsVehPerHour;
    private double _smoothedDemandEwVehPerHour;

    public string PolicyCode => "WEBSTER";
    public string DisplayName => "Webster Optimal Cycle (1958)";

    public WebsterOptimalPolicy(
        double initialNsFlowVehPerHour = 600.0,
        double initialEwFlowVehPerHour = 600.0,
        double emaSmoothingAlpha = 0.08)
    {
        _smoothedDemandNsVehPerHour = NumericGuard.EnsureNonNegative(initialNsFlowVehPerHour, nameof(initialNsFlowVehPerHour));
        _smoothedDemandEwVehPerHour = NumericGuard.EnsureNonNegative(initialEwFlowVehPerHour, nameof(initialEwFlowVehPerHour));
        _emaSmoothingAlpha = NumericGuard.EnsureInRange(emaSmoothingAlpha, 0.001, 1.0, nameof(emaSmoothingAlpha));
    }

    /// <summary>
    /// Exact analytical Webster (1958) optimal cycle &amp; green split formula for verification and online control.
    /// </summary>
    public static SignalTimingPlan ComputeAnalyticalWebsterPlan(
        double criticalFlowNsVehPerHour,
        double criticalFlowEwVehPerHour,
        double saturationFlowVehPerHour,
        double yellowSeconds = 3.0,
        double allRedSeconds = 2.0)
    {
        NumericGuard.EnsureNonNegative(criticalFlowNsVehPerHour, nameof(criticalFlowNsVehPerHour));
        NumericGuard.EnsureNonNegative(criticalFlowEwVehPerHour, nameof(criticalFlowEwVehPerHour));
        NumericGuard.EnsurePositive(saturationFlowVehPerHour, nameof(saturationFlowVehPerHour));
        NumericGuard.EnsurePositive(yellowSeconds, nameof(yellowSeconds));
        NumericGuard.EnsurePositive(allRedSeconds, nameof(allRedSeconds));

        double lostTimeL = 2.0 * (yellowSeconds + allRedSeconds);
        double yNs = criticalFlowNsVehPerHour / saturationFlowVehPerHour;
        double yEw = criticalFlowEwVehPerHour / saturationFlowVehPerHour;
        double totalY = yNs + yEw;

        if (totalY <= 1e-6)
        {
            return new SignalTimingPlan(10.0, 10.0, yellowSeconds, allRedSeconds);
        }

        double clampedY = Math.Min(totalY, MaxSafeSaturationSumY);
        double rawCycle = (1.5 * lostTimeL + 5.0) / (1.0 - clampedY);
        double optimalCycle = Math.Clamp(rawCycle, MinCycleSeconds, MaxCycleSeconds);

        double effectiveTotalGreen = Math.Max(2.0 * SignalTimingPlan.MinAllowableGreenSeconds, optimalCycle - lostTimeL);
        double greenNs = Math.Clamp(
            effectiveTotalGreen * (yNs / totalY),
            SignalTimingPlan.MinAllowableGreenSeconds,
            SignalTimingPlan.MaxAllowableGreenSeconds);
        double greenEw = Math.Clamp(
            effectiveTotalGreen * (yEw / totalY),
            SignalTimingPlan.MinAllowableGreenSeconds,
            SignalTimingPlan.MaxAllowableGreenSeconds);

        return new SignalTimingPlan(greenNs, greenEw, yellowSeconds, allRedSeconds);
    }

    public void ObserveStep(Intersection intersection, double dt)
    {
        ArgumentNullException.ThrowIfNull(intersection);
        NumericGuard.EnsurePositive(dt, nameof(dt));

        // Estimate instantaneous critical lane demand proxy from approaching & queued vehicles
        double nsCriticalCount = Math.Max(
            CountApproachingVehicles(intersection.GetLane(ApproachDirection.North)),
            CountApproachingVehicles(intersection.GetLane(ApproachDirection.South)));
        double ewCriticalCount = Math.Max(
            CountApproachingVehicles(intersection.GetLane(ApproachDirection.East)),
            CountApproachingVehicles(intersection.GetLane(ApproachDirection.West)));

        // Convert spatial vehicle count in approach zone to demand flow proxy (veh/h)
        const double windowToHourlyFactor = 115.0;
        double instantNsFlow = nsCriticalCount * windowToHourlyFactor;
        double instantEwFlow = ewCriticalCount * windowToHourlyFactor;

        double stepAlpha = 1.0 - Math.Exp(-_emaSmoothingAlpha * dt);
        _smoothedDemandNsVehPerHour = (1.0 - stepAlpha) * _smoothedDemandNsVehPerHour + stepAlpha * instantNsFlow;
        _smoothedDemandEwVehPerHour = (1.0 - stepAlpha) * _smoothedDemandEwVehPerHour + stepAlpha * instantEwFlow;
    }

    public double ComputeGreenDuration(SignalAxis axis, Intersection intersection, SignalTimingPlan basePlan)
    {
        ArgumentNullException.ThrowIfNull(intersection);
        ArgumentNullException.ThrowIfNull(basePlan);

        double satFlow = intersection.GetLane(ApproachDirection.North).SaturationFlowVehPerHour;
        SignalTimingPlan optimalPlan = ComputeAnalyticalWebsterPlan(
            Math.Max(80.0, _smoothedDemandNsVehPerHour),
            Math.Max(80.0, _smoothedDemandEwVehPerHour),
            satFlow,
            basePlan.YellowSeconds,
            basePlan.AllRedSeconds);

        return optimalPlan.GetGreenDuration(axis);
    }

    public bool ShouldTerminateGreenEarly(
        SignalAxis activeAxis,
        double elapsedGreenSeconds,
        Intersection intersection,
        SignalTimingPlan basePlan) => false;

    public void Reset()
    {
        _smoothedDemandNsVehPerHour = 500.0;
        _smoothedDemandEwVehPerHour = 500.0;
    }

    private static int CountApproachingVehicles(ApproachLane lane)
    {
        int count = 0;
        IReadOnlyList<Vehicle> vehicles = lane.Vehicles;
        for (int i = 0; i < vehicles.Count; i++)
        {
            if (vehicles[i].State.PositionS <= lane.StopLinePositionMeters + 2.0)
            {
                count++;
            }
        }
        return count;
    }
}

/// <summary>
/// Policy 3: Max-Pressure Adaptive Signal Control with Actuated Gap-Out &amp; Anti-Starvation Aging (Varaiya 2013).
/// Computes PCU-weighted pressure P_axis = sum(PCU_v * (1 + beta * wait_v)), terminating green early on gap-out
/// or severe opposing pressure imbalance while guaranteeing bounded waiting time via [G_min, G_max].
/// </summary>
public sealed class MaxPressureAdaptivePolicy : ISignalControlPolicy
{
    public double MinGreenSeconds { get; }
    public double MaxGreenSeconds { get; }
    public double GapOutDetectionMeters { get; }
    public double PressureSwitchRatio { get; }
    public double WaitAgingBeta { get; }

    public string PolicyCode => "MAX_PRESSURE";
    public string DisplayName => "Max-Pressure Adaptive (Actuated)";

    public MaxPressureAdaptivePolicy(
        double minGreenSeconds = 6.0,
        double maxGreenSeconds = 52.0,
        double gapOutDetectionMeters = 28.0,
        double pressureSwitchRatio = 1.65,
        double waitAgingBeta = 0.06)
    {
        MinGreenSeconds = NumericGuard.EnsureInRange(minGreenSeconds, 4.0, 30.0, nameof(minGreenSeconds));
        MaxGreenSeconds = NumericGuard.EnsureInRange(maxGreenSeconds, minGreenSeconds + 4.0, 120.0, nameof(maxGreenSeconds));
        GapOutDetectionMeters = NumericGuard.EnsureInRange(gapOutDetectionMeters, 5.0, 100.0, nameof(gapOutDetectionMeters));
        PressureSwitchRatio = NumericGuard.EnsureInRange(pressureSwitchRatio, 1.05, 5.0, nameof(pressureSwitchRatio));
        WaitAgingBeta = NumericGuard.EnsureInRange(waitAgingBeta, 0.0, 1.0, nameof(waitAgingBeta));
    }

    public double ComputeGreenDuration(SignalAxis axis, Intersection intersection, SignalTimingPlan basePlan)
    {
        ArgumentNullException.ThrowIfNull(intersection);
        ArgumentNullException.ThrowIfNull(basePlan);

        SignalAxis opposing = axis == SignalAxis.NorthSouth ? SignalAxis.EastWest : SignalAxis.NorthSouth;
        double activePressure = intersection.GetAxisPressure(axis, WaitAgingBeta);
        double opposingPressure = intersection.GetAxisPressure(opposing, WaitAgingBeta);
        double totalPressure = activePressure + opposingPressure;

        if (totalPressure <= 1e-6)
        {
            return MinGreenSeconds + 2.0;
        }

        double share = activePressure / totalPressure;
        double target = MinGreenSeconds + share * (MaxGreenSeconds - MinGreenSeconds);
        return Math.Clamp(target, MinGreenSeconds, MaxGreenSeconds);
    }

    public bool ShouldTerminateGreenEarly(
        SignalAxis activeAxis,
        double elapsedGreenSeconds,
        Intersection intersection,
        SignalTimingPlan basePlan)
    {
        ArgumentNullException.ThrowIfNull(intersection);

        if (elapsedGreenSeconds < MinGreenSeconds)
        {
            return false;
        }

        SignalAxis opposingAxis = activeAxis == SignalAxis.NorthSouth ? SignalAxis.EastWest : SignalAxis.NorthSouth;
        double opposingPressure = intersection.GetAxisPressure(opposingAxis, WaitAgingBeta);
        if (opposingPressure <= 1e-6)
        {
            return false; // Never switch away from an active stream when zero vehicles are waiting on cross street
        }

        // Anti-starvation upper bound when opposing vehicles are waiting
        if (elapsedGreenSeconds >= MaxGreenSeconds)
        {
            return true;
        }

        // 1. Actuated Gap-Out check: no vehicle on active axis within detection zone upstream of stop-line
        if (!HasVehicleInDetectionZone(intersection, activeAxis, GapOutDetectionMeters))
        {
            return true;
        }

        // 2. Severe opposing pressure dominance switch after platoon discharge buffer
        double activePressure = intersection.GetAxisPressure(activeAxis, WaitAgingBeta);
        if (elapsedGreenSeconds >= MinGreenSeconds + 10.0
            && opposingPressure > 2.4 * Math.Max(1.0, activePressure))
        {
            return true;
        }

        return false;
    }

    public void ObserveStep(Intersection intersection, double dt)
    {
    }

    public void Reset()
    {
    }

    private static bool HasVehicleInDetectionZone(Intersection intersection, SignalAxis axis, double zoneMeters)
    {
        ApproachLane laneA = axis == SignalAxis.NorthSouth
            ? intersection.GetLane(ApproachDirection.North)
            : intersection.GetLane(ApproachDirection.East);
        ApproachLane laneB = axis == SignalAxis.NorthSouth
            ? intersection.GetLane(ApproachDirection.South)
            : intersection.GetLane(ApproachDirection.West);

        return LaneHasApproachingInZone(laneA, zoneMeters) || LaneHasApproachingInZone(laneB, zoneMeters);
    }

    private static bool LaneHasApproachingInZone(ApproachLane lane, double zoneMeters)
    {
        double stopLine = lane.StopLinePositionMeters;
        double minPos = stopLine - zoneMeters;
        IReadOnlyList<Vehicle> list = lane.Vehicles;
        for (int i = 0; i < list.Count; i++)
        {
            double s = list[i].State.PositionS;
            if (s >= minPos && s <= stopLine + 2.0)
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// Open/Closed Registry Factory for resolving ISignalControlPolicy instances by code.
/// New policies added during Live OCP Extension can be registered with Register() without editing existing classes.
/// </summary>
public static class SignalPolicyRegistry
{
    private static readonly Dictionary<string, Func<ISignalControlPolicy>> Factories =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["FIXED"] = () => new FixedCyclePolicy(),
            ["WEBSTER"] = () => new WebsterOptimalPolicy(),
            ["MAX_PRESSURE"] = () => new MaxPressureAdaptivePolicy()
        };

    public static void Register(string policyCode, Func<ISignalControlPolicy> factory)
    {
        if (string.IsNullOrWhiteSpace(policyCode))
        {
            throw new InvalidParameterException(nameof(policyCode), "Policy code cannot be empty.");
        }
        ArgumentNullException.ThrowIfNull(factory);
        Factories[policyCode.Trim()] = factory;
    }

    public static ISignalControlPolicy Create(string policyCode)
    {
        if (string.IsNullOrWhiteSpace(policyCode) || !Factories.TryGetValue(policyCode.Trim(), out var factory))
        {
            throw new ConfigurationException($"Unknown signal control policy code '{policyCode}'. Available: {string.Join(", ", Factories.Keys)}");
        }
        return factory();
    }

    public static IReadOnlyCollection<string> RegisteredCodes => Factories.Keys;
}
