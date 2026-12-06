using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Common;

/// <summary>
/// Immutable Value Object defining green, yellow, and all-red clearance intervals (seconds) for a 2-axis cycle.
/// </summary>
public sealed class SignalTimingPlan
{
    public const double MinAllowableGreenSeconds = 4.0;
    public const double MaxAllowableGreenSeconds = 120.0;

    public double NorthSouthGreenSeconds { get; }
    public double EastWestGreenSeconds { get; }
    public double YellowSeconds { get; }
    public double AllRedSeconds { get; }

    /// <summary>
    /// Total lost time per cycle L = 2 * (Yellow + AllRed) (s).
    /// </summary>
    public double TotalLostTimeSeconds => 2.0 * (YellowSeconds + AllRedSeconds);

    /// <summary>
    /// Total signal cycle length C = G_NS + G_EW + L (s).
    /// </summary>
    public double CycleLengthSeconds => NorthSouthGreenSeconds + EastWestGreenSeconds + TotalLostTimeSeconds;

    public SignalTimingPlan(
        double northSouthGreenSeconds,
        double eastWestGreenSeconds,
        double yellowSeconds = 3.0,
        double allRedSeconds = 2.0)
    {
        NorthSouthGreenSeconds = NumericGuard.EnsureInRange(
            northSouthGreenSeconds, MinAllowableGreenSeconds, MaxAllowableGreenSeconds, nameof(northSouthGreenSeconds));
        EastWestGreenSeconds = NumericGuard.EnsureInRange(
            eastWestGreenSeconds, MinAllowableGreenSeconds, MaxAllowableGreenSeconds, nameof(eastWestGreenSeconds));
        YellowSeconds = NumericGuard.EnsureInRange(yellowSeconds, 1.0, 10.0, nameof(yellowSeconds));
        AllRedSeconds = NumericGuard.EnsureInRange(allRedSeconds, 0.5, 10.0, nameof(allRedSeconds));
    }

    public double GetGreenDuration(SignalAxis axis) => axis switch
    {
        SignalAxis.NorthSouth => NorthSouthGreenSeconds,
        SignalAxis.EastWest => EastWestGreenSeconds,
        _ => 0.0
    };

    public double ComputeGreenSplitRatio(SignalAxis axis) => GetGreenDuration(axis) / CycleLengthSeconds;

    public static SignalTimingPlan operator *(SignalTimingPlan plan, double greenScaleFactor)
    {
        ArgumentNullException.ThrowIfNull(plan);
        NumericGuard.EnsurePositive(greenScaleFactor, nameof(greenScaleFactor));
        double ns = Math.Clamp(plan.NorthSouthGreenSeconds * greenScaleFactor, MinAllowableGreenSeconds, MaxAllowableGreenSeconds);
        double ew = Math.Clamp(plan.EastWestGreenSeconds * greenScaleFactor, MinAllowableGreenSeconds, MaxAllowableGreenSeconds);
        return new SignalTimingPlan(ns, ew, plan.YellowSeconds, plan.AllRedSeconds);
    }
}
