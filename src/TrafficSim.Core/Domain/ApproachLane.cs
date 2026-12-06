using TrafficSim.Core.Common;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Physics;

namespace TrafficSim.Core.Domain;

/// <summary>
/// Domain entity managing ordered vehicles on one cardinal approach lane (Aggregation o-- 0..* Vehicle).
/// Vehicles are maintained in descending longitudinal coordinate s (index 0 = closest to exit), enabling O(1) leader lookup.
/// </summary>
public sealed class ApproachLane
{
    private readonly List<Vehicle> _vehicles = new();

    public ApproachDirection Direction { get; }
    public SignalAxis MovementAxis { get; }
    public double LaneLengthMeters { get; }
    public double StopLinePositionMeters { get; }
    public double SaturationFlowVehPerHour { get; }

    /// <summary>
    /// Defensive read-only projection of vehicles currently on this lane (preserves ordering invariant).
    /// </summary>
    public IReadOnlyList<Vehicle> Vehicles => _vehicles;

    public int DischargedVehicleCount { get; private set; }
    public double CumulativeExitedWaitSeconds { get; private set; }

    public ApproachLane(
        ApproachDirection direction,
        double laneLengthMeters = 240.0,
        double stopLinePositionMeters = 108.0,
        double saturationFlowVehPerHour = 1800.0)
    {
        Direction = direction;
        MovementAxis = direction is ApproachDirection.North or ApproachDirection.South
            ? SignalAxis.NorthSouth
            : SignalAxis.EastWest;
        LaneLengthMeters = NumericGuard.EnsureInRange(laneLengthMeters, 60.0, 2000.0, nameof(laneLengthMeters));
        StopLinePositionMeters = NumericGuard.EnsureInRange(
            stopLinePositionMeters, 20.0, laneLengthMeters - 20.0, nameof(stopLinePositionMeters));
        SaturationFlowVehPerHour = NumericGuard.EnsureInRange(
            saturationFlowVehPerHour, 300.0, 5000.0, nameof(saturationFlowVehPerHour));
    }

    /// <summary>
    /// Attempts to enqueue a newly spawned vehicle at the upstream boundary (s near 0) if safe gap exists.
    /// </summary>
    public bool TryEnqueueVehicle(Vehicle candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (candidate.Direction != Direction)
        {
            throw new InvalidParameterException(nameof(candidate), "Vehicle direction does not match approach lane.");
        }

        if (_vehicles.Count > 0)
        {
            Vehicle lastUpstream = _vehicles[^1];
            double availableEntryGap = lastUpstream.RearPositionS - candidate.State.PositionS;
            if (availableEntryGap < candidate.IdmParams.MinJamGapS0 + 0.5)
            {
                return false;
            }
        }

        _vehicles.Add(candidate);
        return true;
    }

    /// <summary>
    /// Steps all vehicles on this lane by dt (s) in O(N_lane) time and removes vehicles exiting at s &gt;= LaneLengthMeters.
    /// </summary>
    public int StepVehicles(double dt, TrafficLight signal, IdmKinematicsIntegrator integrator)
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(integrator);
        NumericGuard.EnsurePositive(dt, nameof(dt));

        // Update from downstream leader (i = 0) to upstream follower (i = Count - 1)
        // Snapshot previous states so updates within step dt are synchronous
        int count = _vehicles.Count;
        if (count == 0)
        {
            return 0;
        }

        // Synchronous leader snapshot prevents cascading artifact within single dt
        var leaderSnapshots = new (double RearS, double SpeedV)[count];
        for (int i = 0; i < count; i++)
        {
            leaderSnapshots[i] = (_vehicles[i].RearPositionS, _vehicles[i].State.SpeedV);
        }

        for (int i = 0; i < count; i++)
        {
            Vehicle ego = _vehicles[i];
            double? leaderRearAtTn = i > 0 ? leaderSnapshots[i - 1].RearS : null;
            double leaderSpeedAtTn = i > 0 ? leaderSnapshots[i - 1].SpeedV : 0.0;
            double? leaderUpdatedRear = i > 0 ? _vehicles[i - 1].RearPositionS : null;
            double distToStop = StopLinePositionMeters - ego.State.PositionS;
            bool mustStop = signal.MustStopBeforeLine(distToStop, ego.State.SpeedV, ego.IdmParams.ComfortDecelB);

            ego.UpdateDynamics(
                dt,
                integrator,
                leaderRearAtTn,
                leaderSpeedAtTn,
                leaderUpdatedRear,
                mustStop,
                StopLinePositionMeters);
        }

        int exitedThisStep = 0;
        while (_vehicles.Count > 0 && _vehicles[0].State.PositionS >= LaneLengthMeters)
        {
            Vehicle exited = _vehicles[0];
            _vehicles.RemoveAt(0);
            DischargedVehicleCount++;
            CumulativeExitedWaitSeconds += exited.AccumulatedWaitSeconds;
            exitedThisStep++;
        }

        return exitedThisStep;
    }

    public int CountQueuedVehicles()
    {
        int queued = 0;
        for (int i = 0; i < _vehicles.Count; i++)
        {
            if (_vehicles[i].IsQueued(StopLinePositionMeters))
            {
                queued++;
            }
        }
        return queued;
    }

    /// <summary>
    /// Computes PCU-weighted queue pressure with anti-starvation aging factor beta:
    /// P_lane = sum_{v in Queue} PCU(v) * (1 + beta * waitTime(v)).
    /// </summary>
    public double ComputeQueuePressure(double waitAgingBeta = 0.05)
    {
        NumericGuard.EnsureNonNegative(waitAgingBeta, nameof(waitAgingBeta));
        double pressure = 0.0;
        for (int i = 0; i < _vehicles.Count; i++)
        {
            Vehicle v = _vehicles[i];
            if (v.State.PositionS <= StopLinePositionMeters + 1.0)
            {
                double proximityWeight = v.IsQueued(StopLinePositionMeters) ? 1.0 : 0.35;
                pressure += v.PcuEquivalent * proximityWeight * (1.0 + waitAgingBeta * v.AccumulatedWaitSeconds);
            }
        }
        return pressure;
    }

    public double MaxWaitingTimeOnLane()
    {
        double maxWait = 0.0;
        for (int i = 0; i < _vehicles.Count; i++)
        {
            if (_vehicles[i].State.PositionS <= StopLinePositionMeters + 0.5 && _vehicles[i].AccumulatedWaitSeconds > maxWait)
            {
                maxWait = _vehicles[i].AccumulatedWaitSeconds;
            }
        }
        return maxWait;
    }

    public void Reset()
    {
        _vehicles.Clear();
        DischargedVehicleCount = 0;
        CumulativeExitedWaitSeconds = 0.0;
    }
}
