using System.Drawing.Imaging;
using TrafficSim.Core.Common;
using TrafficSim.Core.Controllers;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Interfaces;
using TrafficSim.IO;
using TrafficSim.UI.Views;

namespace TrafficSim.UI.Controllers;

/// <summary>
/// Application-tier controller mapping 1-to-1 with the 6 simulation control Use Cases (UC01-UC06).
/// Keeps MainWorkbenchForm free of business/numerical calculations (SRP &amp; DIP).
/// </summary>
public sealed class WorkbenchController
{
    private readonly IScenarioRepository _scenarioRepository;
    private readonly CsvResultExporter _csvExporter;
    private readonly BenchmarkEngine _benchmarkEngine;

    public SimulationRunner Runner { get; }
    public AppExternalSettings AppSettings { get; }

    public WorkbenchController(
        SimulationRunner runner,
        IScenarioRepository scenarioRepository,
        CsvResultExporter csvExporter,
        AppExternalSettings appSettings)
    {
        Runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _scenarioRepository = scenarioRepository ?? throw new ArgumentNullException(nameof(scenarioRepository));
        _csvExporter = csvExporter ?? throw new ArgumentNullException(nameof(csvExporter));
        AppSettings = appSettings ?? throw new ArgumentNullException(nameof(appSettings));
        _benchmarkEngine = new BenchmarkEngine(seed => new DeterministicRandomGenerator(seed));
    }

    // UC01: Load 1-Click Scenario Preset or External JSON Config
    public SimulationConfig LoadPresetFromFile(string filePath)
    {
        SimulationConfig loaded = _scenarioRepository.LoadConfig(filePath);
        Runner.Reconfigure(loaded);
        return loaded;
    }

    public void SaveCurrentConfigToFile(string filePath)
    {
        _scenarioRepository.SaveConfig(filePath, Runner.Config);
    }

    // UC02: Apply Custom Parameters & Swap Signal Control Policy at Runtime
    public void ApplyCustomConfiguration(SimulationConfig config)
    {
        Runner.Reconfigure(config);
    }

    public void SwapPolicyAtRuntime(string policyCode)
    {
        ISignalControlPolicy policy = SignalPolicyRegistry.Create(policyCode);
        Runner.ChangePolicyAtRuntime(policy);
    }

    // UC04: Execute Single Discrete Step (Step-by-Step Inspection)
    public StepMetricsSnapshot ExecuteSingleStep() => Runner.Step();

    // UC05: Reset Simulation Deterministically to Seed & Run Async Multi-Scale Benchmark
    public void ResetSimulation() => Runner.Reset();

    public Task<IReadOnlyList<BenchmarkRecord>> RunMultiScaleBenchmarkAsync(CancellationToken ct = default)
    {
        IReadOnlyList<int> sizes = AppSettings.BenchmarkSizesN.Count >= 3
            ? AppSettings.BenchmarkSizesN
            : [60, 150, 300, 500];
        string[] policies = ["FIXED", "WEBSTER", "MAX_PRESSURE"];
        return _benchmarkEngine.RunMultiScaleBenchmarkAsync(sizes, policies, Runner.Config.RandomSeed, ct);
    }

    // UC06: Synchronized Export of CSV Time-Series and PNG Scientific Figures
    public (string CsvPath, string CanvasPngPath, string ChartPngPath) ExportResults(
        string outputDir,
        IntersectionCanvasPanel canvasPanel,
        ScientificChartPanel chartPanel)
    {
        Directory.CreateDirectory(outputDir);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string csvPath = Path.Combine(outputDir, $"sim_metrics_{stamp}.csv");
        string canvasPng = Path.Combine(outputDir, $"intersection_2d_{stamp}.png");
        string chartPng = Path.Combine(outputDir, $"kpi_charts_{stamp}.png");

        _csvExporter.ExportMetricsCsv(csvPath, Runner.History);

        using (Bitmap bmpCanvas = canvasPanel.RenderToBitmap(900, 720))
        {
            bmpCanvas.Save(canvasPng, ImageFormat.Png);
        }

        using (Bitmap bmpChart = chartPanel.RenderToBitmap(920, 640))
        {
            bmpChart.Save(chartPng, ImageFormat.Png);
        }

        return (csvPath, canvasPng, chartPng);
    }

    public string ExportBenchmarkCsv(string outputDir, IReadOnlyList<BenchmarkRecord> records)
    {
        Directory.CreateDirectory(outputDir);
        string path = Path.Combine(outputDir, "benchmark_multiscale_N.csv");
        _csvExporter.ExportBenchmarkCsv(path, records);
        return path;
    }
}
