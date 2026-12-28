namespace VexClient;

/// <summary>Okno główne z czterema zakładkami: Graj, Mody, Optymalizacja i Ustawienia.</summary>
internal sealed partial class MainForm : Form
{
    private readonly AppConfig _config;
    private readonly ContextServices _services;
    private readonly List<Button> _navButtons = new();
    private readonly Dictionary<string, Panel> _pages = new();
    private bool _busy;
    private bool _modsRunning;
    private bool _loginRunning;

    private MainForm(AppConfig config, ContextServices services)
    {
        _config = config;
        _services = services;
        Theme.StyleForm(this);
        Text = "Vex Client 1.0.0";
        ClientSize = new Size(1080, 700);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Theme.BuildIcon();
        KeyPreview = true;

        var sidebar = new Panel { Dock = DockStyle.Left, Width = 210, BackColor = Theme.Panel };
        Controls.Add(sidebar);
        var brand = Theme.Label("VEX CLIENT", new Font("Segoe UI", 15F, FontStyle.Bold), Theme.Accent);
        brand.Location = new Point(24, 28);
        sidebar.Controls.Add(brand);

        var names = new[] { "Graj", "Mody (Modrinth)", "Optymalizacja", "Ustawienia" };
        var top = 90;
        foreach (var name in names)
        {
            var button = Theme.Button(name, () => ShowPage(name), false);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Padding = new Padding(14, 0, 0, 0);
            button.Size = new Size(186, 44);
            button.Location = new Point(12, top);
            button.Font = new Font("Segoe UI", 10.5F);
            top += 50;
            sidebar.Controls.Add(button);
            _navButtons.Add(button);
        }
        var version = Theme.Label("v1.0.0 — Fabric " + config.Version, Theme.Small, Theme.Muted);
        version.Location = new Point(24, sidebar.Height - 40);
        version.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        sidebar.Controls.Add(version);

        _pages["Graj"] = BuildPlayPage();
        _pages["Mody (Modrinth)"] = BuildModsPage();
        _pages["Optymalizacja"] = BuildPerformancePage();
        _pages["Ustawienia"] = BuildSettingsPage();
        foreach (var page in _pages.Values)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            Controls.Add(page);
        }

        ShowPage("Graj");
        Shown += async (_, _) =>
        {
            await LoadVersionsAsync();
            await RefreshModsAsync();
            await SearchAsync(false);
        };
    }

    public static MainForm Create()
    {
        var config = AppConfig.Load();
        var account = new Account();
        return new MainForm(config, new ContextServices { Account = account });
    }

    private void ShowPage(string name)
    {
        foreach (var (key, page) in _pages)
            page.Visible = key == name;
        foreach (var button in _navButtons)
            button.BackColor = button.Text == name ? Theme.Accent : Theme.Card;
        if (name == "Mody (Modrinth)")
            _ = RefreshModsAsync();
    }

    private static Panel Page() => new()
    {
        BackColor = Theme.Background,
        Padding = new Padding(24, 22, 24, 22),
        AutoScroll = true,
        Dock = DockStyle.Fill
    };

    private static Panel PageTitle(string text)
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.Background };
        var label = Theme.Label(text, Theme.Title);
        label.Location = new Point(0, 0);
        panel.Controls.Add(label);
        return panel;
    }

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception error)
        {
            ShowError(error);
        }
    }

    private void SetStatus(string text)
    {
        if (IsDisposed)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(() => SetStatus(text));
            return;
        }
        _statusLabel.Text = text.Length > 120 ? text[..120] : text;
    }

    private void ShowError(Exception error)
    {
        if (IsDisposed)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(() => ShowError(error));
            return;
        }
        MessageBox.Show(this, error.Message, "Vex Client", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
