using System.Security.Cryptography;
using System.Text.Json;

namespace VexClient;

internal sealed class ModError : Exception
{
    public ModError(string message) : base(message) { }
}

internal sealed record ModHit(string ProjectId, string Title, string Author, long Downloads, string Description);

internal sealed record InstalledMod(string Path, string Title, bool Enabled);

/// <summary>Klient publicznego API Modrinth (api.modrinth.com/v2).</summary>
internal static class Modrinth
{
    private const string Api = "https://api.modrinth.com/v2";
    private const string IndexName = "vex-mods.json";
    private const string Disabled = ".jar.disabled";

    private static readonly HttpClient Http = CreateClient();

    public static readonly Dictionary<string, string> FpsPack = new()
    {
        ["fabric-api"] = "Fabric API",
        ["sodium"] = "Sodium",
        ["lithium"] = "Lithium",
        ["ferrite-core"] = "FerriteCore",
        ["entityculling"] = "Entity Culling",
        ["immediatelyfast"] = "ImmediatelyFast"
    };

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("VexClient/1.0.0 (desktop Minecraft launcher)");
        return client;
    }

    private static async Task<JsonElement> GetAsync(string path, string? query = null)
    {
        var url = Api + path + (string.IsNullOrEmpty(query) ? "" : "?" + query);
        using var response = await Http.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new ModError($"Modrinth odpowiedział błędem {(int)response.StatusCode}.");
        return JsonDocument.Parse(body).RootElement;
    }

    public static async Task<(List<ModHit> Hits, int Total)> SearchAsync(string query, string version, int offset)
    {
        var facets = Uri.EscapeDataString(
            "[[\"project_type:mod\"],[\"categories:fabric\"],[\"versions:" + version + "\"]]");
        var parameters = $"query={Uri.EscapeDataString(query)}&facets={facets}"
                         + $"&index={(string.IsNullOrWhiteSpace(query) ? "downloads" : "relevance")}"
                         + $"&offset={offset}&limit=20";
        var data = await GetAsync("/search", parameters);
        var hits = new List<ModHit>();
        foreach (var hit in data.GetProperty("hits").EnumerateArray())
        {
            hits.Add(new ModHit(
                hit.GetProperty("project_id").GetString() ?? "",
                hit.GetProperty("title").GetString() ?? "",
                hit.GetProperty("author").GetString() ?? "",
                hit.GetProperty("downloads").GetInt64(),
                hit.GetProperty("description").GetString() ?? ""));
        }
        return (hits, data.GetProperty("total_hits").GetInt32());
    }

    private static async Task<JsonElement> FindVersionAsync(string project, string version)
    {
        var parameters = "loaders=" + Uri.EscapeDataString("[\"fabric\"]")
                         + "&game_versions=" + Uri.EscapeDataString("[\"" + version + "\"]");
        var versions = (await GetAsync($"/project/{project}/version", parameters)).EnumerateArray().ToList();
        if (versions.Count == 0)
            throw new ModError($"brak wydania dla Fabric {version}");
        var release = versions.FirstOrDefault(item => item.GetProperty("version_type").GetString() == "release");
        return release.ValueKind == JsonValueKind.Undefined ? versions[0] : release;
    }

    /// <summary>Pobiera mody wraz z wymaganymi zależnościami. Zwraca listy: pobrane, błędy.</summary>
    public static async Task<(List<string> Done, List<string> Errors)> InstallAsync(
        IReadOnlyDictionary<string, string> projects, string version, string folder,
        Action<string> status, CancellationToken token)
    {
        var index = ReadIndex(folder);
        var pending = projects.Select(pair => (pair.Key, pair.Value)).ToList();
        var seen = new HashSet<string>();
        var done = new List<string>();
        var errors = new List<string>();
        while (pending.Count > 0)
        {
            var (project, title) = pending[0];
            pending.RemoveAt(0);
            if (!seen.Add(project))
                continue;
            var name = string.IsNullOrEmpty(title) ? project : title;
            try
            {
                token.ThrowIfCancellationRequested();
                status($"Pobieranie: {name}");
                var release = await FindVersionAsync(project, version);
                var projectId = release.GetProperty("project_id").GetString()!;
                if (!seen.Add(projectId) && projectId != project)
                    continue;
                if (string.IsNullOrEmpty(title))
                    name = (await GetAsync($"/project/{projectId}")).GetProperty("title").GetString() ?? projectId;

                var files = release.GetProperty("files").EnumerateArray().ToList();
                if (files.Count == 0)
                    throw new ModError("wydanie nie zawiera plików");
                var file = files.FirstOrDefault(item => item.GetProperty("primary").GetBoolean());
                if (file.ValueKind == JsonValueKind.Undefined)
                    file = files[0];

                var fileName = SafeName(file.GetProperty("filename").GetString() ?? "");
                var target = Path.Combine(folder, fileName);
                if (!File.Exists(target) && !File.Exists(target + ".disabled"))
                    await DownloadAsync(file, target, token);

                if (index.TryGetValue(projectId, out var old) && old != fileName)
                {
                    File.Delete(Path.Combine(folder, old));
                    File.Delete(Path.Combine(folder, old + ".disabled"));
                }
                index[projectId] = fileName;
                index[projectId + "|title"] = name;
                WriteIndex(folder, index);
                done.Add(name);

                foreach (var dependency in release.GetProperty("dependencies").EnumerateArray())
                {
                    if (dependency.GetProperty("dependency_type").GetString() != "required")
                        continue;
                    var required = dependency.TryGetProperty("project_id", out var id)
                                   && id.ValueKind != JsonValueKind.Null
                        ? id.GetString()
                        : null;
                    if (required is null && dependency.TryGetProperty("version_id", out var versionId)
                        && versionId.ValueKind != JsonValueKind.Null)
                        required = (await GetAsync($"/version/{versionId.GetString()}"))
                            .GetProperty("project_id").GetString();
                    if (!string.IsNullOrEmpty(required))
                        pending.Add((required, ""));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                errors.Add($"{name}: {error.Message}");
            }
        }
        return (done, errors);
    }

    private static string SafeName(string name)
    {
        if (Path.GetFileName(name) != name || name.Contains('\\') || !name.EndsWith(".jar"))
            throw new ModError("nieprawidłowa nazwa pliku");
        return name;
    }

    private static async Task DownloadAsync(JsonElement file, string target, CancellationToken token)
    {
        var temp = target + ".part";
        try
        {
            using var response = await Http.GetAsync(file.GetProperty("url").GetString()!, token);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(token))
            await using (var output = File.Create(temp))
                await input.CopyToAsync(output, token);

            var expected = file.GetProperty("hashes").GetProperty("sha512").GetString()!;
            await using (var stream = File.OpenRead(temp))
            {
                var hash = await SHA512.HashDataAsync(stream, token);
                if (Convert.ToHexString(hash).ToLowerInvariant() != expected.ToLowerInvariant())
                    throw new ModError("niezgodna suma kontrolna pliku");
            }
            File.Move(temp, target, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public static List<InstalledMod> Installed(string folder)
    {
        var index = ReadIndex(folder);
        var result = new List<InstalledMod>();
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(path);
            if (!name.EndsWith(".jar") && !name.EndsWith(Disabled))
                continue;
            var baseName = name.EndsWith(Disabled) ? name[..^Disabled.Length] : name;
            var title = index.TryGetValue(baseName + "|title", out var stored) ? stored : baseName;
            result.Add(new InstalledMod(path, title, name.EndsWith(".jar")));
        }
        return result.OrderBy(mod => mod.Title, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Włącza lub wyłącza mod, zmieniając rozszerzenie .jar / .jar.disabled.</summary>
    public static InstalledMod SetEnabled(InstalledMod mod, bool enabled)
    {
        var name = Path.GetFileName(mod.Path);
        var baseName = name.EndsWith(Disabled) ? name[..^Disabled.Length] : name;
        var wanted = baseName + (enabled ? "" : Disabled);
        var target = Path.Combine(Path.GetDirectoryName(mod.Path)!, wanted);
        if (target != mod.Path)
        {
            if (File.Exists(target))
                throw new ModError($"Plik {wanted} już istnieje.");
            File.Move(mod.Path, target);
        }
        return new InstalledMod(target, mod.Title, enabled);
    }

    public static void Remove(InstalledMod mod)
    {
        var folder = Path.GetDirectoryName(mod.Path)!;
        var baseName = Path.GetFileName(mod.Path);
        if (baseName.EndsWith(Disabled))
            baseName = baseName[..^Disabled.Length];
        File.Delete(mod.Path);
        var index = ReadIndex(folder);
        foreach (var key in index.Where(pair => pair.Key == baseName || pair.Key == baseName + "|title")
                     .Select(pair => pair.Key).ToList())
            index.Remove(key);
        WriteIndex(folder, index);
    }

    private static Dictionary<string, string> ReadIndex(string folder)
    {
        var path = Path.Combine(folder, IndexName);
        try
        {
            if (!File.Exists(path))
                return new Dictionary<string, string>();
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
                   ?? new Dictionary<string, string>();
        }
        catch (Exception)
        {
            return new Dictionary<string, string>();
        }
    }

    private static void WriteIndex(string folder, Dictionary<string, string> index)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, IndexName),
            JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true }));
    }
}
