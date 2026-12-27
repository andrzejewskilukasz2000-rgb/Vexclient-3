using System.IO.Compression;
using System.Text.Json;

namespace VexClient;

/// <summary>Pobiera i rozpakowuje Javę 21 (Temurin) w folderze danych launchera.</summary>
internal static class JavaRuntime
{
    private const string Api = "https://api.adoptium.net/v3/assets/latest/21/hotspot";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    public static string InstallDir => Path.Combine(AppConfig.DataFolder, "java");
    public static string Executable => Path.Combine(InstallDir, "bin", "javaw.exe");

    public static bool IsInstalled => File.Exists(Executable);

    /// <summary>Pobiera Javę tylko wtedy, gdy nie ma lokalnej kopii.</summary>
    public static async Task EnsureAsync(Action<string>? status = null, CancellationToken token = default)
    {
        if (IsInstalled)
            return;
        try
        {
            status?.Invoke("Pobieranie Javy 21…");
            var url = await FindUrlAsync(token);
            var target = Path.Combine(InstallDir, "java.zip");
            Directory.CreateDirectory(InstallDir);
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(token);
                await using var output = File.Create(target);
                await input.CopyToAsync(output, token);
            }
            status?.Invoke("Rozpakowywanie Javy…");
            Extract(target, InstallDir);
            File.Delete(target);
            if (!IsInstalled)
                throw new IOException("W archiwum nie ma javaw.exe.");
            status?.Invoke("Java 21 gotowa.");
        }
        catch (Exception error)
        {
            status?.Invoke("Nie udało się pobrać Javy: " + error.Message);
        }
    }

    private static async Task<string> FindUrlAsync(CancellationToken token)
    {
        var parameters = "os=windows&architecture=x64&image_type=jdk&vendor=eclipse&project=jdk";
        var body = await (await Http.GetAsync($"{Api}?{parameters}", token)).Content.ReadAsStringAsync(token);
        foreach (var item in JsonDocument.Parse(body).RootElement.EnumerateArray())
            foreach (var package in item.GetProperty("binaries").EnumerateArray())
                if (package.GetProperty("package").GetProperty("name").GetString()!.EndsWith(".zip"))
                    return package.GetProperty("package").GetProperty("link").GetString()!;
        throw new IOException("Adoptium nie zwróciło archiwum ZIP.");
    }

    private static void Extract(string archive, string destination)
    {
        using var zip = ZipFile.OpenRead(archive);
        var prefix = zip.Entries[0].FullName.Split('/')[0];
        foreach (var entry in zip.Entries)
        {
            if (entry.Name.Length == 0)
                continue;
            var relative = entry.FullName.StartsWith(prefix + "/")
                ? entry.FullName[(prefix.Length + 1)..]
                : entry.FullName;
            if (relative.Length == 0)
                continue;
            var target = Path.Combine(destination, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }
    }
}
