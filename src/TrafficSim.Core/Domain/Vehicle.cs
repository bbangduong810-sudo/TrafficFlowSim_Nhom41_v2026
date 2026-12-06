using TrafficSim.Core.Common;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Physics;

namespace TrafficSim.Core.Domain;

/// <summary>
/// Abstract domain entity representing a microscopic vehicle moving along an urban approach lane.
/// Preserves physical invariants (v &gt;= 0, L &gt; 0, PCU &gt; 0) and supports polymorphic dynamics (LSP).
/// </summary>
public abstract class Vehicle
{
    public const double QueueSpeedThresholdMps = 0.8;

    public int Id { get; }
    public VehicleKind Kind { get; }
    public ApproachDirection Direction { get; }
    public double LengthMeters { get; }
    public double WidthMeters { get; }
    public double PcuEquivalent { get; }
    public IdmParameters IdmParams { get; }

    public KinematicState State { get; private set; }
    public double AccumulatedWaitSeconds { get; private set; }
    public double SpawnTimeSeconds { get; }

    protected Vehicle(
        int id,
        VehicleKind kind,
        ApproachDirection direction,
        double lengthMeters,
        double widthMeters,
        double pcuEquivalent,
        IdmParameters idmParams,
        KinematicState initialState,
        double spawnTimeSeconds)
    {
        if (id <= 0)
        {
            throw new InvalidParameterException(nameof(id), "Vehicle ID must be positive.");
        }

        Id = id;
        Kind = kind;
        Direction = direction;
        LengthMeters = NumericGuard.EnsurePositive(lengthMeters, nameof(lengthMeters));
        WidthMeters = NumericGuard.EnsurePositive(widthMeters, nameof(widthMeters));
        PcuEquivalent = NumericGuard.EnsurePositive(pcuEquivalent, nameof(pcuEquivalent));
        IdmParams = idmParams ?? throw new ArgumentNullException(nameof(idmParams));
        State = initialState ?? throw new ArgumentNullException(nameof(initialState));
        SpawnTimeSeconds = NumericGuard.EnsureNonNegative(spawnTimeSeconds, nameof(spawnTimeSeconds));
        AccumulatedWaitSeconds = 0.0;
    }

    /// <summary>
    /// Rear bumper coordinate s_rear = s_front - Length (m).
    /// </summary>
    public double RearPositionS => State.PositionS - LengthMeters;

    public bool IsQueued(double stopLinePositionS) =>
        State.PositionS <= stopLinePositionS + 0.5 && State.SpeedV <= QueueSpeedThresholdMps;

    /// <summary>
    /// Polymorphic hook allowing vehicle subclasses to refine comfort/launch envelope while honoring LSP.
    /// </summary>
    protected virtual KinematicState RefineUpdatedState(KinematicState candidateState) => candidateState;

    /// <summary>
    /// Advances vehicle state over time step dt considering leader state at t_n and stop-line signal constraint.
    /// </summary>
    public void UpdateDynamics(
        double dt,
        IdmKinematicsIntegrator integrator,
        double? leaderRearPosAtTn,
        double leaderSpeedAtTn,
        double? leaderUpdatedRearPos,
        bool mustStopAtLine,
        double stopLinePositionS)
    {
        ArgumentNullException.ThrowIfNull(integrator);
        NumericGuard.EnsurePositive(dt, nameof(dt));

        double? effectiveObstaclePosS = leaderRearPosAtTn;
        double effectiveLeaderSpeedV = leaderSpeedAtTn;

        // If signal requires stopping and vehicle has not yet crossed stop-line, treat stop-line as virtual stationary obstacle
        if (mustStopAtLine && State.PositionS <= stopLinePositionS)
        {
            if (!effectiveObstaclePosS.HasValue || stopLinePositionS < effectiveObstaclePosS.Value)
            {
                effectiveObstaclePosS = stopLinePositionS;
                effectiveLeaderSpeedV = 0.0;
            }
        }

        KinematicState nextState = integrator.Step(
            State,
            IdmParams,
            dt,
            effectiveObstaclePosS,
            effectiveLeaderSpeedV);

        nextState = RefineUpdatedState(nextState);

        // Enforce strict physical non-overlap with stop-line when red
        if (mustStopAtLine && State.PositionS <= stopLinePositionS && nextState.PositionS > stopLinePositionS)
        {
            nextState = new KinematicState(stopLinePositionS, 0.0, 0.0);
        }

        // Enforce strict physical non-overlap with leader bumper at t_{n+1}
        if (leaderUpdatedRearPos.HasValue)
        {
            double maxAllowedFrontPos = leaderUpdatedRearPos.Value - 0.25;
            if (nextState.PositionS > maxAllowedFrontPos && maxAllowedFrontPos >= State.PositionS)
            {
                nextState = new KinematicState(maxAllowedFrontPos, Math.Min(nextState.SpeedV, leaderSpeedAtTn), nextState.AccelerationA);
            }
        }

        State = nextState;

        if (State.PositionS <= stopLinePositionS + 0.5 && State.SpeedV < QueueSpeedThresholdMps)
        {
            AccumulatedWaitSeconds += dt;
        }
    }

    /// <summary>
    /// Maps 1D lane longitudinal coordinate s (m) into 2D Euclidean world coordinates (m, m) centered at intersection (0, 0).
    /// </summary>
    public Vector2D ComputeWorldPosition(double intersectionCenterS, double laneLateralOffsetMeters = 2.2)
    {
        double signedOffsetFromCenter = State.PositionS - intersectionCenterS;
        return Direction switch
        {
            // Northbound (entering from North going South -> +Y downward or standard world coordinates: North is -Y moving to +Y)
            ApproachDirection.North => new Vector2D(-laneLateralOffsetMeters, signedOffsetFromCenter),
            // Southbound (entering from South moving North -> +Y to -Y)
            ApproachDirection.South => new Vector2D(laneLateralOffsetMeters, -signedOffsetFromCenter),
            // Westbound (entering from West moving East -> -X to +X)
            ApproachDirection.West => new Vector2D(signedOffsetFromCenter, laneLateralOffsetMeters),
            // Eastbound (entering from East moving West -> +X to -X)
            ApproachDirection.East => new Vector2D(-signedOffsetFromCenter, -laneLateralOffsetMeters),
            _ => Vector2D.Zero
        };
    }
}
