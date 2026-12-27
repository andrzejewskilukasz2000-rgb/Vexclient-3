using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VexClient;

internal sealed class GameError : Exception
{
    public GameError(string message) : base(message) { }
}

/// <summary>Instalacja Minecrafta, Fabrica i uruchamianie gry.</summary>
internal static class Game
{
    private const string Manifest = "https://launchermeta.mojang.com/mc/game/version_manifest_v2.json";
    private const string FabricMeta = "https://meta.fabricmc.net/v2/versions";
    private const string Resources = "https://resources.download.minecraft.net/";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static readonly string LogFile = Path.Combine(AppConfig.DataFolder, "logs", "game.log");

    public static readonly string[] G1Gc =
    {
        "-XX:+UseG1GC", "-XX:+ParallelRefProcEnabled", "-XX:MaxGCPauseMillis=50",
        "-XX:+UnlockExperimentalVMOptions", "-XX:G1NewSizePercent=20",
        "-XX:G1ReservePercent=20", "-XX:G1HeapRegionSize=16M"
    };

    public static readonly string[] Aikar =
    {
        "-XX:+UseG1GC", "-XX:+ParallelRefProcEnabled", "-XX:MaxGCPauseMillis=200",
        "-XX:+UnlockExperimentalVMOptions", "-XX:+DisableExplicitGC", "-XX:+AlwaysPreTouch",
        "-XX:G1NewSizePercent=30", "-XX:G1MaxNewSizePercent=40", "-XX:G1HeapRegionSize=8M",
        "-XX:G1ReservePercent=20", "-XX:G1HeapWastePercent=5", "-XX:G1MixedGCCountTarget=4",
        "-XX:InitiatingHeapOccupancyPercent=15", "-XX:G1MixedGCLiveThresholdPercent=90",
        "-XX:G1RSetUpdatingPauseTimePercent=5", "-XX:SurvivorRatio=32",
        "-XX:+PerfDisableSharedMem", "-XX:MaxTenuringThreshold=1"
    };

    public static readonly Dictionary<string, string[]> JvmPresets = new()
    {
        ["G1GC"] = G1Gc,
        ["Aikar"] = Aikar,
        ["Brak"] = Array.Empty<string>()
    };

    public sealed record Profile(int Ram, string Jvm, Dictionary<string, string> Options);

    public static readonly Dictionary<string, Profile> Profiles = new()
    {
        ["Max FPS"] = new Profile(6, "Aikar", new Dictionary<string, string>
        {
            ["renderDistance"] = "8", ["simulationDistance"] = "5", ["maxFps"] = "260",
            ["enableVsync"] = "false", ["graphicsMode"] = "0", ["cutoutLeaves"] = "false",
            ["improvedTransparency"] = "false", ["ao"] = "false", ["particles"] = "2",
            ["entityShadows"] = "false", ["entityDistanceScaling"] = "0.75",
            ["biomeBlendRadius"] = "0", ["renderClouds"] = "\"false\""
        }),
        ["Balans"] = new Profile(4, "G1GC", new Dictionary<string, string>
        {
            ["renderDistance"] = "12", ["simulationDistance"] = "8", ["maxFps"] = "260",
            ["enableVsync"] = "false", ["graphicsMode"] = "1", ["cutoutLeaves"] = "true",
            ["improvedTransparency"] = "false", ["ao"] = "true", ["particles"] = "1",
            ["entityShadows"] = "true", ["entityDistanceScaling"] = "1.0",
            ["biomeBlendRadius"] = "2", ["renderClouds"] = "\"fast\""
        })
    };

    private static async Task<string> GetString(string url)
    {
        using var response = await Http.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<JsonElement> GetJson(string url) =>
        JsonDocument.Parse(await GetString(url)).RootElement;

    public static async Task<List<string>> ListVersionsAsync(string loader)
    {
        var result = new List<string>();
        if (loader == "fabric")
        {
            foreach (var version in (await GetJson($"{FabricMeta}/game")).EnumerateArray())
                if (version.GetProperty("stable").GetBoolean())
                    result.Add(version.GetProperty("version").GetString() ?? "");
        }
        else
        {
            foreach (var version in (await GetJson(Manifest)).GetProperty("versions").EnumerateArray())
                if (version.GetProperty("type").GetString() == "release")
                    result.Add(version.GetProperty("id").GetString() ?? "");
        }
        result.RemoveAll(string.IsNullOrEmpty);
        return result;
    }

    public static string? InstalledFabric(string root, string version)
    {
        var versions = Path.Combine(root, "versions");
        if (!Directory.Exists(versions))
            return null;
        return Directory.GetDirectories(versions, $"fabric-loader-*-{version}")
            .Where(dir => File.Exists(Path.Combine(dir, Path.GetFileName(dir) + ".json")))
            .OrderByDescending(Directory.GetLastWriteTimeUtc)
            .Select(Path.GetFileName)
            .FirstOrDefault();
    }

    /// <summary>Zapisuje profil Fabrica (bez instalowania czegokolwiek) i zwraca identyfikator wersji.</summary>
    public static async Task<string> EnsureFabricAsync(string root, string version, Action<string> status)
    {
        try
        {
            var loaders = (await GetJson($"{FabricMeta}/loader/{version}")).EnumerateArray().ToList();
            if (loaders.Count == 0)
                throw new GameError($"Fabric nie obsługuje wersji {version}.");
            var picked = loaders.FirstOrDefault(
                item => item.GetProperty("loader").GetProperty("stable").GetBoolean());
            if (picked.ValueKind == JsonValueKind.Undefined)
                picked = loaders[0];
            var number = picked.GetProperty("loader").GetProperty("version").GetString() ?? "";
            var id = $"fabric-loader-{number}-{version}";
            var target = Path.Combine(root, "versions", id, id + ".json");
            if (!File.Exists(target))
            {
                status("Pobieranie profilu Fabrica…");
                var profile = await GetString($"{FabricMeta}/loader/{version}/{number}/profile/json");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var document = JsonDocument.Parse(profile);
                var patched = new Dictionary<string, object?>
                {
                    ["id"] = id,
                    ["inheritsFrom"] = document.RootElement.GetProperty("inheritsFrom").GetString(),
                    ["mainClass"] = document.RootElement.GetProperty("mainClass").GetString(),
                    ["libraries"] = document.RootElement.GetProperty("libraries").Clone(),
                    ["type"] = "release"
                };
                File.WriteAllText(target, JsonSerializer.Serialize(patched,
                    new JsonSerializerOptions { WriteIndented = true }));
            }
            return id;
        }
        catch (HttpRequestException error)
        {
            var local = InstalledFabric(root, version);
            if (local is not null)
                return local;
            throw new GameError($"Nie można pobrać Fabrica: {error.Message}");
        }
    }

    /// <summary>Pobiera brakujące pliki wersji, biblioteki i zasoby. Sprawdza sumy kontrolne.</summary>
    public static async Task InstallAsync(string versionId, string root,
        Action<int, int, string> progress, CancellationToken token)
    {
        var path = Path.Combine(root, "versions", versionId, versionId + ".json");
        if (File.Exists(path))
            return;

        progress(0, 1, "Pobieranie informacji o wersji…");
        var manifest = await GetJson(Manifest);
        var entry = manifest.GetProperty("versions").EnumerateArray()
            .FirstOrDefault(item => item.GetProperty("id").GetString() == versionId);
        if (entry.ValueKind == JsonValueKind.Undefined)
            throw new GameError($"Nie znaleziono wersji {versionId}.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await DownloadAsync(entry.GetProperty("url").GetString()!, path,
            entry.GetProperty("sha1").GetString(), token);

        var client = JsonDocument.Parse(await File.ReadAllTextAsync(path, token)).RootElement;
        var libraries = new List<(string Url, string Target, string? Sha1)>();
        foreach (var library in client.GetProperty("libraries").EnumerateArray())
        {
            if (!IsAllowed(library))
                continue;
            var artifact = library.GetProperty("downloads").GetProperty("artifact");
            var relative = artifact.GetProperty("path").GetString()!;
            libraries.Add((artifact.GetProperty("url").GetString()!,
                Path.Combine(root, "libraries", relative.Replace('/', Path.DirectorySeparatorChar)),
                artifact.TryGetProperty("sha1", out var sha) ? sha.GetString() : null));
        }

        var assets = new List<(string Url, string Target, string? Sha1)>();
        var assetIndex = client.GetProperty("assetIndex");
        var indexFile = Path.Combine(root, "assets", "indexes",
            assetIndex.GetProperty("id").GetString()! + ".json");
        await DownloadAsync(assetIndex.GetProperty("url").GetString()!, indexFile,
            assetIndex.GetProperty("sha1").GetString(), token);
        var index = JsonDocument.Parse(await File.ReadAllTextAsync(indexFile, token)).RootElement;
        foreach (var asset in index.GetProperty("objects").EnumerateObject())
        {
            var hash = asset.Value.GetProperty("hash").GetString()!;
            assets.Add(($"{Resources}{hash[..2]}/{hash}",
                Path.Combine(root, "assets", "objects", hash[..2], hash), hash));
        }

        var download = client.GetProperty("downloads").GetProperty("client");
        libraries.Add((download.GetProperty("url").GetString()!,
            Path.Combine(root, "versions", versionId, versionId + ".jar"),
            download.GetProperty("sha1").GetString()));

        var all = libraries.Concat(assets).ToList();
        var done = 0;
        progress(done, all.Count, "Pobieranie bibliotek i zasobów…");
        foreach (var file in all)
        {
            await DownloadAsync(file.Url, file.Target, file.Sha1, token);
            done++;
            if (done % 40 == 0 || done == all.Count)
                progress(done, all.Count, "Pobieranie bibliotek i zasobów…");
        }

        if (client.TryGetProperty("javaVersion", out var java) &&
            java.TryGetProperty("majorVersion", out var major) && major.GetInt32() >= 22)
            throw new GameError($"Minecraft {versionId} wymaga Javy nowszej niż 21. "
                                + "Wpisz ścieżkę do Javy w Ustawieniach.");
        progress(all.Count, all.Count, "Sprawdzanie plików zakończone.");
    }

    private static async Task DownloadAsync(string url, string target, string? sha1, CancellationToken token)
    {
        if (File.Exists(target) && (sha1 is null || await MatchesAsync(target, sha1, token)))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = target + ".part";
        try
        {
            using (var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(token);
                await using var output = File.Create(temp);
                await input.CopyToAsync(output, token);
            }
            if (sha1 is not null && !await MatchesAsync(temp, sha1, token))
                throw new GameError($"Plik {Path.GetFileName(target)} ma niezgodną sumę kontrolną.");
            File.Move(temp, target, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    private static async Task<bool> MatchesAsync(string file, string sha1, CancellationToken token)
    {
        await using var stream = File.OpenRead(file);
        var hash = await SHA1.HashDataAsync(stream, token);
        return Convert.ToHexString(hash).ToLowerInvariant() == sha1.ToLowerInvariant();
    }

    public static void ApplyOptions(string instance, Dictionary<string, string> values)
    {
        var path = Path.Combine(instance, "options.txt");
        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
        var remaining = new Dictionary<string, string>(values);
        for (var i = 0; i < lines.Count; i++)
        {
            var key = lines[i].Split(':', 2)[0];
            if (remaining.Remove(key, out var value))
                lines[i] = $"{key}:{value}";
        }
        lines.AddRange(remaining.Select(pair => $"{pair.Key}:{pair.Value}"));
        Directory.CreateDirectory(instance);
        File.WriteAllLines(path, lines);
    }

    public static List<string> JvmArguments(AppConfig config)
    {
        var preset = JvmPresets.TryGetValue(config.JvmPreset, out var flags) ? flags : G1Gc;
        var start = config.JvmPreset == "Aikar" ? config.RamGb : Math.Min(2, config.RamGb);
        var arguments = new List<string>
        {
            $"-Xms{start}G", $"-Xmx{config.RamGb}G", "-XX:+IgnoreUnrecognizedVMOptions"
        };
        arguments.AddRange(flags);
        arguments.AddRange(SplitArguments(config.ExtraJvm));
        return arguments;
    }

    private static List<string> SplitArguments(string text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
            return result;
        var current = new StringBuilder();
        var quoted = false;
        foreach (var character in text)
        {
            if (character == '"')
                quoted = !quoted;
            else if (character == ' ' && !quoted)
            {
                if (current.Length > 0)
                    result.Add(current.ToString());
                current.Clear();
            }
            else
                current.Append(character);
        }
        if (current.Length > 0)
            result.Add(current.ToString());
        return result;
    }

    /// <summary>Składa pełną komendę startową i uruchamia grę.</summary>
    public static Process Launch(AppConfig config, string instance, Session session,
        Action<int, int, string> progress, CancellationToken token)
    {
        var root = config.GameDir;
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(instance);
        var id = config.Loader == "fabric"
            ? EnsureFabricAsync(root, config.Version, text => progress(0, 0, text)).GetAwaiter().GetResult()
            : config.Version;
        progress(0, 0, $"Instalowanie i sprawdzanie plików {config.Version}…");
        InstallAsync(id, root, progress, token).GetAwaiter().GetResult();
        if (Profiles.TryGetValue(config.GraphicsPending, out var profile))
            ApplyOptions(instance, profile.Options);

        var versionFile = Path.Combine(root, "versions", id, id + ".json");
        var client = JsonDocument.Parse(File.ReadAllText(versionFile)).RootElement;
        var natives = Path.Combine(root, "natives", id);
        if (Directory.Exists(natives))
            Directory.Delete(natives, true);
        Directory.CreateDirectory(natives);

        var classpath = new List<string>();
        foreach (var library in client.GetProperty("libraries").EnumerateArray())
        {
            if (!IsAllowed(library))
                continue;
            if (library.TryGetProperty("downloads", out var downloads) &&
                downloads.TryGetProperty("artifact", out var artifact) &&
                artifact.TryGetProperty("path", out var relative))
            {
                var file = Path.Combine(root, "libraries",
                    relative.GetString()!.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(file))
                    classpath.Add(file);
            }
            if (library.TryGetProperty("natives", out var names) &&
                names.TryGetProperty("windows", out var classifier))
            {
                var parts = library.GetProperty("name").GetString()!.Split(':');
                var folder = Path.Combine(root, "libraries",
                    parts[0].Replace('.', Path.DirectorySeparatorChar), parts[1], parts[2]);
                var jar = Path.Combine(folder, $"{parts[1]}-{parts[2]}-{classifier.GetString()}.jar");
                if (File.Exists(jar))
                {
                    var prefix = Path.GetFileNameWithoutExtension(jar);
                    using var archive = ZipFile.OpenRead(jar);
                    foreach (var entry in archive.Entries)
                    {
                        if (entry.Name.Length == 0 || entry.Name.StartsWith("META-INF"))
                            continue;
                        if (entry.Name.EndsWith(".dll") || !entry.Name.Contains('.'))
                            entry.ExtractToFile(Path.Combine(natives, entry.Name), true);
                        else if (entry.Name.EndsWith(".so") || entry.Name.EndsWith(".dylib"))
                            entry.ExtractToFile(Path.Combine(natives, prefix + "-" + entry.Name), true);
                    }
                }
            }
        }
        classpath.Add(Path.Combine(root, "versions", id, id + ".jar"));

        var replacements = new Dictionary<string, string>
        {
            ["${auth_player_name}"] = session.Username,
            ["${auth_uuid}"] = session.Uuid,
            ["${auth_access_token}"] = session.Token,
            ["${auth_session}"] = session.Token,
            ["${user_type}"] = "msa",
            ["${version_name}"] = id,
            ["${game_directory}"] = instance,
            ["${assets_root}"] = Path.Combine(root, "assets"),
            ["${assets_index_name}"] = client.GetProperty("assetIndex").GetProperty("id").GetString()!,
            ["${game_assets}"] = Path.Combine(root, "assets"),
            ["${library_directory}"] = Path.Combine(root, "libraries"),
            ["${classpath_separator}"] = ";",
            ["${natives_directory}"] = natives,
            ["${launcher_name}"] = "VexClient",
            ["${launcher_version}"] = "1.0.0",
            ["${classpath}"] = string.Join(';', classpath),
            ["${resolution_width}"] = config.Width.ToString(),
            ["${resolution_height}"] = config.Height.ToString(),
            ["${user_properties}"] = "{}",
            ["${auth_xuid}"] = "0",
            ["${clientid}"] = "VexClient",
            ["${version_type}"] = "release"
        };

        var arguments = new List<string>
        {
            "-Djava.library.path=" + natives, "-Dminecraft.launcher.brand=VexClient", "-cp"
        };
        foreach (var item in client.GetProperty("arguments").GetProperty("jvm").EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
                arguments.Add(Replace(item.GetString()!, replacements));
            else if (IsAllowed(item))
                arguments.Add(Replace(GetValue(item), replacements));
        }
        arguments.AddRange(JvmArguments(config));
        arguments.Add(client.GetProperty("mainClass").GetString()!);
        foreach (var item in client.GetProperty("arguments").GetProperty("game").EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
                arguments.Add(Replace(item.GetString()!, replacements));
            else if (IsAllowed(item))
                arguments.Add(Replace(GetValue(item), replacements));
        }

        progress(0, 0, "Uruchamianie gry…");
        Directory.CreateDirectory(Path.GetDirectoryName(LogFile)!);
        var executable = string.IsNullOrWhiteSpace(config.JavaPath)
            ? (JavaRuntime.IsInstalled ? JavaRuntime.Executable : "javaw")
            : config.JavaPath;
        File.AppendAllText(LogFile,
            "Vex Client: " + executable + " " + string.Join(' ', arguments) + Environment.NewLine);
        return Process.Start(new ProcessStartInfo(executable)
        {
                        Arguments = string.Join(' ', arguments.Select(Quote)),
            WorkingDirectory = instance,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        })!;
    }

    private static bool IsAllowed(JsonElement rule)
    {
        var hasRules = rule.TryGetProperty("rules", out var rules) && rules.GetArrayLength() > 0;
        var allowed = !hasRules;
        if (hasRules)
        {
            foreach (var item in rules.EnumerateArray())
            {
                if (item.TryGetProperty("os", out var os))
                {
                    var name = os.TryGetProperty("name", out var value) ? value.GetString() : null;
                    if (name is not null && name != "windows")
                        continue;
                    if (os.TryGetProperty("arch", out var arch) && arch.GetString() != "x86")
                        continue;
                }
                allowed = item.GetProperty("action").GetString() == "allow";
            }
        }
        return allowed;
    }

    private static string GetValue(JsonElement rule) =>
        rule.TryGetProperty("value", out var value)
            ? (value.ValueKind == JsonValueKind.Array
                ? string.Join(' ', value.EnumerateArray().Select(item => item.GetString()))
                : value.GetString() ?? "")
            : "";

    private static string Replace(string text, Dictionary<string, string> map)
    {
        foreach (var pair in map)
            text = text.Replace(pair.Key, pair.Value);
        return text;
    }

    private static string Quote(string argument) =>
        argument.Length > 0 && !argument.Contains(' ') ? argument : "\"" + argument + "\"";
}

