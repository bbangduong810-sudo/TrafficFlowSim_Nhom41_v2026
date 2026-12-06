using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Physics;

/// <summary>
/// Immutable Value Object encapsulating Intelligent Driver Model (IDM, Treiber et al. 2000) parameters.
/// Units: v0 (m/s), T (s), s0 (m), aMax (m/s^2), bComf (m/s^2), delta (dimensionless).
/// </summary>
public sealed class IdmParameters
{
    private const double MinEffectiveGapMeters = 0.10;
    private const double MaxEmergencyDecelMps2 = 9.0;

    public double DesiredSpeedV0 { get; }
    public double SafeTimeHeadwayT { get; }
    public double MinJamGapS0 { get; }
    public double MaxAccelA { get; }
    public double ComfortDecelB { get; }
    public double AccelerationExponentDelta { get; }

    public IdmParameters(
        double desiredSpeedV0,
        double safeTimeHeadwayT,
        double minJamGapS0,
        double maxAccelA,
        double comfortDecelB,
        double accelerationExponentDelta = 4.0)
    {
        DesiredSpeedV0 = NumericGuard.EnsurePositive(desiredSpeedV0, nameof(desiredSpeedV0));
        SafeTimeHeadwayT = NumericGuard.EnsurePositive(safeTimeHeadwayT, nameof(safeTimeHeadwayT));
        MinJamGapS0 = NumericGuard.EnsurePositive(minJamGapS0, nameof(minJamGapS0));
        MaxAccelA = NumericGuard.EnsurePositive(maxAccelA, nameof(maxAccelA));
        ComfortDecelB = NumericGuard.EnsurePositive(comfortDecelB, nameof(comfortDecelB));
        AccelerationExponentDelta = NumericGuard.EnsureInRange(
            accelerationExponentDelta, 1.0, 10.0, nameof(accelerationExponentDelta));
    }

    /// <summary>
    /// Computes desired dynamical gap: s*(v, dv) = s0 + max(0, v*T + (v * dv) / (2 * sqrt(a * b))).
    /// Here dv = v_ego - v_leader (approaching rate, positive when closing in).
    /// </summary>
    public double ComputeDesiredDynamicGap(double speedV, double approachingRateDeltaV)
    {
        NumericGuard.EnsureNonNegative(speedV, nameof(speedV));
        NumericGuard.EnsureFinite(approachingRateDeltaV, nameof(approachingRateDeltaV));

        double interactionDenom = 2.0 * Math.Sqrt(MaxAccelA * ComfortDecelB);
        double dynamicTerm = speedV * SafeTimeHeadwayT + (speedV * approachingRateDeltaV) / interactionDenom;
        return MinJamGapS0 + Math.Max(0.0, dynamicTerm);
    }

    /// <summary>
    /// Free-road acceleration (when s -> infinity): a_free(v) = a_max * (1 - (v / v0)^delta).
    /// </summary>
    public double ComputeFreeRoadAcceleration(double speedV)
    {
        NumericGuard.EnsureNonNegative(speedV, nameof(speedV));
        double speedRatio = speedV / DesiredSpeedV0;
        double accel = MaxAccelA * (1.0 - Math.Pow(speedRatio, AccelerationExponentDelta));
        return NumericGuard.EnsureFinite(accel, nameof(ComputeFreeRoadAcceleration));
    }

    /// <summary>
    /// Full IDM longitudinal acceleration: a(s, v, dv) = a_max * [1 - (v/v0)^delta - (s*(v, dv) / s)^2].
    /// </summary>
    public double ComputeAcceleration(double speedV, double netGapS, double approachingRateDeltaV)
    {
        NumericGuard.EnsureNonNegative(speedV, nameof(speedV));
        NumericGuard.EnsureFinite(netGapS, nameof(netGapS));
        NumericGuard.EnsureFinite(approachingRateDeltaV, nameof(approachingRateDeltaV));

        double freeAccel = ComputeFreeRoadAcceleration(speedV);
        if (netGapS >= 1e6)
        {
            return freeAccel;
        }

        double safeGap = Math.Max(netGapS, MinEffectiveGapMeters);
        double desiredGap = ComputeDesiredDynamicGap(speedV, approachingRateDeltaV);
        double gapRatio = desiredGap / safeGap;
        double interactionDecel = MaxAccelA * gapRatio * gapRatio;

        double rawAccel = freeAccel - interactionDecel;
        double clampedAccel = Math.Max(-MaxEmergencyDecelMps2, rawAccel);
        return NumericGuard.EnsureFinite(clampedAccel, nameof(ComputeAcceleration));
    }
}
