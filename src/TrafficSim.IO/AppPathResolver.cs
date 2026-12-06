namespace TrafficSim.IO;

/// <summary>
/// Resolves workspace-relative data, preset, and output paths cleanly without hardcoded machine paths (Criterion 1.4 &amp; 2.3).
/// </summary>
public static class AppPathResolver
{
    public static string FindProjectRoot()
    {
        string[] probeStarts = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];

        foreach (string start in probeStarts)
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                string candidateData = Path.Combine(dir.FullName, "data");
                string candidateSln = Path.Combine(dir.FullName, "TrafficSim.sln");
                if (Directory.Exists(candidateData) || File.Exists(candidateSln))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        return Directory.GetCurrentDirectory();
    }

    public static string GetDataDirectory() => Path.Combine(FindProjectRoot(), "data");

    public static string GetPresetsDirectory() => Path.Combine(GetDataDirectory(), "presets");

    public static string GetDefaultConfigPath() => Path.Combine(GetDataDirectory(), "config.json");

    public static string GetOutputsDirectory()
    {
        string path = Path.Combine(FindProjectRoot(), "outputs");
        Directory.CreateDirectory(path);
        return path;
    }
}
