namespace VexClient;

/// <summary>Zakładka „Mody": wyszukiwanie w Modrinth, pobieranie i zarządzanie plikami.</summary>
internal sealed partial class MainForm
{
    private const string Placeholder = "Szukaj modów na Modrinth…";
    private TextBox _searchBox = null!;
    private Panel _results = null!;
    private Panel _installedPanel = null!;
    private Button _moreButton = null!;
    private Button _downloadButton = null!;
    private Label _modStatus = null!;
    private readonly Dictionary<string, string> _selectedMods = new();
    private int _searchOffset;
    private string _lastQuery = "";
    private int _modSearchId;

    private Panel BuildModsPage()
    {
        var page = Page();
        page.Controls.Add(PageTitle("Mody (Modrinth)"));

        var search = Theme.CardPanel(96);
        search.Location = new Point(0, 60);
        _searchBox = new TextBox
        {
            Text = Placeholder,
            ForeColor = Theme.Muted,
            BackColor = Theme.Card,
            BorderStyle = BorderStyle.FixedSingle,
            Location = new Point(20, 22),
            Width = 420,
            Height = 30,
            Font = Theme.Body
        };
        _searchBox.GotFocus += (_, _) => ClearPlaceholder();
        _searchBox.LostFocus += (_, _) => SetPlaceholder();
        _searchBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            e.SuppressKeyPress = true;
            _ = SearchAsync(false);
        };
        search.Controls.Add(_searchBox);
        var searchButton = Theme.Button("Szukaj", () => _ = SearchAsync(false));
        searchButton.Size = new Size(100, 30);
        searchButton.Location = new Point(452, 22);
        search.Controls.Add(searchButton);

        _moreButton = Theme.Button("Wczytaj więcej", () => _ = SearchAsync(true), false);
        _moreButton.Size = new Size(150, 30);
        _moreButton.Location = new Point(20, 58);
        _moreButton.Enabled = false;
        search.Controls.Add(_moreButton);

        _downloadButton = Theme.Button("", () => _ = DownloadSelectedAsync(), true);
        _downloadButton.Size = new Size(230, 30);
        _downloadButton.Location = new Point(560, 58);
        _downloadButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        search.Resize += (_, _) => _downloadButton.Left = search.Width - _downloadButton.Width - 20;
        search.Controls.Add(_downloadButton);

        _modStatus = Theme.Label("Wpisz nazwę i naciśnij Szukaj.", Theme.Small, Theme.Muted, 360);
        _modStatus.Location = new Point(180, 64);
        search.Controls.Add(_modStatus);
        page.Controls.Add(search);

        _results = new Panel
        {
            Location = new Point(0, 170),
            Width = page.Width,
            Height = 400,
            AutoScroll = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Theme.Background
        };
        page.Controls.Add(_results);
        page.Resize += (_, _) => _results.Width = page.Width;
        UpdateSelection();
        return page;
    }

    private Panel BuildInstalledPage()
    {
        var page = Page();
        page.Controls.Add(PageTitle("Mody (Modrinth)"));
        var header = Theme.CardPanel(60);
        header.Location = new Point(0, 60);
        var refresh = Theme.Button("Odśwież", async () => await RefreshModsAsync(), false);
        refresh.Size = new Size(110, 30);
        refresh.Location = new Point(20, 15);
        header.Controls.Add(refresh);
        var folder = Theme.Button("Folder mods", () => OpenFolder(_config.ModsDir()), false);
        folder.Size = new Size(130, 30);
        folder.Location = new Point(142, 15);
        header.Controls.Add(folder);
        page.Controls.Add(header);

        _installedPanel = new Panel
        {
            Location = new Point(0, 134),
            Width = page.Width,
            Height = 430,
            AutoScroll = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Theme.Background
        };
        page.Controls.Add(_installedPanel);
        page.Resize += (_, _) => _installedPanel.Width = page.Width;
        return page;
    }

    private void ClearPlaceholder()
    {
        if (_searchBox.Text != Placeholder)
            return;
        _searchBox.Text = "";
        _searchBox.ForeColor = Theme.Text;
    }

    private void SetPlaceholder()
    {
        if (_searchBox.Text.Length > 0)
            return;
        _searchBox.Text = Placeholder;
        _searchBox.ForeColor = Theme.Muted;
    }

    private string CurrentQuery() => _searchBox.Text == Placeholder ? "" : _searchBox.Text.Trim();

    private async Task SearchAsync(bool more)
    {
        if (!more)
        {
            _lastQuery = CurrentQuery();
            _searchOffset = 0;
        }
        var id = ++_modSearchId;
        _modStatus.Text = "Wyszukiwanie…";
        _moreButton.Enabled = false;
        try
        {
            var result = await Modrinth.SearchAsync(_lastQuery, _config.Version, _searchOffset);
            if (id != _modSearchId)
                return;
            if (!more)
                _results.Controls.Clear();
            var top = _results.Controls.Count > 0
                ? _results.Controls[^1].Bottom + 6
                : 6;
            foreach (var hit in result.Hits)
            {
                var row = ResultRow(hit);
                row.Location = new Point(6, top);
                top += row.Height + 6;
                _results.Controls.Add(row);
            }
            _searchOffset += result.Hits.Count;
            _moreButton.Enabled = result.Hits.Count > 0 && _searchOffset < result.Total;
            _modStatus.Text = $"Znaleziono: {result.Total} • Fabric {_config.Version}";
        }
        catch (Exception error)
        {
            _modStatus.Text = "Błąd połączenia z Modrinth";
            ShowError(error);
        }
    }

    private Control ResultRow(ModHit hit)
    {
        var row = new Panel
        {
            Height = 82,
            Width = _results.Width - 28,
            BackColor = Theme.Card,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        var toggle = new CheckBox
        {
            Location = new Point(10, 30),
            Size = new Size(20, 20),
            Checked = _selectedMods.ContainsKey(hit.ProjectId),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Card
        };
        toggle.CheckedChanged += (_, _) =>
        {
            if (toggle.Checked)
                _selectedMods[hit.ProjectId] = hit.Title;
            else
                _selectedMods.Remove(hit.ProjectId);
            UpdateSelection();
        };
        row.Controls.Add(toggle);

        var title = Theme.Label(hit.Title, Theme.Heading, Theme.Text, row.Width - 60);
        title.Location = new Point(40, 12);
        row.Controls.Add(title);
        var meta = Theme.Label($"{hit.Author} • {hit.Downloads:N0} pobrań".Replace(",", " "),
            Theme.Small, Theme.Muted, row.Width - 60);
        meta.Location = new Point(40, 36);
        row.Controls.Add(meta);
        var description = Theme.Label(
            hit.Description.Length > 130 ? hit.Description[..130] : hit.Description,
            Theme.Small, Theme.Muted, row.Width - 60);
        description.Location = new Point(40, 56);
        row.Controls.Add(description);
        row.Resize += (_, _) =>
        {
            foreach (Control control in row.Controls)
                if (control is Label text)
                    text.Width = row.Width - 60;
        };
        return row;
    }

    private void UpdateSelection()
    {
        var count = _selectedMods.Count;
        _downloadButton.Text = $"Pobierz zaznaczone ({count})";
        _downloadButton.Enabled = count > 0 && !_modsRunning;
    }

    private async Task DownloadSelectedAsync()
    {
        if (_modsRunning || _selectedMods.Count == 0)
            return;
        if (_busy)
        {
            ShowError(new LauncherException("Zamknij grę przed instalacją modów."));
            return;
        }
        _modsRunning = true;
        UpdateSelection();
        try
        {
            var projects = new Dictionary<string, string>(_selectedMods);
            var result = await Modrinth.InstallAsync(projects, _config.Version, _config.ModsDir(),
                text => BeginInvoke(() => _modStatus.Text = text), CancellationToken.None);
            _selectedMods.Clear();
            _modStatus.Text = $"Gotowe: {result.Done.Count}, błędy: {result.Errors.Count}";
            await RefreshModsAsync();
            if (result.Errors.Count > 0)
                ShowError(new LauncherException("Nie pobrano:\n" + string.Join('\n', result.Errors)));
            else
                MessageBox.Show(this, "Zainstalowano:\n" + string.Join('\n', result.Done), "Vex Client",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception error)
        {
            ShowError(error);
        }
        finally
        {
            _modsRunning = false;
            UpdateSelection();
            await SearchAsync(false);
        }
    }

    /// <summary>Odświeża listę plików w folderze mods.</summary>
    public async Task RefreshModsAsync()
    {
        await Task.CompletedTask;
        if (_installedPanel is null)
            return;
        _installedPanel.Controls.Clear();
        List<InstalledMod> mods;
        try
        {
            mods = Modrinth.Installed(_config.ModsDir());
        }
        catch (Exception error)
        {
            ShowError(error);
            return;
        }
        if (mods.Count == 0)
        {
            var empty = Theme.Label("Brak modów dla tej wersji.", Theme.Body, Theme.Muted);
            empty.Location = new Point(10, 20);
            _installedPanel.Controls.Add(empty);
        }
        var top = 6;
        foreach (var mod in mods)
        {
            var row = new Panel
            {
                Location = new Point(6, top),
                Height = 46,
                Width = _installedPanel.Width - 30,
                BackColor = Theme.Card,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            top += 52;
            var name = Theme.Label(Path.GetFileName(mod.Path), Theme.Body, Theme.Text, row.Width - 260);
            name.Location = new Point(14, 14);
            row.Controls.Add(name);
            var current = mod;
            var toggle = new CheckBox
            {
                Text = "Włączony",
                Checked = mod.Enabled,
                Location = new Point(row.Width - 220, 13),
                Size = new Size(110, 20),
                ForeColor = Theme.Text,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            toggle.CheckedChanged += (_, _) =>
            {
                if (toggle.Checked == current.Enabled)
                    return;
                if (_busy || _modsRunning)
                {
                    toggle.Checked = current.Enabled;
                    ShowError(new LauncherException(
                        "Najpierw zamknij grę lub poczekaj na koniec pobierania."));
                    return;
                }
                try
                {
                    current = Modrinth.SetEnabled(current, toggle.Checked);
                    name.Text = Path.GetFileName(current.Path);
                }
                catch (Exception error)
                {
                    toggle.Checked = current.Enabled;
                    ShowError(error);
                }
            };
            row.Controls.Add(toggle);
            var remove = Theme.Button("Usuń", () =>
            {
                if (_busy || _modsRunning)
                {
                    ShowError(new LauncherException(
                        "Najpierw zamknij grę lub poczekaj na koniec pobierania."));
                    return;
                }
                if (MessageBox.Show(this, "Usunąć " + Path.GetFileName(current.Path) + "?",
                        "Vex Client", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                try
                {
                    Modrinth.Remove(current);
                }
                catch (Exception error)
                {
                    ShowError(error);
                }
                _ = RefreshModsAsync();
            }, false);
            remove.Size = new Size(70, 28);
            remove.Location = new Point(row.Width - 90, 9);
            remove.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            row.Controls.Add(remove);
            _installedPanel.Controls.Add(row);
        }
    }
}
