using TrafficSim.Core.Common;
using TrafficSim.Core.Controllers;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;
using TrafficSim.Core.Patterns;
using TrafficSim.Core.Physics;

namespace TrafficSim.Core.Engine;

/// <summary>
/// Core discrete-time &amp; continuous-ODE simulation coordinator (Observer Subject).
/// Pure C# headless engine with Constructor Injection for RNG, Factory, and Policy.
/// </summary>
public sealed class SimulationRunner
{
    private readonly List<ISimulationObserver> _observers = new();
    private readonly List<StepMetricsSnapshot> _history = new();
    private readonly IRandomGenerator _rng;
    private IVehicleFactory _vehicleFactory;
    private IdmKinematicsIntegrator _integrator;

    private int _nextVehicleId = 1;
    private int _totalSpawnedCount;

    public SimulationConfig Config { get; private set; }
    public Intersection Intersection { get; private set; }
    public TrafficLightController SignalController { get; private set; }

    public int CurrentStep { get; private set; }
    public double CurrentTimeSeconds { get; private set; }
    public bool IsCompleted => CurrentStep >= Config.MaxSimulationSteps;

    public IReadOnlyList<StepMetricsSnapshot> History => _history;

    public SimulationRunner(
        SimulationConfig config,
        IRandomGenerator rng,
        ISignalControlPolicy? customPolicy = null,
        IVehicleFactory? customVehicleFactory = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();

        Config = config;
        _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        _rng.Reset(config.RandomSeed);

        _vehicleFactory = customVehicleFactory
            ?? new MixedUrbanVehicleFactory(config.CarShare, config.BusShare, config.MotorbikeShare);
        _integrator = new IdmKinematicsIntegrator(config.IntegratorScheme);

        Intersection = new Intersection(
            config.LaneLengthMeters,
            config.StopLinePositionMeters,
            config.SaturationFlowVehPerHour);

        ISignalControlPolicy policy = customPolicy ?? SignalPolicyRegistry.Create(config.PolicyCode);
        SignalController = new TrafficLightController(Intersection, config.ToTimingPlan(), policy);

        RecordInitialSnapshot();
    }

    public void Subscribe(ISimulationObserver observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        if (!_observers.Contains(observer))
        {
            _observers.Add(observer);
        }
    }

    public void Unsubscribe(ISimulationObserver observer)
    {
        if (observer is not null)
        {
            _observers.Remove(observer);
        }
    }

    public void ChangePolicyAtRuntime(ISignalControlPolicy newPolicy)
    {
        SignalController.SetPolicy(newPolicy);
    }

    public void Reconfigure(SimulationConfig newConfig, ISignalControlPolicy? explicitPolicy = null)
    {
        ArgumentNullException.ThrowIfNull(newConfig);
        newConfig.Validate();

        Config = newConfig;
        _vehicleFactory = new MixedUrbanVehicleFactory(newConfig.CarShare, newConfig.BusShare, newConfig.MotorbikeShare);
        _integrator = new IdmKinematicsIntegrator(newConfig.IntegratorScheme);

        Intersection = new Intersection(
            newConfig.LaneLengthMeters,
            newConfig.StopLinePositionMeters,
            newConfig.SaturationFlowVehPerHour);

        ISignalControlPolicy policy = explicitPolicy ?? SignalPolicyRegistry.Create(newConfig.PolicyCode);
        SignalController = new TrafficLightController(Intersection, newConfig.ToTimingPlan(), policy);

        Reset();
    }

    /// <summary>
    /// Advances the entire traffic system by exactly one time step dt = Config.TimeStepSeconds.
    /// Sequence: SpawnStochasticArrivals -> SignalController.Tick -> Intersection.StepAllLanes -> CaptureSnapshot -> NotifyObservers.
    /// </summary>
    public StepMetricsSnapshot Step()
    {
        try
        {
            double dt = Config.TimeStepSeconds;

            SpawnArrivalsForStep(dt);
            SignalController.Tick(dt);
            Intersection.StepAllLanes(dt, _integrator);

            CurrentStep++;
            CurrentTimeSeconds = CurrentStep * dt;

            StepMetricsSnapshot snapshot = BuildSnapshot();
            _history.Add(snapshot);

            for (int i = 0; i < _observers.Count; i++)
            {
                _observers[i].OnStepCompleted(Intersection, snapshot);
            }

            return snapshot;
        }
        catch (TrafficSimulationException ex)
        {
            for (int i = 0; i < _observers.Count; i++)
            {
                _observers[i].OnSimulationError(ex);
            }
            throw;
        }
    }

    public StepMetricsSnapshot RunSteps(int stepCount)
    {
        NumericGuard.EnsurePositiveInt(stepCount, nameof(stepCount));
        StepMetricsSnapshot last = _history[^1];
        for (int i = 0; i < stepCount; i++)
        {
            last = Step();
        }
        return last;
    }

    public void Reset()
    {
        _rng.Reset(Config.RandomSeed);
        _nextVehicleId = 1;
        _totalSpawnedCount = 0;
        CurrentStep = 0;
        CurrentTimeSeconds = 0.0;
        _history.Clear();

        Intersection.Reset();
        SignalController.UpdateBaseTimingPlan(Config.ToTimingPlan());
        SignalController.Reset();

        StepMetricsSnapshot initial = BuildSnapshot();
        _history.Add(initial);

        for (int i = 0; i < _observers.Count; i++)
        {
            _observers[i].OnSimulationReset(Intersection, initial);
        }
    }

    private void RecordInitialSnapshot()
    {
        _history.Clear();
        _history.Add(BuildSnapshot());
    }

    private void SpawnArrivalsForStep(double dt)
    {
        ReadOnlySpan<ApproachDirection> directions =
        [
            ApproachDirection.North,
            ApproachDirection.South,
            ApproachDirection.East,
            ApproachDirection.West
        ];

        foreach (ApproachDirection dir in directions)
        {
            if (Config.MaxTargetVehicles > 0 && _totalSpawnedCount >= Config.MaxTargetVehicles)
            {
                break;
            }

            double lambdaPerSec = Config.GetArrivalRate(dir) / 3600.0;
            // Exact Poisson probability of >= 1 arrival in [t, t + dt]: p = 1 - exp(-lambda * dt)
            double arrivalProb = 1.0 - Math.Exp(-lambdaPerSec * dt);
            double sample = _rng.NextDouble();

            if (sample < arrivalProb)
            {
                Vehicle candidate = _vehicleFactory.CreateVehicle(
                    _nextVehicleId,
                    dir,
                    initialPositionS: 0.0,
                    initialSpeedMps: 8.5,
                    spawnTimeSeconds: CurrentTimeSeconds,
                    _rng);

                if (Intersection.GetLane(dir).TryEnqueueVehicle(candidate))
                {
                    _nextVehicleId++;
                    _totalSpawnedCount++;
                }
            }
        }
    }

    private StepMetricsSnapshot BuildSnapshot()
    {
        double throughputPerMin = CurrentTimeSeconds > 1e-6
            ? (Intersection.TotalExitedVehicles / CurrentTimeSeconds) * 60.0
            : 0.0;

        double remainingPhase = SignalController.CurrentState.ActiveAxis == SignalAxis.EastWest
            ? Intersection.EastWestLight.RemainingPhaseSeconds
            : Intersection.NorthSouthLight.RemainingPhaseSeconds;

        return new StepMetricsSnapshot(
            stepIndex: CurrentStep,
            timeSeconds: CurrentTimeSeconds,
            activePhaseName: SignalController.CurrentState.PhaseName,
            northSouthLight: Intersection.NorthSouthLight.CurrentColor,
            eastWestLight: Intersection.EastWestLight.CurrentColor,
            phaseRemainingSeconds: remainingPhase,
            northSouthQueueCount: Intersection.GetAxisQueueCount(SignalAxis.NorthSouth),
            eastWestQueueCount: Intersection.GetAxisQueueCount(SignalAxis.EastWest),
            activeVehicleCount: Intersection.TotalActiveVehicles,
            totalSpawnedCount: _totalSpawnedCount,
            totalExitedCount: Intersection.TotalExitedVehicles,
            meanSpeedMps: Intersection.ComputeMeanSpeedMps(),
            averageWaitTimeSeconds: Intersection.ComputeAverageWaitSeconds(),
            throughputVehiclesPerMin: throughputPerMin,
            policyName: SignalController.Policy.DisplayName);
    }
}
