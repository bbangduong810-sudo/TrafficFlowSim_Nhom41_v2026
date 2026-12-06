using TrafficSim.Core.Common;
using TrafficSim.Core.Physics;

namespace TrafficSim.Core.Domain;

/// <summary>
/// Standard urban passenger car (L = 4.5 m, W = 1.8 m, PCU = 1.0, v0 = 13.89 m/s ~ 50 km/h).
/// </summary>
public sealed class Car : Vehicle
{
    public const double DefaultLengthMeters = 4.5;
    public const double DefaultWidthMeters = 1.8;
    public const double DefaultPcu = 1.0;

    public static IdmParameters CreateDefaultIdm(double speedScale = 1.0) =>
        new(
            desiredSpeedV0: 13.89 * speedScale,
            safeTimeHeadwayT: 1.4,
            minJamGapS0: 2.0,
            maxAccelA: 2.2,
            comfortDecelB: 3.0);

    public Car(
        int id,
        ApproachDirection direction,
        KinematicState initialState,
        double spawnTimeSeconds,
        IdmParameters? customIdm = null)
        : base(
            id,
            VehicleKind.Car,
            direction,
            DefaultLengthMeters,
            DefaultWidthMeters,
            DefaultPcu,
            customIdm ?? CreateDefaultIdm(),
            initialState,
            spawnTimeSeconds)
    {
    }
}

/// <summary>
/// Urban public transit bus (L = 11.0 m, W = 2.5 m, PCU = 2.5, v0 = 11.11 m/s ~ 40 km/h).
/// Overrides comfort deceleration refinement to protect standing passengers.
/// </summary>
public sealed class Bus : Vehicle
{
    public const double DefaultLengthMeters = 11.0;
    public const double DefaultWidthMeters = 2.5;
    public const double DefaultPcu = 2.5;
    private const double PassengerComfortDecelLimit = -4.2;

    public static IdmParameters CreateDefaultIdm(double speedScale = 1.0) =>
        new(
            desiredSpeedV0: 11.11 * speedScale,
            safeTimeHeadwayT: 2.0,
            minJamGapS0: 3.0,
            maxAccelA: 1.3,
            comfortDecelB: 2.0);

    public Bus(
        int id,
        ApproachDirection direction,
        KinematicState initialState,
        double spawnTimeSeconds,
        IdmParameters? customIdm = null)
        : base(
            id,
            VehicleKind.Bus,
            direction,
            DefaultLengthMeters,
            DefaultWidthMeters,
            DefaultPcu,
            customIdm ?? CreateDefaultIdm(),
            initialState,
            spawnTimeSeconds)
    {
    }

    protected override KinematicState RefineUpdatedState(KinematicState candidateState)
    {
        if (candidateState.AccelerationA < PassengerComfortDecelLimit)
        {
            return new KinematicState(
                candidateState.PositionS,
                candidateState.SpeedV,
                PassengerComfortDecelLimit);
        }
        return candidateState;
    }
}

/// <summary>
/// Agile urban motorbike characteristic of Vietnamese traffic (L = 2.0 m, W = 0.8 m, PCU = 0.3, v0 = 12.5 m/s ~ 45 km/h).
/// </summary>
public sealed class Motorbike : Vehicle
{
    public const double DefaultLengthMeters = 2.0;
    public const double DefaultWidthMeters = 0.8;
    public const double DefaultPcu = 0.3;

    public static IdmParameters CreateDefaultIdm(double speedScale = 1.0) =>
        new(
            desiredSpeedV0: 12.50 * speedScale,
            safeTimeHeadwayT: 0.9,
            minJamGapS0: 1.2,
            maxAccelA: 2.9,
            comfortDecelB: 3.6);

    public Motorbike(
        int id,
        ApproachDirection direction,
        KinematicState initialState,
        double spawnTimeSeconds,
        IdmParameters? customIdm = null)
        : base(
            id,
            VehicleKind.Motorbike,
            direction,
            DefaultLengthMeters,
            DefaultWidthMeters,
            DefaultPcu,
            customIdm ?? CreateDefaultIdm(),
            initialState,
            spawnTimeSeconds)
    {
    }

    protected override KinematicState RefineUpdatedState(KinematicState candidateState)
    {
        // Agile start-up response from standstill
        if (State.SpeedV < 2.0 && candidateState.AccelerationA > 0.0)
        {
            double boostedAccel = Math.Min(IdmParams.MaxAccelA * 1.1, candidateState.AccelerationA * 1.05);
            return new KinematicState(candidateState.PositionS, candidateState.SpeedV, boostedAccel);
        }
        return candidateState;
    }
}
