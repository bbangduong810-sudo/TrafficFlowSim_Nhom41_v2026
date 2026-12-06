using TrafficSim.Core.Engine;
using TrafficSim.IO;
using TrafficSim.UI.Controllers;

namespace TrafficSim.UI;

/// <summary>
/// Composition Root assembling Core, IO, and UI layers via Constructor Injection (Criterion 4.5 - DIP/DI).
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        var repo = new JsonScenarioRepository();
        var csvExporter = new CsvResultExporter();

        string configPath = AppPathResolver.GetDefaultConfigPath();
        AppExternalSettings appSettings = File.Exists(configPath)
            ? repo.LoadAppSettings(configPath)
            : new AppExternalSettings();

        SimulationConfig initialScenario = appSettings.DefaultScenario;
        string defaultPresetPath = Path.Combine(AppPathResolver.GetPresetsDirectory(), appSettings.DefaultPresetFile);
        if (File.Exists(defaultPresetPath))
        {
            initialScenario = repo.LoadConfig(defaultPresetPath);
        }

        var rng = new DeterministicRandomGenerator(initialScenario.RandomSeed);
        var runner = new SimulationRunner(initialScenario, rng);
        var workbenchController = new WorkbenchController(runner, repo, csvExporter, appSettings);

        using var mainForm = new MainWorkbenchForm(workbenchController);

        if (args.Any(a => string.Equals(a, "--generate-docs-assets", StringComparison.OrdinalIgnoreCase)))
        {
            ArtifactSnapshotExporter.GenerateAllDocumentationAssets(mainForm, workbenchController);
            return;
        }

        Application.Run(mainForm);
    }
}
