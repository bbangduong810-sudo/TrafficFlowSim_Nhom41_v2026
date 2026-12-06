using TrafficSim.Core.Common;
using TrafficSim.Core.Controllers;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Interfaces;
using TrafficSim.Core.Physics;
using TrafficSim.Core.Tests.TestDoubles;
using TrafficSim.IO;
using Xunit;

namespace TrafficSim.Core.Tests;

/// <summary>
/// Deep Scientific Verification Suite (Criterion 5.2 &amp; 5.3):
/// Verifies Analytical ODE Solutions, Empirical Convergence Order p = log2(e(h)/e(h/2)),
/// Textbook Webster (1958) Optimal Timing, Vehicle Conservation Law, State Machine Mutual-Exclusion,
/// Deterministic Seed Reproducibility, Adaptive Control Superiority, and Live OCP Extension.
/// </summary>
public sealed class ScientificVerificationTests
{
    [Fact]
    public void SV01_AnalyticalIdmFreeRoadOde_HeunRk2MatchesExactClosedFormIntegral()
    {
        // Arrange: dv/dt = a_max * (1 - (v / v0)^4), v(0) = 0, v0 = 15 m/s, a_max = 2.0 m/s^2, t_end = 4.0 s
        var idm = new IdmParameters(15.0, 1.5, 2.0, 2.0, 3.0, 4.0);
        double tEnd = 4.0;
        double exactV = AnalyticalGroundTruth.SolveExactIdmFreeRoadSpeed(idm, tEnd);

        // Independently verify exactV satisfies the closed-form integral (v0 / 4a) * [ln((1+u)/(1-u)) + 2*atan(u)] == tEnd
        double u = exactV / 15.0;
        double reconstructedT = (15.0 / 8.0) * (Math.Log((1.0 + u) / (1.0 - u)) + 2.0 * Math.Atan(u));
        Assert.True(Math.Abs(reconstructedT - tEnd) <= 1e-11);

        // Act: Integrate numerically with Heun RK2 at dt = 0.01 s (400 steps)
        var integrator = new IdmKinematicsIntegrator(IntegrationScheme.HeunRk2);
        var state = new KinematicState(0.0, 0.0);
        for (int k = 0; k < 400; k++)
        {
            state = integrator.Step(state, idm, 0.01, leaderRearPositionS: null, leaderSpeedV: 0.0);
        }

        // Assert: Numerical error |v_num - v_exact| <= 1e-5 m/s
        double absError = Math.Abs(state.SpeedV - exactV);
        Assert.True(absError <= 1e-5, $"Expected Heun error <= 1e-5, got {absError:E4}");
    }

    [Fact]
    public void SV02_EmpiricalConvergenceOrder_EulerIsOrder1_And_HeunRk2IsOrder2()
    {
        // Arrange: Nonlinear free-road IDM acceleration from v(0) = 0 to T = 5.0 s
        var idm = new IdmParameters(15.0, 1.5, 2.0, 2.2, 3.0, 4.0);
        const double totalTime = 5.0;
        double exactSpeed = AnalyticalGroundTruth.SolveExactIdmFreeRoadSpeed(idm, totalTime);

        static double RunFinalSpeed(IntegrationScheme scheme, IdmParameters p, double h, int steps)
        {
            var solver = new IdmKinematicsIntegrator(scheme);
            var s = new KinematicState(0.0, 0.0);
            for (int i = 0; i < steps; i++)
            {
                s = solver.Step(s, p, h, null, 0.0);
            }
            return s.SpeedV;
        }

        // Act: Compare h = 0.20 s (25 steps) vs h/2 = 0.10 s (50 steps)
        double errEulerH = Math.Abs(RunFinalSpeed(IntegrationScheme.ExplicitEuler, idm, 0.20, 25) - exactSpeed);
        double errEulerHalfH = Math.Abs(RunFinalSpeed(IntegrationScheme.ExplicitEuler, idm, 0.10, 50) - exactSpeed);
        double orderEuler = AnalyticalGroundTruth.ComputeConvergenceOrder(errEulerH, errEulerHalfH);

        double errHeunH = Math.Abs(RunFinalSpeed(IntegrationScheme.HeunRk2, idm, 0.20, 25) - exactSpeed);
        double errHeunHalfH = Math.Abs(RunFinalSpeed(IntegrationScheme.HeunRk2, idm, 0.10, 50) - exactSpeed);
        double orderHeun = AnalyticalGroundTruth.ComputeConvergenceOrder(errHeunH, errHeunHalfH);

        // Assert: Explicit Euler p ~ 1.0 (O(h)), Heun RK2 p ~ 2.0 (O(h^2)), and Heun is vastly more accurate
        Assert.True(orderEuler >= 0.90 && orderEuler <= 1.10, $"Expected Euler order ~1.0, got {orderEuler:F3}");
        Assert.True(orderHeun >= 1.90 && orderHeun <= 2.10, $"Expected Heun RK2 order ~2.0, got {orderHeun:F3}");
        Assert.True(errHeunHalfH < errEulerHalfH * 0.05);
    }

    [Fact]
    public void SV03_Webster1958AnalyticalFormula_MatchesTextbookCycleAndSplits()
    {
        // Textbook case: Y_yellow = 3s, AllRed = 2s => Lost time L = 2*(3+2) = 10 s.
        // Saturation s = 1800 veh/h; q_NS = 630 veh/h (y_NS = 0.35), q_EW = 450 veh/h (y_EW = 0.25) => Y = 0.60.
        // Exact Webster C_opt = (1.5*10 + 5) / (1 - 0.60) = 20 / 0.40 = 50.0 s.
        // Total effective green = 50 - 10 = 40.0 s => G_NS = 40*(0.35/0.60) = 23.333333 s, G_EW = 40*(0.25/0.60) = 16.666667 s.
        SignalTimingPlan plan = WebsterOptimalPolicy.ComputeAnalyticalWebsterPlan(
            criticalFlowNsVehPerHour: 630.0,
            criticalFlowEwVehPerHour: 450.0,
            saturationFlowVehPerHour: 1800.0,
            yellowSeconds: 3.0,
            allRedSeconds: 2.0);

        Assert.True(Math.Abs(plan.CycleLengthSeconds - 50.0) <= 1e-6);
        Assert.True(Math.Abs(plan.NorthSouthGreenSeconds - (70.0 / 3.0)) <= 1e-6);
        Assert.True(Math.Abs(plan.EastWestGreenSeconds - (50.0 / 3.0)) <= 1e-6);

        // Oversaturated edge case (Y = 1.4 > 1.0): must remain bounded and finite without division-by-zero
        SignalTimingPlan oversatPlan = WebsterOptimalPolicy.ComputeAnalyticalWebsterPlan(1400.0, 1200.0, 1800.0);
        Assert.True(oversatPlan.CycleLengthSeconds <= 130.0 + 1e-6);
    }

    [Theory]
    [InlineData("FIXED")]
    [InlineData("WEBSTER")]
    [InlineData("MAX_PRESSURE")]
    public void SV04_ConservationOfVehicles_HoldsStrictlyAtEveryStepForAllPolicies(string policyCode)
    {
        var cfg = new SimulationConfig
        {
            PolicyCode = policyCode,
            TimeStepSeconds = 0.20,
            MaxSimulationSteps = 600,
            RandomSeed = 202641,
            NorthArrivalVehPerHour = 750.0,
            SouthArrivalVehPerHour = 700.0,
            EastArrivalVehPerHour = 400.0,
            WestArrivalVehPerHour = 380.0
        };

        var runner = new SimulationRunner(cfg, new DeterministicRandomGenerator(cfg.RandomSeed));
        for (int step = 0; step < 600; step++)
        {
            StepMetricsSnapshot snap = runner.Step();
            Assert.True(
                snap.IsConservationSatisfied(),
                $"Conservation violated at step {step}: Spawned={snap.TotalSpawnedCount}, Active={snap.ActiveVehicleCount}, Exited={snap.TotalExitedCount}");
        }
    }

    [Fact]
    public void SV05_StateMachineSafetyInvariants_StrictPhaseSequenceAndZeroConflicts()
    {
        var cfg = new SimulationConfig
        {
            PolicyCode = "MAX_PRESSURE",
            TimeStepSeconds = 0.20,
            MaxSimulationSteps = 900,
            RandomSeed = 777
        };

        var runner = new SimulationRunner(cfg, new DeterministicRandomGenerator(777));
        var spy = new SpySimulationObserver();
        runner.Subscribe(spy);

        string prevPhase = runner.SignalController.CurrentState.PhaseName;
        var observedTransitions = new List<(string From, string To)>();

        for (int k = 0; k < 900; k++)
        {
            runner.Step();
            string curPhase = runner.SignalController.CurrentState.PhaseName;
            if (curPhase != prevPhase)
            {
                observedTransitions.Add((prevPhase, curPhase));
                prevPhase = curPhase;
            }
        }

        Assert.False(spy.DetectedAnyPhaseConflict);
        Assert.NotEmpty(observedTransitions);

        // Verify legal discrete-event transition grammar:
        // NS_Green -> NS_Yellow -> AllRed_To_EW -> EW_Green -> EW_Yellow -> AllRed_To_NS -> NS_Green
        foreach (var (from, to) in observedTransitions)
        {
            bool isLegal = (from, to) switch
            {
                ("NS_Green", "NS_Yellow") => true,
                ("NS_Yellow", "AllRed_To_EW") => true,
                ("AllRed_To_EW", "EW_Green") => true,
                ("EW_Green", "EW_Yellow") => true,
                ("EW_Yellow", "AllRed_To_NS") => true,
                ("AllRed_To_NS", "NS_Green") => true,
                _ => false
            };
            Assert.True(isLegal, $"Illegal state transition detected: {from} -> {to}");
        }
    }

    [Fact]
    public void SV06_DeterministicSeedReproducibility_IdenticalOutputsAcrossRuns()
    {
        var cfg = new SimulationConfig
        {
            PolicyCode = "MAX_PRESSURE",
            TimeStepSeconds = 0.20,
            MaxSimulationSteps = 400,
            RandomSeed = 202641
        };

        var cfgDiffSeed = new SimulationConfig
        {
            PolicyCode = "MAX_PRESSURE",
            TimeStepSeconds = 0.20,
            MaxSimulationSteps = 400,
            RandomSeed = 999999
        };

        var runA = new SimulationRunner(cfg, new DeterministicRandomGenerator(202641));
        var runB = new SimulationRunner(cfg, new DeterministicRandomGenerator(202641));
        var runDifferentSeed = new SimulationRunner(cfgDiffSeed, new DeterministicRandomGenerator(999999));

        StepMetricsSnapshot finalA = runA.RunSteps(400);
        StepMetricsSnapshot finalB = runB.RunSteps(400);
        StepMetricsSnapshot finalDiff = runDifferentSeed.RunSteps(400);

        for (int i = 0; i < runA.History.Count; i++)
        {
            StepMetricsSnapshot sa = runA.History[i];
            StepMetricsSnapshot sb = runB.History[i];
            Assert.Equal(sa.TotalSpawnedCount, sb.TotalSpawnedCount);
            Assert.Equal(sa.TotalExitedCount, sb.TotalExitedCount);
            Assert.True(Math.Abs(sa.MeanSpeedMps - sb.MeanSpeedMps) <= 1e-12);
            Assert.True(Math.Abs(sa.AverageWaitTimeSeconds - sb.AverageWaitTimeSeconds) <= 1e-12);
        }

        Assert.True(finalA.TotalSpawnedCount > 20);
        Assert.NotEqual(finalA.MeanSpeedMps, finalDiff.MeanSpeedMps);
    }

    [Fact]
    public void SV07_DegenerateAsymmetricTraffic_MaxPressureSignificantlyReducesWaitVsFixedCycle()
    {
        // Preset 04 style: Heavy North-South stream (850 veh/h each), zero East-West stream (0 veh/h)
        SimulationConfig MakeConfig(string policy) => new()
        {
            PolicyCode = policy,
            TimeStepSeconds = 0.20,
            MaxSimulationSteps = 1200,
            RandomSeed = 202604,
            NorthArrivalVehPerHour = 850.0,
            SouthArrivalVehPerHour = 820.0,
            EastArrivalVehPerHour = 0.0,
            WestArrivalVehPerHour = 0.0,
            NorthSouthGreenSeconds = 20.0,
            EastWestGreenSeconds = 20.0
        };

        var fixedRunner = new SimulationRunner(MakeConfig("FIXED"), new DeterministicRandomGenerator(202604));
        var adaptiveRunner = new SimulationRunner(MakeConfig("MAX_PRESSURE"), new DeterministicRandomGenerator(202604));

        StepMetricsSnapshot fixedResult = fixedRunner.RunSteps(1200);
        StepMetricsSnapshot adaptiveResult = adaptiveRunner.RunSteps(1200);

        // Max-Pressure holds NS green because opposing EW pressure is 0, slashing average delay dramatically
        Assert.True(
            adaptiveResult.AverageWaitTimeSeconds < fixedResult.AverageWaitTimeSeconds * 0.45,
            $"Expected MaxPressure wait ({adaptiveResult.AverageWaitTimeSeconds:F2}s) < 45% of Fixed wait ({fixedResult.AverageWaitTimeSeconds:F2}s)");
        Assert.True(adaptiveResult.TotalExitedCount >= fixedResult.TotalExitedCount);
    }

    [Fact]
    public void SV08_LiveOcpExtension_NewCustomPolicyPlugsInAtRuntimeWithZeroCoreEdits()
    {
        // Simulate Live OCP defense task: create a brand-new Longest-Queue-First policy and plug in at runtime
        SignalPolicyRegistry.Register("LQF_DEMO", () => new LongestQueueFirstCustomPolicy());

        var cfg = new SimulationConfig { PolicyCode = "FIXED", TimeStepSeconds = 0.2, RandomSeed = 55 };
        var runner = new SimulationRunner(cfg, new DeterministicRandomGenerator(55));
        runner.RunSteps(20);

        ISignalControlPolicy custom = SignalPolicyRegistry.Create("LQF_DEMO");
        runner.ChangePolicyAtRuntime(custom);
        StepMetricsSnapshot snap = runner.RunSteps(30);

        Assert.Equal("Longest-Queue-First (OCP)", snap.PolicyName);
        Assert.True(snap.IsConservationSatisfied());
    }

    private sealed class LongestQueueFirstCustomPolicy : ISignalControlPolicy
    {
        public string PolicyCode => "LQF_DEMO";
        public string DisplayName => "Longest-Queue-First (OCP)";

        public double ComputeGreenDuration(SignalAxis axis, Intersection intersection, SignalTimingPlan basePlan)
        {
            int q = intersection.GetAxisQueueCount(axis);
            return Math.Clamp(8.0 + q * 2.0, 8.0, 45.0);
        }

        public bool ShouldTerminateGreenEarly(
            SignalAxis activeAxis,
            double elapsedGreenSeconds,
            Intersection intersection,
            SignalTimingPlan basePlan)
        {
            if (elapsedGreenSeconds < 8.0) return false;
            SignalAxis other = activeAxis == SignalAxis.NorthSouth ? SignalAxis.EastWest : SignalAxis.NorthSouth;
            return intersection.GetAxisQueueCount(activeAxis) == 0 && intersection.GetAxisQueueCount(other) > 0;
        }

        public void ObserveStep(Intersection intersection, double dt) { }
        public void Reset() { }
    }
}
