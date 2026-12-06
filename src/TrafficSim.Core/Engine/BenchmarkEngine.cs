using System.Diagnostics;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.Core.Engine;

/// <summary>
/// Single benchmark record for a (Policy, ProblemSize N) pair.
/// </summary>
public sealed record BenchmarkRecord(
    string PolicyCode,
    string PolicyDisplayName,
    int TargetVehicleCountN,
    int ExecutedSteps,
    double ElapsedMilliseconds,
    double AverageWaitSeconds,
    double ThroughputVehPerMin,
    double MeanSpeedMps,
    int DischargedVehicles);

/// <summary>
/// Quantitative multi-scale N benchmark runner evaluating runtime (ms), Big-O scaling, delay, and throughput
/// across all registered signal control policies (Criterion 1.3 &amp; 5.2).
/// </summary>
public sealed class BenchmarkEngine
{
    private readonly Func<int, IRandomGenerator> _rngFactory;

    public BenchmarkEngine(Func<int, IRandomGenerator> rngFactory)
    {
        _rngFactory = rngFactory ?? throw new ArgumentNullException(nameof(rngFactory));
    }

    public IReadOnlyList<BenchmarkRecord> RunMultiScaleBenchmark(
        IReadOnlyList<int> vehicleSizesN,
        IReadOnlyList<string> policyCodes,
        int baseSeed = 202641)
    {
        ArgumentNullException.ThrowIfNull(vehicleSizesN);
        ArgumentNullException.ThrowIfNull(policyCodes);
        if (vehicleSizesN.Count == 0 || policyCodes.Count == 0)
        {
            throw new InvalidParameterException(nameof(vehicleSizesN), "Benchmark requires at least one size N and one policy.");
        }

        var results = new List<BenchmarkRecord>(vehicleSizesN.Count * policyCodes.Count);

        foreach (int sizeN in vehicleSizesN)
        {
            NumericGuard.EnsurePositiveInt(sizeN, nameof(sizeN));
            int stepsForScale = Math.Max(800, sizeN * 6);
            double scaleFactor = Math.Clamp(sizeN / 100.0, 0.6, 3.2);

            foreach (string policyCode in policyCodes)
            {
                var config = new SimulationConfig
                {
                    ScenarioName = $"Benchmark_N{sizeN}_{policyCode}",
                    PolicyCode = policyCode,
                    TimeStepSeconds = 0.20,
                    MaxSimulationSteps = stepsForScale,
                    MaxTargetVehicles = sizeN,
                    RandomSeed = baseSeed,
                    NorthArrivalVehPerHour = 650.0 * scaleFactor,
                    SouthArrivalVehPerHour = 600.0 * scaleFactor,
                    EastArrivalVehPerHour = 260.0 * scaleFactor,
                    WestArrivalVehPerHour = 240.0 * scaleFactor,
                    NorthSouthGreenSeconds = 24.0,
                    EastWestGreenSeconds = 22.0,
                    YellowSeconds = 3.0,
                    AllRedSeconds = 2.0
                };

                IRandomGenerator rng = _rngFactory(baseSeed);
                var runner = new SimulationRunner(config, rng);

                var sw = Stopwatch.StartNew();
                var finalSnapshot = runner.RunSteps(stepsForScale);
                sw.Stop();

                results.Add(new BenchmarkRecord(
                    PolicyCode: policyCode,
                    PolicyDisplayName: finalSnapshot.PolicyName,
                    TargetVehicleCountN: sizeN,
                    ExecutedSteps: stepsForScale,
                    ElapsedMilliseconds: sw.Elapsed.TotalMilliseconds,
                    AverageWaitSeconds: finalSnapshot.AverageWaitTimeSeconds,
                    ThroughputVehPerMin: finalSnapshot.ThroughputVehiclesPerMin,
                    MeanSpeedMps: finalSnapshot.MeanSpeedMps,
                    DischargedVehicles: finalSnapshot.TotalExitedCount));
            }
        }

        return results;
    }

    public Task<IReadOnlyList<BenchmarkRecord>> RunMultiScaleBenchmarkAsync(
        IReadOnlyList<int> vehicleSizesN,
        IReadOnlyList<string> policyCodes,
        int baseSeed = 202641,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return RunMultiScaleBenchmark(vehicleSizesN, policyCodes, baseSeed);
        }, cancellationToken);
    }
}
