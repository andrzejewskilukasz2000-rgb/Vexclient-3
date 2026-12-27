using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace VexClient;

/// <summary>Błąd, który użytkownik powinien zobaczyć w oknie dialogowym.</summary>
internal sealed class LauncherException : Exception
{
    public LauncherException(string message) : base(message) { }
}

/// <summary>Przechwytuje przekierowanie z przeglądarki na lokalny adres (http://localhost:port/).</summary>
internal sealed class CallbackListener : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _expectedState;

    public string RedirectUri { get; }

    public CallbackListener(string expectedState)
    {
        _expectedState = expectedState;
        var port = FreePort();
        RedirectUri = $"http://localhost:{port}/";
        _listener.Prefixes.Add(RedirectUri);
        _listener.Start();
    }

    private static int FreePort()
    {
        var socket = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }

    /// <summary>Czeka na kod autoryzacji, maksymalnie 5 minut.</summary>
    public async Task<Dictionary<string, string>> WaitAsync()
    {
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while (DateTime.UtcNow < deadline)
        {
            var context = await _listener.GetContextAsync();
            var query = Parse(context.Request.Url?.Query);
            var valid = query.TryGetValue("state", out var state) && state == _expectedState
                        && (query.ContainsKey("code") || query.ContainsKey("error"));
            var body = Encoding.UTF8.GetBytes(Page(valid));
            context.Response.StatusCode = valid ? 200 : 400;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = body.Length;
            await context.Response.OutputStream.WriteAsync(body);
            context.Response.Close();
            if (valid)
                return query;
        }
        throw new LauncherException("Upłynął czas logowania. Spróbuj ponownie.");
    }

    private static string Page(bool valid)
    {
        var text = valid ? "Możesz wrócić do Vex Client." : "Nieprawidłowe żądanie.";
        return "<!doctype html><meta charset=\"utf-8\"><title>Vex Client</title>"
               + "<body style=\"background:#0b0c10;color:#fff;font:20px sans-serif;text-align:center;padding-top:20vh\">"
               + text + "</body>";
    }

    private static Dictionary<string, string> Parse(string? query)
    {
        var result = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(query))
            return result;
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(parts[0]);
            var value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : "";
            result[key] = value;
        }
        return result;
    }

    public void Dispose()
    {
        try { _listener.Stop(); } catch { }
        _listener.Close();
    }
}

internal sealed class Account
{
    private const string AuthBase = "https://login.microsoftonline.com/consumers/oauth2/v2.0";
    private const string Scope = "XboxLive.signin offline_access";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static readonly string AccountFile = Path.Combine(AppConfig.DataFolder, "account.json");
    private Session? _session;
    private DateTime _sessionTime;

    public string Name { get; private set; } = "";

    public Account()
    {
        var saved = ReadAccount();
        if (saved is not null)
            Name = saved.Name;
    }

    public bool SignedIn => !string.IsNullOrEmpty(Name);

    private sealed record Stored(string Name, string Uuid, string RefreshToken);

    private static Stored? ReadAccount()
    {
        try
        {
            if (!File.Exists(AccountFile))
                return null;
            var json = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(
                File.ReadAllText(AccountFile));
            if (json is null || !json.TryGetValue("refresh_token", out var protectedToken))
                return null;
            var token = ProtectedData.Unprotect(Convert.FromBase64String(protectedToken), null,
                DataProtectionScope.CurrentUser);
            return new Stored(json["name"], json["uuid"], Encoding.UTF8.GetString(token));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Store(string name, string uuid, string refreshToken)
    {
        Directory.CreateDirectory(AppConfig.DataFolder);
        var token = ProtectedData.Protect(Encoding.UTF8.GetBytes(refreshToken), null,
            DataProtectionScope.CurrentUser);
        var json = new Dictionary<string, string>
        {
            ["name"] = name,
            ["uuid"] = uuid,
            ["refresh_token"] = Convert.ToBase64String(token)
        };
        File.WriteAllText(AccountFile,
            System.Text.Json.JsonSerializer.Serialize(json, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        Name = name;
    }

    public void Logout()
    {
        _session = null;
        Name = "";
        try { File.Delete(AccountFile); } catch { }
    }

    public static string ResolveClientId(string configured)
    {
        var value = (string.IsNullOrWhiteSpace(configured) ? BuildInfo.ClientId : configured).Trim();
        if (!Guid.TryParse(value, out _))
            throw new LauncherException("Brak poprawnego Client ID aplikacji Azure. Wpisz go w zakładce Ustawienia.");
        return value;
    }

    public async Task<string> LoginAsync(string configuredId)
    {
        var clientId = ResolveClientId(configuredId);
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(64));
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));
        using var listener = new CallbackListener(state);
        var url = $"{AuthBase}/authorize?client_id={Uri.EscapeDataString(clientId)}"
                  + "&response_type=code&response_mode=query"
                  + $"&redirect_uri={Uri.EscapeDataString(listener.RedirectUri)}"
                  + $"&scope={Uri.EscapeDataString(Scope)}"
                  + $"&state={Uri.EscapeDataString(state)}"
                  + $"&code_challenge={challenge}&code_challenge_method=S256";
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

        var answer = await listener.WaitAsync();
        if (!answer.TryGetValue("code", out var code))
            throw new LauncherException(answer.TryGetValue("error_description", out var why)
                ? why
                : "Logowanie zostało odrzucone.");

        var form = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = listener.RedirectUri,
            ["code_verifier"] = verifier
        };
        var token = await PostForm($"{AuthBase}/token", form);
        var refresh = token.GetProperty("refresh_token").GetString() ?? "";
        return await FinishLogin(token.GetProperty("access_token").GetString() ?? "", refresh);
    }

    public async Task<Session> SessionAsync(string configuredId)
    {
        if (_session is not null && DateTime.UtcNow - _sessionTime < TimeSpan.FromHours(12))
            return _session;

        var saved = ReadAccount() ?? throw new LauncherException("Najpierw zaloguj się kontem Microsoft.");
        var clientId = ResolveClientId(configuredId);
        var form = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = saved.RefreshToken
        };
        using var response = await Http.PostAsync($"{AuthBase}/token", new FormUrlEncodedContent(form));
        if (!response.IsSuccessStatusCode)
        {
            Logout();
            throw new LauncherException("Sesja wygasła. Zaloguj się ponownie.");
        }
        var token = System.Text.Json.JsonDocument
            .Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var refresh = token.TryGetProperty("refresh_token", out var rotated)
            ? rotated.GetString() ?? saved.RefreshToken
            : saved.RefreshToken;
        await FinishLogin(token.GetProperty("access_token").GetString() ?? "", refresh);
        return _session!;
    }

    private async Task<string> FinishLogin(string microsoftToken, string refreshToken)
    {
        var xbl = await PostJson("https://user.auth.xboxlive.com/user/authenticate", new
        {
            Properties = new { AuthMethod = "RPS", SiteName = "user.auth.xboxlive.com", RpsTicket = "d=" + microsoftToken },
            RelyingParty = "http://auth.xboxlive.com",
            TokenType = "JWT"
        });
        var xblToken = xbl.GetProperty("Token").GetString() ?? "";
        var userHash = xbl.GetProperty("DisplayClaims").GetProperty("xui")[0].GetProperty("uhs").GetString() ?? "";

        var xsts = await PostJson("https://xsts.auth.xboxlive.com/xsts/authorize", new
        {
            Properties = new { SandboxId = "RETAIL", UserTokens = new[] { xblToken } },
            RelyingParty = "rp://api.minecraftservices.com/",
            TokenType = "JWT"
        });
        var xstsToken = xsts.GetProperty("Token").GetString() ?? "";

        var minecraft = await PostJson("https://api.minecraftservices.com/authentication/login_with_xbox", new
        {
            identityToken = $"XBL3.0 x={userHash};{xstsToken}"
        });
        var access = minecraft.GetProperty("access_token").GetString() ?? "";

        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.minecraftservices.com/minecraft/profile");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", access);
        using var profile = await Http.SendAsync(request);
        if (profile.StatusCode == HttpStatusCode.NotFound)
            throw new LauncherException("To konto nie posiada Minecraft: Java Edition.");
        if (!profile.IsSuccessStatusCode)
            throw new LauncherException("Nie udało się pobrać profilu Minecraft. Zaloguj się ponownie.");
        var data = System.Text.Json.JsonDocument.Parse(await profile.Content.ReadAsStringAsync()).RootElement;

        var name = data.GetProperty("name").GetString() ?? "";
        var uuid = data.GetProperty("id").GetString() ?? "";
        Store(name, uuid, refreshToken);
        _session = new Session(name, uuid, access);
        _sessionTime = DateTime.UtcNow;
        return name;
    }

    private static async Task<System.Text.Json.JsonElement> PostForm(string url, Dictionary<string, string> form)
    {
        using var response = await Http.PostAsync(url, new FormUrlEncodedContent(form));
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new LauncherException(ReadError(body) ?? "Logowanie zostało odrzucone przez Microsoft.");
        return System.Text.Json.JsonDocument.Parse(body).RootElement;
    }

    private static async Task<System.Text.Json.JsonElement> PostJson(string url, object payload)
    {
        var content = new StringContent(System.Text.Json.JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await Http.PostAsync(url, content);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new LauncherException("Logowanie Xbox nie powiodło się. Sprawdź, czy konto ma profil Xbox "
                                        + "i czy nie jest kontem dziecka bez zgody rodzica.");
        return System.Text.Json.JsonDocument.Parse(body).RootElement;
    }

    private static string? ReadError(string body)
    {
        try
        {
            var root = System.Text.Json.JsonDocument.Parse(body).RootElement;
            if (root.TryGetProperty("error_description", out var description))
                return description.GetString();
            if (root.TryGetProperty("error", out var error))
                return error.GetString();
        }
        catch
        {
        }
        return null;
    }

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

internal sealed record Session(string Username, string Uuid, string Token);
