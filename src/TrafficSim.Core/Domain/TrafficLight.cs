using TrafficSim.Core.Common;
using TrafficSim.Core.Exceptions;

namespace TrafficSim.Core.Domain;

/// <summary>
/// Domain entity representing a 3-aspect traffic signal head for an intersection movement axis.
/// Evaluates stop-line right-of-way including physical Yellow Dilemma Zone decision logic.
/// </summary>
public sealed class TrafficLight
{
    public SignalAxis Axis { get; }
    public LightColor CurrentColor { get; private set; }
    public double RemainingPhaseSeconds { get; private set; }

    public TrafficLight(SignalAxis axis, LightColor initialColor = LightColor.Red, double initialRemainingSeconds = 0.0)
    {
        if (axis == SignalAxis.AllRedClearance)
        {
            throw new InvalidParameterException(nameof(axis), "TrafficLight head must belong to NorthSouth or EastWest axis.");
        }

        Axis = axis;
        CurrentColor = initialColor;
        RemainingPhaseSeconds = NumericGuard.EnsureNonNegative(initialRemainingSeconds, nameof(initialRemainingSeconds));
    }

    public void UpdateSignalAspect(LightColor color, double remainingSeconds)
    {
        CurrentColor = color;
        RemainingPhaseSeconds = NumericGuard.EnsureNonNegative(remainingSeconds, nameof(remainingSeconds));
    }

    /// <summary>
    /// Determines whether an approaching vehicle must stop before the stop-line.
    /// During Yellow, vehicles closer than their comfortable stopping distance that can enter safely continue; others stop.
    /// </summary>
    public bool MustStopBeforeLine(double distanceToStopLineMeters, double currentSpeedMps, double comfortDecelB)
    {
        if (distanceToStopLineMeters < 0.0)
        {
            return false; // Already crossed stop-line; clear intersection
        }

        return CurrentColor switch
        {
            LightColor.Green => false,
            LightColor.Red => true,
            LightColor.Yellow => EvaluateYellowStopDecision(distanceToStopLineMeters, currentSpeedMps, comfortDecelB),
            _ => true
        };
    }

    private bool EvaluateYellowStopDecision(double distanceMeters, double speedMps, double comfortDecelB)
    {
        if (speedMps <= 0.5)
        {
            return true;
        }

        double safeStoppingDist = (speedMps * speedMps) / (2.0 * Math.Max(1.0, comfortDecelB));
        bool cannotStopComfortably = distanceMeters < safeStoppingDist;
        bool canReachBeforeRed = distanceMeters <= speedMps * Math.Max(0.5, RemainingPhaseSeconds);

        return !(cannotStopComfortably && canReachBeforeRed);
    }
}
