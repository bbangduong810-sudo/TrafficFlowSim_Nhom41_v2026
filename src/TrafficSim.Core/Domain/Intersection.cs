using TrafficSim.Core.Common;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Physics;

namespace TrafficSim.Core.Domain;

/// <summary>
/// Aggregate Root representing a 4-way signalized urban intersection.
/// Uses strict Composition (*--) for its 4 ApproachLanes and 2 TrafficLights, and enforces mutual-exclusion PhaseConflict invariants.
/// </summary>
public sealed class Intersection
{
    private readonly Dictionary<ApproachDirection, ApproachLane> _lanes;

    public double LaneLengthMeters { get; }
    public double StopLinePositionMeters { get; }
    public double IntersectionBoxWidthMeters => (LaneLengthMeters - 2.0 * StopLinePositionMeters);

    public TrafficLight NorthSouthLight { get; }
    public TrafficLight EastWestLight { get; }

    public IReadOnlyDictionary<ApproachDirection, ApproachLane> Lanes => _lanes;

    public Intersection(
        double laneLengthMeters = 240.0,
        double stopLinePositionMeters = 108.0,
        double saturationFlowVehPerHour = 1800.0)
    {
        LaneLengthMeters = NumericGuard.EnsureInRange(laneLengthMeters, 60.0, 2000.0, nameof(laneLengthMeters));
        StopLinePositionMeters = NumericGuard.EnsureInRange(
            stopLinePositionMeters, 20.0, laneLengthMeters * 0.48, nameof(stopLinePositionMeters));

        // Composition (*--): Lanes and TrafficLights are owned and instantiated internally by Intersection
        _lanes = new Dictionary<ApproachDirection, ApproachLane>
        {
            [ApproachDirection.North] = new ApproachLane(ApproachDirection.North, LaneLengthMeters, StopLinePositionMeters, saturationFlowVehPerHour),
            [ApproachDirection.South] = new ApproachLane(ApproachDirection.South, LaneLengthMeters, StopLinePositionMeters, saturationFlowVehPerHour),
            [ApproachDirection.East] = new ApproachLane(ApproachDirection.East, LaneLengthMeters, StopLinePositionMeters, saturationFlowVehPerHour),
            [ApproachDirection.West] = new ApproachLane(ApproachDirection.West, LaneLengthMeters, StopLinePositionMeters, saturationFlowVehPerHour)
        };

        NorthSouthLight = new TrafficLight(SignalAxis.NorthSouth, LightColor.Green, 25.0);
        EastWestLight = new TrafficLight(SignalAxis.EastWest, LightColor.Red, 25.0);
    }

    public ApproachLane GetLane(ApproachDirection direction) => _lanes[direction];

    /// <summary>
    /// Applies signal colors while enforcing the critical Mutual Exclusion Safety Invariant:
    /// North-South and East-West can NEVER both be non-Red simultaneously.
    /// </summary>
    public void ApplySignalState(LightColor northSouthColor, LightColor eastWestColor, double remainingSeconds)
    {
        if (northSouthColor != LightColor.Red && eastWestColor != LightColor.Red)
        {
            throw new PhaseConflictException(
                $"Illegal conflicting phase assignment: NorthSouth={northSouthColor}, EastWest={eastWestColor}.");
        }

        NorthSouthLight.UpdateSignalAspect(northSouthColor, remainingSeconds);
        EastWestLight.UpdateSignalAspect(eastWestColor, remainingSeconds);
    }

    public int StepAllLanes(double dt, IdmKinematicsIntegrator integrator)
    {
        int totalExited = 0;
        totalExited += _lanes[ApproachDirection.North].StepVehicles(dt, NorthSouthLight, integrator);
        totalExited += _lanes[ApproachDirection.South].StepVehicles(dt, NorthSouthLight, integrator);
        totalExited += _lanes[ApproachDirection.East].StepVehicles(dt, EastWestLight, integrator);
        totalExited += _lanes[ApproachDirection.West].StepVehicles(dt, EastWestLight, integrator);
        return totalExited;
    }

    public int GetAxisQueueCount(SignalAxis axis) => axis switch
    {
        SignalAxis.NorthSouth => _lanes[ApproachDirection.North].CountQueuedVehicles()
                               + _lanes[ApproachDirection.South].CountQueuedVehicles(),
        SignalAxis.EastWest => _lanes[ApproachDirection.East].CountQueuedVehicles()
                             + _lanes[ApproachDirection.West].CountQueuedVehicles(),
        _ => 0
    };

    public double GetAxisPressure(SignalAxis axis, double waitAgingBeta = 0.05) => axis switch
    {
        SignalAxis.NorthSouth => _lanes[ApproachDirection.North].ComputeQueuePressure(waitAgingBeta)
                               + _lanes[ApproachDirection.South].ComputeQueuePressure(waitAgingBeta),
        SignalAxis.EastWest => _lanes[ApproachDirection.East].ComputeQueuePressure(waitAgingBeta)
                             + _lanes[ApproachDirection.West].ComputeQueuePressure(waitAgingBeta),
        _ => 0.0
    };

    public int TotalActiveVehicles =>
        _lanes.Values.Sum(lane => lane.Vehicles.Count);

    public int TotalExitedVehicles =>
        _lanes.Values.Sum(lane => lane.DischargedVehicleCount);

    public double ComputeMeanSpeedMps()
    {
        int total = 0;
        double sumSpeed = 0.0;
        foreach (ApproachLane lane in _lanes.Values)
        {
            IReadOnlyList<Vehicle> list = lane.Vehicles;
            for (int i = 0; i < list.Count; i++)
            {
                sumSpeed += list[i].State.SpeedV;
                total++;
            }
        }
        return total == 0 ? 0.0 : sumSpeed / total;
    }

    public double ComputeAverageWaitSeconds()
    {
        double sumWait = _lanes.Values.Sum(l => l.CumulativeExitedWaitSeconds);
        int count = TotalExitedVehicles;

        foreach (ApproachLane lane in _lanes.Values)
        {
            IReadOnlyList<Vehicle> list = lane.Vehicles;
            for (int i = 0; i < list.Count; i++)
            {
                sumWait += list[i].AccumulatedWaitSeconds;
                count++;
            }
        }
        return count == 0 ? 0.0 : sumWait / count;
    }

    public IEnumerable<Vehicle> EnumerateAllVehicles()
    {
        foreach (ApproachLane lane in _lanes.Values)
        {
            IReadOnlyList<Vehicle> list = lane.Vehicles;
            for (int i = 0; i < list.Count; i++)
            {
                yield return list[i];
            }
        }
    }

    public void Reset()
    {
        foreach (ApproachLane lane in _lanes.Values)
        {
            lane.Reset();
        }
        ApplySignalState(LightColor.Green, LightColor.Red, 25.0);
    }
}
