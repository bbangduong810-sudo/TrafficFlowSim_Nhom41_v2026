using System.Globalization;
using System.Text;
using TrafficSim.Core.Common;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.IO;

/// <summary>
/// Exports step-by-step simulation metrics and multi-scale benchmark records to standardized UTF-8 CSV.
/// Strictly guards every floating-point value against NaN/Infinity before writing (Criterion 1.2 &amp; 2.2).
/// </summary>
public sealed class CsvResultExporter : IResultExporter
{
    public void ExportMetricsCsv(string filePath, IReadOnlyList<StepMetricsSnapshot> snapshots)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ConfigurationException("CSV export path cannot be empty.");
        }
        ArgumentNullException.ThrowIfNull(snapshots);

        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var sb = new StringBuilder(snapshots.Count * 96 + 200);
        sb.AppendLine("Step,Time_s,ActivePhase,NS_Light,EW_Light,RemainingPhase_s,NS_Queue_veh,EW_Queue_veh,TotalQueue_veh,ActiveVehicles,TotalSpawned,TotalExited,MeanSpeed_mps,AverageWait_s,Throughput_vehPerMin,Policy");

        CultureInfo inv = CultureInfo.InvariantCulture;
        for (int i = 0; i < snapshots.Count; i++)
        {
            StepMetricsSnapshot s = snapshots[i];
            NumericGuard.EnsureFinite(s.TimeSeconds, nameof(s.TimeSeconds));
            NumericGuard.EnsureFinite(s.PhaseRemainingSeconds, nameof(s.PhaseRemainingSeconds));
            NumericGuard.EnsureFinite(s.MeanSpeedMps, nameof(s.MeanSpeedMps));
            NumericGuard.EnsureFinite(s.AverageWaitTimeSeconds, nameof(s.AverageWaitTimeSeconds));
            NumericGuard.EnsureFinite(s.ThroughputVehiclesPerMin, nameof(s.ThroughputVehiclesPerMin));

            sb.AppendFormat(
                inv,
                "{0},{1:F2},{2},{3},{4},{5:F2},{6},{7},{8},{9},{10},{11},{12:F4},{13:F4},{14:F4},\"{15}\"",
                s.StepIndex,
                s.TimeSeconds,
                s.ActivePhaseName,
                s.NorthSouthLight,
                s.EastWestLight,
                s.PhaseRemainingSeconds,
                s.NorthSouthQueueCount,
                s.EastWestQueueCount,
                s.TotalQueueCount,
                s.ActiveVehicleCount,
                s.TotalSpawnedCount,
                s.TotalExitedCount,
                s.MeanSpeedMps,
                s.AverageWaitTimeSeconds,
                s.ThroughputVehiclesPerMin,
                s.PolicyName);
            sb.AppendLine();
        }

        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public void ExportBenchmarkCsv(string filePath, IReadOnlyList<BenchmarkRecord> records)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ConfigurationException("Benchmark CSV export path cannot be empty.");
        }
        ArgumentNullException.ThrowIfNull(records);

        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var sb = new StringBuilder(records.Count * 80 + 160);
        sb.AppendLine("PolicyCode,PolicyName,TargetVehicles_N,ExecutedSteps,Elapsed_ms,AverageWait_s,Throughput_vehPerMin,MeanSpeed_mps,DischargedVehicles");

        CultureInfo inv = CultureInfo.InvariantCulture;
        for (int i = 0; i < records.Count; i++)
        {
            BenchmarkRecord r = records[i];
            NumericGuard.EnsureFinite(r.ElapsedMilliseconds, nameof(r.ElapsedMilliseconds));
            NumericGuard.EnsureFinite(r.AverageWaitSeconds, nameof(r.AverageWaitSeconds));
            NumericGuard.EnsureFinite(r.ThroughputVehPerMin, nameof(r.ThroughputVehPerMin));
            NumericGuard.EnsureFinite(r.MeanSpeedMps, nameof(r.MeanSpeedMps));

            sb.AppendFormat(
                inv,
                "{0},\"{1}\",{2},{3},{4:F3},{5:F4},{6:F4},{7:F4},{8}",
                r.PolicyCode,
                r.PolicyDisplayName,
                r.TargetVehicleCountN,
                r.ExecutedSteps,
                r.ElapsedMilliseconds,
                r.AverageWaitSeconds,
                r.ThroughputVehPerMin,
                r.MeanSpeedMps,
                r.DischargedVehicles);
            sb.AppendLine();
        }

        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }
}
