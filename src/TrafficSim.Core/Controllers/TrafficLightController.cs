using TrafficSim.Core.Common;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;
using TrafficSim.Core.Patterns;

namespace TrafficSim.Core.Controllers;

/// <summary>
/// Context class for both GoF State Pattern (ITrafficLightState) and Strategy Pattern (ISignalControlPolicy).
/// Orchestrates phase transitions and enforces intersection signal synchronization.
/// </summary>
public sealed class TrafficLightController
{
    public Intersection Intersection { get; }
    public SignalTimingPlan BaseTimingPlan { get; private set; }
    public ISignalControlPolicy Policy { get; private set; }
    public ITrafficLightState CurrentState { get; private set; }
    public int PhaseTransitionCount { get; private set; }

    public TrafficLightController(
        Intersection intersection,
        SignalTimingPlan baseTimingPlan,
        ISignalControlPolicy initialPolicy)
    {
        Intersection = intersection ?? throw new ArgumentNullException(nameof(intersection));
        BaseTimingPlan = baseTimingPlan ?? throw new ArgumentNullException(nameof(baseTimingPlan));
        Policy = initialPolicy ?? throw new ArgumentNullException(nameof(initialPolicy));

        CurrentState = new GreenPhaseState(SignalAxis.NorthSouth);
        CurrentState.Enter(this);
    }

    /// <summary>
    /// Swaps the signal control strategy at runtime without modifying controller or state machine code (OCP).
    /// </summary>
    public void SetPolicy(ISignalControlPolicy newPolicy)
    {
        Policy = newPolicy ?? throw new ArgumentNullException(nameof(newPolicy));
    }

    public void UpdateBaseTimingPlan(SignalTimingPlan newPlan)
    {
        BaseTimingPlan = newPlan ?? throw new ArgumentNullException(nameof(newPlan));
    }

    public void TransitionToState(ITrafficLightState nextState)
    {
        ArgumentNullException.ThrowIfNull(nextState);
        CurrentState = nextState;
        PhaseTransitionCount++;
        CurrentState.Enter(this);
    }

    public void SyncIntersectionLights(LightColor nsColor, LightColor ewColor, double remainingSeconds)
    {
        Intersection.ApplySignalState(nsColor, ewColor, remainingSeconds);
    }

    public void Tick(double dt)
    {
        NumericGuard.EnsurePositive(dt, nameof(dt));
        Policy.ObserveStep(Intersection, dt);
        CurrentState.Tick(this, dt);
    }

    public void Reset()
    {
        PhaseTransitionCount = 0;
        Policy.Reset();
        CurrentState = new GreenPhaseState(SignalAxis.NorthSouth);
        CurrentState.Enter(this);
    }
}
