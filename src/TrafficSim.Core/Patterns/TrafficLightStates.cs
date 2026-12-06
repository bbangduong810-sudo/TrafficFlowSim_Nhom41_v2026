using TrafficSim.Core.Common;
using TrafficSim.Core.Controllers;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.Core.Patterns;

/// <summary>
/// Concrete State (GoF State Pattern): Active Green movement for either North-South or East-West axis.
/// Delegates target duration and early gap-out/pressure termination to the active ISignalControlPolicy.
/// </summary>
public sealed class GreenPhaseState : ITrafficLightState
{
    private double _elapsedSeconds;
    private double _targetGreenSeconds;

    public SignalAxis ActiveAxis { get; }
    public string PhaseName => ActiveAxis == SignalAxis.NorthSouth ? "NS_Green" : "EW_Green";
    public LightColor NorthSouthAspect => ActiveAxis == SignalAxis.NorthSouth ? LightColor.Green : LightColor.Red;
    public LightColor EastWestAspect => ActiveAxis == SignalAxis.EastWest ? LightColor.Green : LightColor.Red;

    public GreenPhaseState(SignalAxis axis)
    {
        if (axis == SignalAxis.AllRedClearance)
        {
            throw new InvalidParameterException(nameof(axis), "GreenPhaseState requires NorthSouth or EastWest axis.");
        }
        ActiveAxis = axis;
    }

    public void Enter(TrafficLightController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        _elapsedSeconds = 0.0;
        _targetGreenSeconds = controller.Policy.ComputeGreenDuration(
            ActiveAxis,
            controller.Intersection,
            controller.BaseTimingPlan);

        controller.SyncIntersectionLights(NorthSouthAspect, EastWestAspect, _targetGreenSeconds);
    }

    public void Tick(TrafficLightController controller, double dt)
    {
        ArgumentNullException.ThrowIfNull(controller);
        NumericGuard.EnsurePositive(dt, nameof(dt));

        _elapsedSeconds += dt;
        bool hasOpposingDemand = CheckOpposingDemand(controller);
        bool earlySwitch = controller.Policy.ShouldTerminateGreenEarly(
            ActiveAxis,
            _elapsedSeconds,
            controller.Intersection,
            controller.BaseTimingPlan);

        bool timeExpired = _elapsedSeconds >= _targetGreenSeconds
            && (controller.Policy.PolicyCode == "FIXED" || hasOpposingDemand || _elapsedSeconds >= 120.0);

        if (timeExpired || earlySwitch)
        {
            // Guard: Green MUST always transition through Yellow clearance (never directly to Red or opposing Green)
            controller.TransitionToState(new YellowPhaseState(ActiveAxis));
            return;
        }

        double remaining = Math.Max(0.0, _targetGreenSeconds - _elapsedSeconds);
        controller.SyncIntersectionLights(NorthSouthAspect, EastWestAspect, remaining);
    }

    private bool CheckOpposingDemand(TrafficLightController controller)
    {
        SignalAxis opposing = ActiveAxis == SignalAxis.NorthSouth ? SignalAxis.EastWest : SignalAxis.NorthSouth;
        return controller.Intersection.GetAxisPressure(opposing, 0.0) > 1e-6;
    }
}

/// <summary>
/// Concrete State (GoF State Pattern): Mandatory Yellow transition warning interval before All-Red clearance.
/// </summary>
public sealed class YellowPhaseState : ITrafficLightState
{
    private double _elapsedSeconds;
    private double _yellowDurationSeconds;

    public SignalAxis ActiveAxis { get; }
    public string PhaseName => ActiveAxis == SignalAxis.NorthSouth ? "NS_Yellow" : "EW_Yellow";
    public LightColor NorthSouthAspect => ActiveAxis == SignalAxis.NorthSouth ? LightColor.Yellow : LightColor.Red;
    public LightColor EastWestAspect => ActiveAxis == SignalAxis.EastWest ? LightColor.Yellow : LightColor.Red;

    public YellowPhaseState(SignalAxis endingAxis)
    {
        if (endingAxis == SignalAxis.AllRedClearance)
        {
            throw new InvalidParameterException(nameof(endingAxis), "YellowPhaseState requires NorthSouth or EastWest axis.");
        }
        ActiveAxis = endingAxis;
    }

    public void Enter(TrafficLightController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        _elapsedSeconds = 0.0;
        _yellowDurationSeconds = controller.BaseTimingPlan.YellowSeconds;
        controller.SyncIntersectionLights(NorthSouthAspect, EastWestAspect, _yellowDurationSeconds);
    }

    public void Tick(TrafficLightController controller, double dt)
    {
        ArgumentNullException.ThrowIfNull(controller);
        NumericGuard.EnsurePositive(dt, nameof(dt));

        _elapsedSeconds += dt;
        if (_elapsedSeconds >= _yellowDurationSeconds)
        {
            SignalAxis nextGreenAxis = ActiveAxis == SignalAxis.NorthSouth
                ? SignalAxis.EastWest
                : SignalAxis.NorthSouth;
            controller.TransitionToState(new AllRedClearanceState(nextGreenAxis));
            return;
        }

        double remaining = Math.Max(0.0, _yellowDurationSeconds - _elapsedSeconds);
        controller.SyncIntersectionLights(NorthSouthAspect, EastWestAspect, remaining);
    }
}

/// <summary>
/// Concrete State (GoF State Pattern): All-Red safety clearance interval ensuring conflict box is clear before opposing Green.
/// </summary>
public sealed class AllRedClearanceState : ITrafficLightState
{
    private double _elapsedSeconds;
    private double _allRedDurationSeconds;
    private readonly SignalAxis _nextAxis;

    public SignalAxis ActiveAxis => SignalAxis.AllRedClearance;
    public string PhaseName => _nextAxis == SignalAxis.EastWest ? "AllRed_To_EW" : "AllRed_To_NS";
    public LightColor NorthSouthAspect => LightColor.Red;
    public LightColor EastWestAspect => LightColor.Red;

    public AllRedClearanceState(SignalAxis nextAxis)
    {
        if (nextAxis == SignalAxis.AllRedClearance)
        {
            throw new InvalidParameterException(nameof(nextAxis), "Next axis after All-Red must be NorthSouth or EastWest.");
        }
        _nextAxis = nextAxis;
    }

    public void Enter(TrafficLightController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        _elapsedSeconds = 0.0;
        _allRedDurationSeconds = controller.BaseTimingPlan.AllRedSeconds;
        controller.SyncIntersectionLights(LightColor.Red, LightColor.Red, _allRedDurationSeconds);
    }

    public void Tick(TrafficLightController controller, double dt)
    {
        ArgumentNullException.ThrowIfNull(controller);
        NumericGuard.EnsurePositive(dt, nameof(dt));

        _elapsedSeconds += dt;
        if (_elapsedSeconds >= _allRedDurationSeconds)
        {
            controller.TransitionToState(new GreenPhaseState(_nextAxis));
            return;
        }

        double remaining = Math.Max(0.0, _allRedDurationSeconds - _elapsedSeconds);
        controller.SyncIntersectionLights(LightColor.Red, LightColor.Red, remaining);
    }
}
