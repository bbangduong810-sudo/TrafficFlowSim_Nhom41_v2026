using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Common;

/// <summary>
/// Immutable Value Object representing 1D longitudinal vehicle kinematics in SI units (m, m/s, m/s^2).
/// </summary>
public sealed class KinematicState
{
    public double PositionS { get; }
    public double SpeedV { get; }
    public double AccelerationA { get; }

    public KinematicState(double positionS, double speedV, double accelerationA = 0.0)
    {
        PositionS = NumericGuard.EnsureFinite(positionS, nameof(positionS));
        SpeedV = NumericGuard.EnsureNonNegative(speedV, nameof(speedV));
        AccelerationA = NumericGuard.EnsureFinite(accelerationA, nameof(accelerationA));
    }

    /// <summary>
    /// Specific kinetic energy per unit mass: e_k = 0.5 * v^2 (J/kg = m^2/s^2).
    /// </summary>
    public double SpecificKineticEnergy() => 0.5 * SpeedV * SpeedV;

    /// <summary>
    /// Theoretical constant-deceleration stopping distance: d_stop = v^2 / (2 * b) (m).
    /// </summary>
    public double ComputeStoppingDistance(double comfortDecelerationB)
    {
        NumericGuard.EnsurePositive(comfortDecelerationB, nameof(comfortDecelerationB));
        return (SpeedV * SpeedV) / (2.0 * comfortDecelerationB);
    }

    public bool NearEquals(KinematicState other, double tolerance = 1e-6)
    {
        ArgumentNullException.ThrowIfNull(other);
        NumericGuard.EnsurePositive(tolerance, nameof(tolerance));
        return Math.Abs(PositionS - other.PositionS) <= tolerance
            && Math.Abs(SpeedV - other.SpeedV) <= tolerance
            && Math.Abs(AccelerationA - other.AccelerationA) <= tolerance;
    }

    public override string ToString() =>
        $"s={PositionS:F2} m, v={SpeedV:F2} m/s, a={AccelerationA:F2} m/s^2";
}
