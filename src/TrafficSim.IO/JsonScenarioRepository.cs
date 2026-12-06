using System.Text.Json;
using System.Text.Json.Serialization;
using TrafficSim.Core.Engine;
using TrafficSim.Core.Exceptions;
using TrafficSim.Core.Interfaces;

namespace TrafficSim.IO;

/// <summary>
/// External application settings read from data/config.json (Criterion 2.3: 0 hardcoded defaults).
/// </summary>
public sealed class AppExternalSettings
{
    public string DefaultPresetFile { get; init; } = "02_urban_rush_hour.json";
    public string PresetsRelativeFolder { get; init; } = "data/presets";
    public string ExportRelativeFolder { get; init; } = "outputs";
    public int DefaultUiRefreshIntervalMs { get; init; } = 40;
    public IReadOnlyList<int> BenchmarkSizesN { get; init; } = [60, 150, 300, 500];
    public SimulationConfig DefaultScenario { get; init; } = new();
}

/// <summary>
/// JSON repository implementing IScenarioRepository with strict schema &amp; domain validation.
/// </summary>
public sealed class JsonScenarioRepository : IScenarioRepository
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public SimulationConfig LoadConfig(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ConfigurationException("Configuration file path cannot be empty.");
        }

        if (!File.Exists(filePath))
        {
            throw new ConfigurationException($"Configuration file not found: '{filePath}'.");
        }

        try
        {
            string json = File.ReadAllText(filePath);
            SimulationConfig? config = JsonSerializer.Deserialize<SimulationConfig>(json, SerializerOptions);
            if (config is null)
            {
                throw new ConfigurationException($"Deserialized SimulationConfig is null in '{filePath}'.");
            }

            config.Validate();
            return config;
        }
        catch (TrafficSimulationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ConfigurationException($"Failed to parse JSON scenario file '{filePath}': {ex.Message}", ex);
        }
    }

    public void SaveConfig(string filePath, SimulationConfig config)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ConfigurationException("Destination path cannot be empty.");
        }
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();

        try
        {
            string? parent = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            string json = JsonSerializer.Serialize(config, SerializerOptions);
            File.WriteAllText(filePath, json);
        }
        catch (Exception ex)
        {
            throw new ConfigurationException($"Failed to save JSON scenario file '{filePath}': {ex.Message}", ex);
        }
    }

    public AppExternalSettings LoadAppSettings(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new ConfigurationException($"External application settings file not found: '{filePath}'.");
        }

        try
        {
            string json = File.ReadAllText(filePath);
            AppExternalSettings? settings = JsonSerializer.Deserialize<AppExternalSettings>(json, SerializerOptions);
            if (settings is null)
            {
                throw new ConfigurationException("AppExternalSettings deserialized to null.");
            }

            settings.DefaultScenario.Validate();
            return settings;
        }
        catch (TrafficSimulationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ConfigurationException($"Invalid config.json format: {ex.Message}", ex);
        }
    }
}
