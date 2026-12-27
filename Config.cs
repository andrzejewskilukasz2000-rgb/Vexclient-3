using System.Diagnostics;
using System.Text.Json;

namespace VexClient;

internal sealed class AppConfig
{
    public string Version { get; set; } = "1.21.11";
    public string Loader { get; set; } = "fabric";
    public int RamGb { get; set; } = 4;
    public string JvmPreset { get; set; } = "G1GC";
    public string Profile { get; set; } = "Balans";
    public string GraphicsPending { get; set; } = "";
    public string ExtraJvm { get; set; } = "";
    public string JavaPath { get; set; } = "";
    public string GameDir { get; set; } = "";
    public string ClientId { get; set; } = "";
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 720;
    public bool MinimizeOnPlay { get; set; } = true;

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VexClient");

    private static readonly string FilePath = Path.Combine(Folder, "config.json");

    public static string DataFolder => Folder;

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath));
                if (loaded is not null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.GameDir))
                        loaded.GameDir = Path.Combine(Folder, "minecraft");
                    return loaded;
                }
            }
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
        }
        return new AppConfig { GameDir = Path.Combine(Folder, "minecraft") };
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public string InstanceDir(string? loader = null) =>
        Path.Combine(GameDir, "instances", $"{Version}-{loader ?? Loader}");

    public string ModsDir()
    {
        var path = Path.Combine(InstanceDir("fabric"), "mods");
        Directory.CreateDirectory(path);
        return path;
    }

    public static long TotalRamGb()
    {
        try
        {
            return (long)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0);
        }
        catch
        {
            return 8;
        }
    }
}
