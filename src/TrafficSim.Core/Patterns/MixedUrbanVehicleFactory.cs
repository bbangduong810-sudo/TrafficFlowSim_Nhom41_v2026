using TrafficSim.Core.Common;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.Core.Patterns;

/// <summary>
/// Concrete Factory (Factory Method Pattern) generating heterogeneous Vietnamese urban traffic (Car, Bus, Motorbike).
/// Preserves probability normalization invariant: P(Car) + P(Bus) + P(Motorbike) == 1.0.
/// </summary>
public sealed class MixedUrbanVehicleFactory : IVehicleFactory
{
    private const double NormalizationEps = 1e-6;

    public double CarShare { get; }
    public double BusShare { get; }
    public double MotorbikeShare { get; }
    public double SpeedScale { get; }

    public MixedUrbanVehicleFactory(
        double carShare = 0.40,
        double busShare = 0.10,
        double motorbikeShare = 0.50,
        double speedScale = 1.0)
    {
        NumericGuard.EnsureInRange(carShare, 0.0, 1.0, nameof(carShare));
        NumericGuard.EnsureInRange(busShare, 0.0, 1.0, nameof(busShare));
        NumericGuard.EnsureInRange(motorbikeShare, 0.0, 1.0, nameof(motorbikeShare));
        SpeedScale = NumericGuard.EnsureInRange(speedScale, 0.3, 2.0, nameof(speedScale));

        double sum = carShare + busShare + motorbikeShare;
        if (Math.Abs(sum - 1.0) > NormalizationEps)
        {
            if (sum <= NormalizationEps)
            {
                throw new InvalidParameterException("VehicleMix", "Sum of vehicle shares must be positive.");
            }
            CarShare = carShare / sum;
            BusShare = busShare / sum;
            MotorbikeShare = motorbikeShare / sum;
        }
        else
        {
            CarShare = carShare;
            BusShare = busShare;
            MotorbikeShare = motorbikeShare;
        }
    }

    public Vehicle CreateVehicle(
        int id,
        ApproachDirection direction,
        double initialPositionS,
        double initialSpeedMps,
        double spawnTimeSeconds,
        IRandomGenerator rng)
    {
        ArgumentNullException.ThrowIfNull(rng);
        double u = rng.NextDouble();
        var state = new KinematicState(initialPositionS, Math.Max(0.0, initialSpeedMps), 0.0);

        if (u < MotorbikeShare)
        {
            return new Motorbike(id, direction, state, spawnTimeSeconds, Motorbike.CreateDefaultIdm(SpeedScale));
        }

        if (u < MotorbikeShare + CarShare)
        {
            return new Car(id, direction, state, spawnTimeSeconds, Car.CreateDefaultIdm(SpeedScale));
        }

        return new Bus(id, direction, state, spawnTimeSeconds, Bus.CreateDefaultIdm(SpeedScale));
    }
}
