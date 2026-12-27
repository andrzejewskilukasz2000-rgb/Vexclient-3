using System.Diagnostics;
using System.Text;

namespace VexClient;

/// <summary>Uruchamia grę w osobnym procesie, przechwytując jej wyjście do logu.</summary>
internal static class ProcessLauncher
{
    public static async Task<int> RunAsync(Process process, Action<string> status, CancellationToken token)
    {
        var log = new StringBuilder();
        process.OutputDataReceived += (_, e) => Append(log, e.Data);
        process.ErrorDataReceived += (_, e) => Append(log, e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var registration = token.Register(() =>
        {
            try { process.Kill(true); } catch { }
        });
        await process.WaitForExitAsync(CancellationToken.None);
        File.AppendAllText(Game.LogFile, log.ToString());
        status(process.ExitCode == 0 ? "Gotowy" : $"Gra zakończyła się kodem {process.ExitCode}");
        return process.ExitCode;
    }

    private static void Append(StringBuilder log, string? line)
    {
        if (string.IsNullOrEmpty(line))
            return;
        lock (log)
        {
            log.AppendLine(line);
            if (log.Length > 200_000)
                log.Remove(0, log.Length - 100_000);
        }
    }
}
