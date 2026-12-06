using TrafficSim.Core.Common;
using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Engine;

/// <summary>
/// Validated domain configuration DTO encapsulating scenario parameters, arrival rates, timing plan, and random seed.
/// </summary>
public sealed class SimulationConfig
{
    public string ScenarioName { get; init; } = "Default Urban Scenario";
    public string Description { get; init; } = "Balanced 4-way urban signalized intersection.";
    public string PolicyCode { get; init; } = "MAX_PRESSURE";
    public IntegrationScheme IntegratorScheme { get; init; } = IntegrationScheme.HeunRk2;

    public double TimeStepSeconds { get; init; } = 0.20;
    public int MaxSimulationSteps { get; init; } = 1500;
    public int RandomSeed { get; init; } = 202641;
    public int MaxTargetVehicles { get; init; } = 0; // 0 = unlimited continuous arrival stream

    public double LaneLengthMeters { get; init; } = 240.0;
    public double StopLinePositionMeters { get; init; } = 108.0;
    public double SaturationFlowVehPerHour { get; init; } = 1800.0;

    // Directional arrival rates lambda_i (vehicles / hour)
    public double NorthArrivalVehPerHour { get; init; } = 520.0;
    public double SouthArrivalVehPerHour { get; init; } = 480.0;
    public double EastArrivalVehPerHour { get; init; } = 320.0;
    public double WestArrivalVehPerHour { get; init; } = 300.0;

    // Heterogeneous modal split
    public double CarShare { get; init; } = 0.40;
    public double BusShare { get; init; } = 0.10;
    public double MotorbikeShare { get; init; } = 0.50;

    // Base signal timing plan (seconds)
    public double NorthSouthGreenSeconds { get; init; } = 24.0;
    public double EastWestGreenSeconds { get; init; } = 20.0;
    public double YellowSeconds { get; init; } = 3.0;
    public double AllRedSeconds { get; init; } = 2.0;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ScenarioName))
        {
            throw new InvalidParameterException(nameof(ScenarioName), "ScenarioName cannot be empty.");
        }

        NumericGuard.EnsureInRange(TimeStepSeconds, 0.005, 2.0, nameof(TimeStepSeconds));
        NumericGuard.EnsurePositiveInt(MaxSimulationSteps, nameof(MaxSimulationSteps));
        if (MaxTargetVehicles < 0)
        {
            throw new InvalidParameterException(nameof(MaxTargetVehicles), "MaxTargetVehicles must be >= 0.");
        }

        NumericGuard.EnsureInRange(LaneLengthMeters, 80.0, 2000.0, nameof(LaneLengthMeters));
        NumericGuard.EnsureInRange(StopLinePositionMeters, 30.0, LaneLengthMeters * 0.48, nameof(StopLinePositionMeters));
        NumericGuard.EnsureInRange(SaturationFlowVehPerHour, 300.0, 5000.0, nameof(SaturationFlowVehPerHour));

        NumericGuard.EnsureInRange(NorthArrivalVehPerHour, 0.0, 4000.0, nameof(NorthArrivalVehPerHour));
        NumericGuard.EnsureInRange(SouthArrivalVehPerHour, 0.0, 4000.0, nameof(SouthArrivalVehPerHour));
        NumericGuard.EnsureInRange(EastArrivalVehPerHour, 0.0, 4000.0, nameof(EastArrivalVehPerHour));
        NumericGuard.EnsureInRange(WestArrivalVehPerHour, 0.0, 4000.0, nameof(WestArrivalVehPerHour));

        NumericGuard.EnsureInRange(CarShare, 0.0, 1.0, nameof(CarShare));
        NumericGuard.EnsureInRange(BusShare, 0.0, 1.0, nameof(BusShare));
        NumericGuard.EnsureInRange(MotorbikeShare, 0.0, 1.0, nameof(MotorbikeShare));
        if (CarShare + BusShare + MotorbikeShare <= 1e-6)
        {
            throw new InvalidParameterException("VehicleMix", "At least one vehicle share must be > 0.");
        }

        _ = ToTimingPlan();
    }

    public SignalTimingPlan ToTimingPlan() =>
        new(NorthSouthGreenSeconds, EastWestGreenSeconds, YellowSeconds, AllRedSeconds);

    public double GetArrivalRate(ApproachDirection direction) => direction switch
    {
        ApproachDirection.North => NorthArrivalVehPerHour,
        ApproachDirection.South => SouthArrivalVehPerHour,
        ApproachDirection.East => EastArrivalVehPerHour,
        ApproachDirection.West => WestArrivalVehPerHour,
        _ => 0.0
    };
}
