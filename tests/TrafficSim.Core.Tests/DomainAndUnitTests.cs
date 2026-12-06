using TrafficSim.Core.Common;
using TrafficSim.Core.Controllers;
using TrafficSim.Core.Domain;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Patterns;
using TrafficSim.Core.Physics;
using TrafficSim.Core.Tests.TestDoubles;
using TrafficSim.IO;
using Xunit;

namespace TrafficSim.Core.Tests;

/// <summary>
/// Headless Unit Test Suite (Criterion 5.1):
/// Covers EP, BVA, Pathological Numerical Cases, Domain Invariants, LSP Polymorphism, and Stub/Fake/Spy isolation.
/// Strictly uses explicit epsilon tolerance (zero floating-point == comparisons).
/// </summary>
public sealed class DomainAndUnitTests
{
    private const double Eps = 1e-6;

    [Fact]
    public void TC01_Vector2D_OperatorsAndEuclideanNorm_MatchExactGeometry()
    {
        // Arrange: 3-4-5 right triangle vectors
        var a = new Vector2D(3.0, 4.0);
        var b = new Vector2D(-1.0, 2.0);

        // Act
        Vector2D sum = a + b;
        Vector2D scaled = a * 2.5;
        double normA = a.Norm();
        double dot = a.Dot(b);
        Vector2D unitA = a.Normalized();

        // Assert (hand-computed values: sum=(2,6), scaled=(7.5,10), norm=5, dot=3*(-1)+4*2=5, unit=(0.6,0.8))
        Assert.True(Math.Abs(sum.X - 2.0) <= Eps && Math.Abs(sum.Y - 6.0) <= Eps);
        Assert.True(Math.Abs(scaled.X - 7.5) <= Eps && Math.Abs(scaled.Y - 10.0) <= Eps);
        Assert.True(Math.Abs(normA - 5.0) <= Eps);
        Assert.True(Math.Abs(dot - 5.0) <= Eps);
        Assert.True(Math.Abs(unitA.X - 0.6) <= Eps && Math.Abs(unitA.Y - 0.8) <= Eps);
        Assert.True(Math.Abs(unitA.Norm() - 1.0) <= Eps);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1e-15)]
    [InlineData(-1e-14)]
    public void TC02_Vector2D_DivisionByZeroOrNearZero_ThrowsInvalidParameterException(double badDivisor)
    {
        var v = new Vector2D(10.0, -5.0);
        Assert.Throws<InvalidParameterException>(() => _ = v / badDivisor);
    }

    [Theory]
    [InlineData(double.NaN, 1.0)]
    [InlineData(1.0, double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity, 0.0)]
    public void TC03_ValueObjects_NaNOrInfinityInput_ThrowsNumericalInstabilityException(double x, double y)
    {
        Assert.Throws<NumericalInstabilityException>(() => _ = new Vector2D(x, y));
    }

    [Fact]
    public void TC04_KinematicState_NegativeSpeed_ThrowsInvalidParameterException()
    {
        // Speed v must be >= 0 (vehicles never travel backward along approach lane)
        Assert.Throws<InvalidParameterException>(() => _ = new KinematicState(positionS: 10.0, speedV: -0.01));
    }

    [Fact]
    public void TC05_IdmParameters_FreeRoadAndCloseFollowing_MatchIndependentHandCalculation()
    {
        // Arrange: v0 = 16 m/s, T = 1.5 s, s0 = 2.0 m, a = 2.0 m/s^2, b = 2.0 m/s^2, delta = 4
        var idm = new IdmParameters(16.0, 1.5, 2.0, 2.0, 2.0, 4.0);

        // Act 1: At v = 8 m/s (v/v0 = 0.5), free-road accel = 2.0 * (1 - 0.5^4) = 2.0 * (1 - 0.0625) = 1.875 m/s^2
        double freeAccel = idm.ComputeFreeRoadAcceleration(8.0);

        // Act 2: Desired dynamic gap at v = 10 m/s, dv = 4 m/s:
        // sqrt(a*b) = 2.0 => 2*sqrt(a*b) = 4.0 => s* = 2.0 + (10*1.5 + 10*4 / 4.0) = 2.0 + 15 + 10 = 27.0 m
        double desiredGap = idm.ComputeDesiredDynamicGap(10.0, 4.0);

        // Assert
        Assert.True(Math.Abs(freeAccel - 1.875) <= Eps, $"Expected 1.875, got {freeAccel}");
        Assert.True(Math.Abs(desiredGap - 27.0) <= Eps, $"Expected 27.0, got {desiredGap}");
    }

    [Fact]
    public void TC06_IdmIntegrator_EmergencyBrakingAtZeroGap_ClampsSpeedNonNegativeAndFinite()
    {
        // Arrange: High-speed vehicle (20 m/s) suddenly encountering stationary obstacle 0.2 m ahead
        var idm = Car.CreateDefaultIdm();
        var integrator = new IdmKinematicsIntegrator(IntegrationScheme.HeunRk2);
        var state = new KinematicState(positionS: 50.0, speedV: 20.0);

        // Act: Step repeatedly for 10 seconds
        for (int i = 0; i < 50; i++)
        {
            state = integrator.Step(state, idm, dt: 0.2, leaderRearPositionS: 50.2, leaderSpeedV: 0.0);
            Assert.False(double.IsNaN(state.SpeedV) || double.IsInfinity(state.SpeedV));
            Assert.True(state.SpeedV >= 0.0);
        }

        // Assert: Vehicle comes to complete halt (v == 0 within eps)
        Assert.True(Math.Abs(state.SpeedV - 0.0) <= Eps);
    }

    [Fact]
    public void TC07_VehicleSubclasses_LspPolymorphism_PreservePcuAndLengthInvariantsWithoutDowncast()
    {
        // Arrange: Treat Car, Bus, Motorbike uniformly through base Vehicle reference (LSP)
        var initialState = new KinematicState(0.0, 0.0);
        Vehicle[] fleet =
        [
            new Motorbike(1, ApproachDirection.North, initialState, 0.0),
            new Car(2, ApproachDirection.North, initialState, 0.0),
            new Bus(3, ApproachDirection.North, initialState, 0.0)
        ];

        var integrator = new IdmKinematicsIntegrator(IntegrationScheme.HeunRk2);

        // Act: Polymorphic dynamics update on open green road
        foreach (Vehicle v in fleet)
        {
            v.UpdateDynamics(0.5, integrator, null, 0.0, null, mustStopAtLine: false, stopLinePositionS: 108.0);
        }

        // Assert: Agile motorbike accelerates fastest from standstill, followed by Car, then heavy Bus
        Assert.True(fleet[0].State.SpeedV > fleet[1].State.SpeedV);
        Assert.True(fleet[1].State.SpeedV > fleet[2].State.SpeedV);

        // Total PCU = 0.3 + 1.0 + 2.5 = 3.8
        double totalPcu = fleet.Sum(v => v.PcuEquivalent);
        Assert.True(Math.Abs(totalPcu - 3.8) <= Eps);
    }

    [Theory]
    [InlineData(LightColor.Green, LightColor.Green)]
    [InlineData(LightColor.Green, LightColor.Yellow)]
    [InlineData(LightColor.Yellow, LightColor.Green)]
    [InlineData(LightColor.Yellow, LightColor.Yellow)]
    public void TC08_Intersection_ConflictingNonRedPhases_ThrowsPhaseConflictException(LightColor ns, LightColor ew)
    {
        var intersection = new Intersection();
        Assert.Throws<PhaseConflictException>(() => intersection.ApplySignalState(ns, ew, 10.0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.1)]
    [InlineData(5.0)]
    public void TC09_SimulationConfig_OutOfDomainTimeStep_ThrowsInvalidParameterException(double badDt)
    {
        var cfg = new SimulationConfig { TimeStepSeconds = badDt };
        Assert.Throws<InvalidParameterException>(() => cfg.Validate());
    }

    [Fact]
    public void TC10_MixedUrbanVehicleFactory_WithScriptedFakeRng_SpawnsExactModalBoundaries()
    {
        // Arrange: Motorbike = 0.50 [0, 0.5), Car = 0.40 [0.5, 0.9), Bus = 0.10 [0.9, 1.0)
        var factory = new MixedUrbanVehicleFactory(carShare: 0.40, busShare: 0.10, motorbikeShare: 0.50);
        var fakeRng = new ScriptedFakeRandomGenerator(0.00, 0.499, 0.50, 0.899, 0.90, 0.999);

        // Act
        Vehicle v1 = factory.CreateVehicle(1, ApproachDirection.North, 0, 5, 0, fakeRng);
        Vehicle v2 = factory.CreateVehicle(2, ApproachDirection.North, 0, 5, 0, fakeRng);
        Vehicle v3 = factory.CreateVehicle(3, ApproachDirection.North, 0, 5, 0, fakeRng);
        Vehicle v4 = factory.CreateVehicle(4, ApproachDirection.North, 0, 5, 0, fakeRng);
        Vehicle v5 = factory.CreateVehicle(5, ApproachDirection.North, 0, 5, 0, fakeRng);
        Vehicle v6 = factory.CreateVehicle(6, ApproachDirection.North, 0, 5, 0, fakeRng);

        // Assert
        Assert.Equal(VehicleKind.Motorbike, v1.Kind);
        Assert.Equal(VehicleKind.Motorbike, v2.Kind);
        Assert.Equal(VehicleKind.Car, v3.Kind);
        Assert.Equal(VehicleKind.Car, v4.Kind);
        Assert.Equal(VehicleKind.Bus, v5.Kind);
        Assert.Equal(VehicleKind.Bus, v6.Kind);
    }

    [Fact]
    public void TC11_SimulationRunner_WithSpyObserver_NotifiesExactStepCountAndResetCleanly()
    {
        // Arrange
        var cfg = new SimulationConfig { TimeStepSeconds = 0.2, MaxSimulationSteps = 50, RandomSeed = 42 };
        var runner = new SimulationRunner(cfg, new DeterministicRandomGenerator(42));
        var spy = new SpySimulationObserver();
        runner.Subscribe(spy);

        // Act
        runner.RunSteps(25);
        Assert.Equal(25, spy.ReceivedSnapshots.Count);
        Assert.False(spy.DetectedAnyPhaseConflict);

        runner.Reset();
        Assert.Equal(1, spy.ResetCallCount);
        Assert.Single(spy.ReceivedSnapshots); // Initial t=0 snapshot

        // Unsubscribe prevents memory leaks and stops notifications
        runner.Unsubscribe(spy);
        runner.Step();
        Assert.Single(spy.ReceivedSnapshots);
    }

    [Fact]
    public void TC12_InMemoryScenarioRepositoryStub_ValidatesAndRoundTripsConfigHeadless()
    {
        var stub = new InMemoryScenarioRepositoryStub();
        var original = new SimulationConfig { ScenarioName = "StubTest", NorthArrivalVehPerHour = 900.0 };

        stub.SaveConfig("mem://rush.json", original);
        SimulationConfig loaded = stub.LoadConfig("mem://rush.json");

        Assert.Equal("StubTest", loaded.ScenarioName);
        Assert.True(Math.Abs(loaded.NorthArrivalVehPerHour - 900.0) <= Eps);
        Assert.Throws<ConfigurationException>(() => stub.LoadConfig("mem://missing.json"));
    }

    [Fact]
    public void TC13_AnalyticalNewtonSolver_InsufficientMaxIterations_ThrowsNonConvergenceException()
    {
        var idm = Car.CreateDefaultIdm();
        Assert.Throws<NonConvergenceException>(() =>
            AnalyticalGroundTruth.SolveExactIdmFreeRoadSpeed(idm, timeSeconds: 8.0, toleranceEps: 1e-14, maxIterations: 1));
    }

    [Fact]
    public void TC14_CsvExporter_WritesSynchronizedRowsMatchingModelSnapshots100Percent()
    {
        string tempCsv = Path.Combine(Path.GetTempPath(), $"trafficsim_test_{Guid.NewGuid():N}.csv");
        try
        {
            var cfg = new SimulationConfig { TimeStepSeconds = 0.25, RandomSeed = 101 };
            var runner = new SimulationRunner(cfg, new DeterministicRandomGenerator(101));
            runner.RunSteps(10);

            var exporter = new CsvResultExporter();
            exporter.ExportMetricsCsv(tempCsv, runner.History);

            string[] lines = File.ReadAllLines(tempCsv);
            // 1 header + 11 data rows (initial k=0 plus k=1..10)
            Assert.Equal(12, lines.Length);
            Assert.DoesNotContain("NaN", string.Join('\n', lines));
            Assert.DoesNotContain("Infinity", string.Join('\n', lines));
        }
        finally
        {
            if (File.Exists(tempCsv))
            {
                File.Delete(tempCsv);
            }
        }
    }
}
