using System.Drawing.Imaging;
using TrafficSim.Core.Engine;
using TrafficSim.IO;

namespace TrafficSim.UI;

/// <summary>
/// Headless-capable visual &amp; numerical asset exporter invoked with `--generate-docs-assets`
/// to capture genuine Workbench UI screenshots, Canvas views, KPI Charts, and Benchmark CSVs for the Report &amp; Slides.
/// </summary>
public static class ArtifactSnapshotExporter
{
    public static void GenerateAllDocumentationAssets(MainWorkbenchForm form, Controllers.WorkbenchController controller)
    {
        string root = AppPathResolver.FindProjectRoot();
        string figDir = Path.Combine(root, "docs", "figures");
        string outDir = AppPathResolver.GetOutputsDirectory();
        Directory.CreateDirectory(figDir);
        Directory.CreateDirectory(outDir);

        // Ensure layout handles are created and sized properly
        form.CreateControl();
        form.Size = new Size(1420, 860);
        form.PerformLayout();

        // Run 420 steps (84 seconds) of Urban Rush Hour to populate realistic queues, signal transitions, and KPI curves
        controller.Runner.RunSteps(420);

        // Also run multi-scale N benchmark and populate benchmark grid
        var benchRecords = controller.RunMultiScaleBenchmarkAsync().GetAwaiter().GetResult();
        form.PopulateBenchmarkGrid(benchRecords);
        controller.ExportBenchmarkCsv(outDir, benchRecords);
        controller.ExportBenchmarkCsv(figDir, benchRecords);

        // Export CSV step metrics
        var csvExporter = new CsvResultExporter();
        csvExporter.ExportMetricsCsv(Path.Combine(outDir, "urban_rush_hour_steps.csv"), controller.Runner.History);

        // 1. High-resolution 2D Intersection Canvas PNG
        using (Bitmap canvasBmp = form.CanvasView.RenderToBitmap(1000, 820))
        {
            canvasBmp.Save(Path.Combine(figDir, "ui_intersection_2d.png"), ImageFormat.Png);
        }

        // 2. High-resolution Scientific KPI Charts PNG
        using (Bitmap chartBmp = form.ChartView.RenderToBitmap(1040, 720))
        {
            chartBmp.Save(Path.Combine(figDir, "ui_scientific_charts.png"), ImageFormat.Png);
        }

        // 3. Full MainWorkbenchForm composite screenshot (Tab 0: Step Grid, and Tab 1: Benchmark Grid)
        form.Refresh();
        using (var fullBmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(fullBmp, new Rectangle(0, 0, form.Width, form.Height));
            fullBmp.Save(Path.Combine(figDir, "ui_workbench_benchmark.png"), ImageFormat.Png);
        }
    }
}
