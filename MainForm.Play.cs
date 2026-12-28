namespace VexClient;

/// <summary>Zakładka „Graj": konto Microsoft, wybór wersji i przycisk startu.</summary>
internal sealed partial class MainForm
{
    private Label _accountLabel = null!;
    private Button _accountButton = null!;
    private Button _versionButton = null!;
    private Button _loaderButton = null!;
    private Button _playButton = null!;
    private Label _statusLabel = null!;
    private ProgressBar _progressBar = null!;
    private readonly List<string> _availableVersions = new();

    private Panel BuildPlayPage()
    {
        var page = Page();
        page.Controls.Add(PageTitle("Graj"));

        var bottom = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 96,
            BackColor = Theme.Background
        };
        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Bottom,
            Height = 6,
            Style = ProgressBarStyle.Continuous
        };
        _statusLabel = Theme.Label("Gotowy", Theme.Small, Theme.Muted);
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.Padding = new Padding(0, 6, 0, 0);
        _playButton = Theme.Button("GRAJ", () => _ = PlayAsync(), true);
        _playButton.Font = Theme.Play;
        _playButton.Height = 56;
        _playButton.Dock = DockStyle.Top;
        bottom.Controls.Add(_playButton);
        bottom.Controls.Add(_statusLabel);
        bottom.Controls.Add(_progressBar);
        page.Controls.Add(bottom);

        var content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
        page.Controls.Add(content);
        content.BringToFront();

        var account = Theme.CardPanel(80);
        account.Location = new Point(0, 0);
        account.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _accountLabel = Theme.Label(
            _services.Account.SignedIn ? _services.Account.Name : "Nie zalogowano",
            new Font("Segoe UI", 12F, FontStyle.Bold), Theme.Text);
        _accountLabel.Location = new Point(20, 26);
        account.Controls.Add(_accountLabel);
        _accountButton = Theme.Button("", ToggleAccount, false);
        _accountButton.Size = new Size(200, 36);
        _accountButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _accountButton.Location = new Point(account.Width - 220, 22);
        account.Resize += (_, _) => _accountButton.Left = account.Width - _accountButton.Width - 20;
        account.Controls.Add(_accountButton);
        content.Controls.Add(account);
        RefreshAccount();

        var versions = Theme.CardPanel(96);
        versions.Location = new Point(0, account.Bottom + 12);
        versions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        var caption = Theme.Label("Wersja Minecrafta", Theme.Small, Theme.Muted);
        caption.Location = new Point(20, 16);
        versions.Controls.Add(caption);

        _versionButton = Theme.Button(_config.Version, () => _ = PickVersionAsync(), false);
        _versionButton.Size = new Size(220, 30);
        _versionButton.Location = new Point(20, 42);
        versions.Controls.Add(_versionButton);

        _loaderButton = Theme.Button("Fabric", ToggleLoader, false);
        _loaderButton.Size = new Size(110, 30);
        _loaderButton.Location = new Point(252, 42);
        UpdateLoaderButton();
        versions.Controls.Add(_loaderButton);

        var openFolder = Theme.Button("Folder gry", () => OpenFolder(_config.InstanceDir()), false);
        openFolder.Size = new Size(120, 30);
        openFolder.Location = new Point(374, 42);
        versions.Controls.Add(openFolder);
        content.Controls.Add(versions);

        var resize = new Action(() =>
        {
            var width = Math.Max(420, content.ClientSize.Width - 54);
            account.Width = width;
            versions.Width = width;
        });
        content.Resize += (_, _) => resize();
        resize();
        return page;
    }

    /// <summary>Pokazuje listę wersji w osobnym oknie i ustawia wybraną.</summary>
    private async Task PickVersionAsync()
    {
        if (_busy || _availableVersions.Count == 0)
            return;
        using var dialog = new Form
        {
            Text = "Wybierz wersję",
            ClientSize = new Size(360, 420),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Theme.Background,
            ForeColor = Theme.Text,
            FormBorderStyle = FormBorderStyle.SizableToolWindow
        };
        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Card,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 10.5F),
            IntegralHeight = false
        };
        foreach (var version in _availableVersions)
            list.Items.Add(version);
        list.SelectedItem = _config.Version;
        list.DoubleClick += (_, _) => dialog.DialogResult = DialogResult.OK;
        dialog.Controls.Add(list);
        var confirm = Theme.Button("Wybierz", () => dialog.DialogResult = DialogResult.OK, true);
        confirm.Dock = DockStyle.Bottom;
        confirm.Height = 40;
        dialog.Controls.Add(confirm);

        if (dialog.ShowDialog(this) != DialogResult.OK || list.SelectedItem is not string chosen)
            return;
        if (chosen == _config.Version)
            return;
        _config.Version = chosen;
        _config.Save();
        _versionButton.Text = chosen;
        _selectedMods.Clear();
        UpdateSelection();
        await RefreshModsAsync();
        await SearchAsync(false);
    }

    private void UpdateLoaderButton()
    {
        _loaderButton.Text = _config.Loader == "fabric" ? "Fabric" : "Vanilla";
    }

    private async void ToggleLoader()
    {
        if (_busy)
            return;
        _config.Loader = _config.Loader == "fabric" ? "vanilla" : "fabric";
        _config.Save();
        UpdateLoaderButton();
        await LoadVersionsAsync();
    }

    private async Task LoadVersionsAsync()
    {
        try
        {
            var versions = await Game.ListVersionsAsync(_config.Loader);
            BeginInvoke(() =>
            {
                _availableVersions.Clear();
                _availableVersions.AddRange(versions);
                if (!versions.Contains(_config.Version) && versions.Count > 0)
                {
                    _config.Version = versions[0];
                    _config.Save();
                }
                _versionButton.Text = _config.Version;
            });
        }
        catch (Exception error)
        {
            SetStatus("Nie pobrano listy wersji: " + error.Message);
        }
    }

    private void RefreshAccount()
    {
        var signed = _services.Account.SignedIn;
        _accountLabel.Text = signed ? _services.Account.Name : "Nie zalogowano";
        _accountButton.Text = signed ? "Wyloguj" : "Zaloguj przez Microsoft";
    }

    private async void ToggleAccount()
    {
        if (_loginRunning)
            return;
        if (_services.Account.SignedIn)
        {
            _services.Account.Logout();
            RefreshAccount();
            return;
        }
        _loginRunning = true;
        _accountLabel.Text = "Dokończ logowanie w przeglądarce…";
        _accountButton.Text = "Anuluj";
        try
        {
            var name = await _services.Account.LoginAsync(_config.ClientId);
            SetStatus("Zalogowano jako " + name);
        }
        catch (Exception error)
        {
            ShowError(error);
        }
        finally
        {
            _loginRunning = false;
            RefreshAccount();
        }
    }

    private async Task PlayAsync()
    {
        if (_busy)
            return;
        if (_modsRunning)
        {
            ShowError(new LauncherException("Poczekaj na zakończenie pobierania modów."));
            return;
        }
        if (!_services.Account.SignedIn)
        {
            ShowError(new LauncherException("Najpierw zaloguj się kontem Microsoft."));
            return;
        }
        _busy = true;
        _playButton.Enabled = false;
        _playButton.Text = "PRZYGOTOWYWANIE…";
        try
        {
            var config = _config;
            var instance = _config.InstanceDir();
            _progressBar.Style = ProgressBarStyle.Marquee;
            var session = await _services.Account.SessionAsync(config.ClientId);
            var process = await Task.Run(() => Game.Launch(config, instance, session,
                (value, total, text) => BeginInvoke(() => UpdateProgress(value, total, text)),
                CancellationToken.None));
            config.GraphicsPending = "";
            config.Save();
            _progressBar.Style = ProgressBarStyle.Continuous;
            _playButton.Text = "GRA URUCHOMIONA";
            if (config.MinimizeOnPlay)
                WindowState = FormWindowState.Minimized;
            var code = await ProcessLauncher.RunAsync(process, SetStatus, CancellationToken.None);
            WindowState = FormWindowState.Normal;
            Activate();
            if (code != 0)
                ShowError(new LauncherException($"Gra zakończyła się kodem {code}.\nLog: {Game.LogFile}"));
        }
        catch (Exception error)
        {
            ShowError(error);
        }
        finally
        {
            _busy = false;
            _progressBar.Style = ProgressBarStyle.Continuous;
            _progressBar.Value = 0;
            _playButton.Enabled = true;
            _playButton.Text = "GRAJ";
        }
    }

    private void UpdateProgress(int value, int total, string text)
    {
        SetStatus(text);
        if (total <= 0)
            return;
        _progressBar.Style = ProgressBarStyle.Continuous;
        _progressBar.Maximum = total;
        _progressBar.Value = Math.Min(value, total);
    }
}
