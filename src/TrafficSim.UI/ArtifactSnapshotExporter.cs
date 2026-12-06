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

        // Materialize all child WinForms HWNDs offscreen so DrawToBitmap renders SplitContainers, DataGridViews, and Charts completely
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-3200, -3200);
        form.Size = new Size(1440, 880);
        form.Show();
        form.ApplyBalancedSplitProportions();
        Application.DoEvents();

        // Run 420 steps (84 seconds) of Urban Rush Hour to populate realistic queues, signal transitions, and KPI curves
        controller.Runner.RunSteps(420);
        Application.DoEvents();

        // Capture Full MainWorkbenchForm with Step History Tab active first
        using (var stepTabBmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(stepTabBmp, new Rectangle(0, 0, form.Width, form.Height));
            stepTabBmp.Save(Path.Combine(figDir, "ui_workbench_overview.png"), ImageFormat.Png);
        }

        // Run multi-scale N benchmark and populate benchmark grid
        var benchRecords = controller.RunMultiScaleBenchmarkAsync().GetAwaiter().GetResult();
        form.PopulateBenchmarkGrid(benchRecords);
        Application.DoEvents();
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
        using (Bitmap chartBmp = form.ChartView.RenderToBitmap(1080, 720))
        {
            chartBmp.Save(Path.Combine(figDir, "ui_scientific_charts.png"), ImageFormat.Png);
        }

        // 3. Full MainWorkbenchForm composite screenshot with Benchmark Tab active
        form.Refresh();
        Application.DoEvents();
        using (var fullBmp = new Bitmap(form.Width, form.Height))
        {
            form.DrawToBitmap(fullBmp, new Rectangle(0, 0, form.Width, form.Height));
            fullBmp.Save(Path.Combine(figDir, "ui_workbench_benchmark.png"), ImageFormat.Png);
        }

        form.Hide();
    }
}
