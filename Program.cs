using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace VexClient;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Contains("--self-test"))
        {
            Environment.Exit(SelfTest.Run());
            return;
        }

        var config = AppConfig.Load();
        var account = new Account();
        var services = new ContextServices { Account = account };
        var api = new LauncherApi(config, account, services.Cancellation.Token);

        var steps = new List<(string Title, string Action, Func<Task> Handler, bool Close)>
        {
            ("Sprawdzanie plików", "Sprawdzanie plików launchera…", api.VerifyFilesAsync, false),
            ("Sprawdzanie środowiska", "Sprawdzanie środowiska…", api.VerifyRuntimeAsync, false),
            ("Sprawdzanie konta", "Sprawdzanie konta Microsoft…", api.VerifyAccountAsync, true)
        };
        Application.Run(new LoadingForm(steps));
    }
}

internal sealed class LauncherApi
{
    private readonly AppConfig _config;
    private readonly Account _account;
    private readonly CancellationToken _token;

    public LauncherApi(AppConfig config, Account account, CancellationToken token)
    {
        _config = config;
        _account = account;
        _token = token;
    }

    private static void Report(string message) => Debug.WriteLine(message);

    /// <summary>Sprawdza pliki konfiguracji i przygotowuje foldery gry i modów.</summary>
    public Task VerifyFilesAsync()
    {
        Directory.CreateDirectory(AppConfig.DataFolder);
        if (string.IsNullOrWhiteSpace(_config.GameDir))
            _config.GameDir = Path.Combine(AppConfig.DataFolder, "minecraft");
        Directory.CreateDirectory(_config.GameDir);
        Directory.CreateDirectory(_config.InstanceDir());
        Directory.CreateDirectory(_config.ModsDir());
        _config.Save();
        return Task.CompletedTask;
    }

    /// <summary>Pyta Fabric o profil wybranej wersji i pobiera Javę 21, jeśli brakuje.</summary>
    public async Task VerifyRuntimeAsync()
    {
        try
        {
            await Game.EnsureFabricAsync(_config.GameDir, _config.Version, Report)
                .WaitAsync(TimeSpan.FromSeconds(20), _token);
        }
        catch (Exception error)
        {
            Report("Fabric: " + error.Message);
        }
        await JavaRuntime.EnsureAsync(Report);
    }

    /// <summary>Odświeża token Microsoft, jeśli użytkownik jest zalogowany.</summary>
    public async Task VerifyAccountAsync()
    {
        if (!_account.SignedIn)
            return;
        try
        {
            await _account.SessionAsync(_config.ClientId);
        }
        catch (Exception error)
        {
            Report("Konto: " + error.Message);
        }
    }
}

/// <summary>Test wykonywany po kompilacji w GitHub Actions.</summary>
internal static class SelfTest
{
    public static int Run()
    {
        var log = new StringBuilder();
        try
        {
            var config = AppConfig.Load();
            log.AppendLine("Config OK: " + config.Version + " " + config.Loader);
            var mods = Path.Combine(AppConfig.DataFolder, "selftest-mods");
            try
            {
                Directory.CreateDirectory(mods);
                File.WriteAllText(Path.Combine(mods, "vex-mods.json"),
                    JsonSerializer.Serialize(new Dictionary<string, string> { ["sodium"] = "sodium.jar" }));
                File.WriteAllText(Path.Combine(mods, "sodium.jar"), "test");
                var found = Modrinth.Installed(mods);
                if (found.Count != 1)
                    throw new Exception("Nie znaleziono testowego moda.");
                var disabled = Modrinth.SetEnabled(found[0], false);
                if (Path.GetFileName(disabled.Path) != "sodium.jar.disabled")
                    throw new Exception("Zła nazwa po wyłączeniu.");
                var enabled = Modrinth.SetEnabled(disabled, true);
                if (Path.GetFileName(enabled.Path) != "sodium.jar")
                    throw new Exception("Zła nazwa po włączeniu.");
                Modrinth.Remove(enabled);
                if (Modrinth.Installed(mods).Count != 0)
                    throw new Exception("Mod nie został usunięty.");
                log.AppendLine("Modrinth OK");
            }
            finally
            {
                try { Directory.Delete(mods, true); } catch { }
            }

            log.AppendLine("Client ID OK: " + Account.ResolveClientId("00000000-0000-0000-0000-000000000001"));
            var flags = Game.JvmArguments(new AppConfig { RamGb = 4, JvmPreset = "Aikar", ExtraJvm = "-Dtest=1" });
            if (!flags.Contains("-Xmx4G") || !flags.Contains("-Dtest=1"))
                throw new Exception("Błędne flagi JVM.");
            log.AppendLine("Gra OK: " + string.Join(' ', flags));
            log.AppendLine("SUCCESS");
            Console.Out.Write(log.ToString());
            return 0;
        }
        catch (Exception error)
        {
            log.AppendLine("FAILURE: " + error);
            try { File.WriteAllText("self-test-error.txt", log.ToString()); } catch { }
            Console.Error.Write(log.ToString());
            return 1;
        }
    }
}
