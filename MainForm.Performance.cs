namespace VexClient;

/// <summary>Zakładka „Optymalizacja": RAM, flagi JVM, profile i pakiet modów FPS.</summary>
internal sealed partial class MainForm
{
    private Label _ramLabel = null!;
    private TrackBar _ramSlider = null!;
    private Button _jvmButton = null!;
    private Button _profileButton = null!;
    private Button _packButton = null!;
    private readonly long _totalRam = AppConfig.TotalRamGb();
    private int _maxRam = 8;
    private readonly List<Control> _performanceCards = new();

    private Panel BuildPerformancePage()
    {
        var page = Page();
        page.Controls.Add(PageTitle("Optymalizacja"));
        _maxRam = (int)Math.Max(2, Math.Min(32, _totalRam - 2));
        if (_config.RamGb < 1 || _config.RamGb > _maxRam)
        {
            _config.RamGb = Math.Min(4, _maxRam);
            _config.Save();
        }
        _performanceCards.Clear();

        var profile = Theme.CardPanel(110);
        profile.Location = new Point(0, 0);
        profile.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        var profileTitle = Theme.Label("Profil wydajności", Theme.Heading, Theme.Text);
        profileTitle.Location = new Point(20, 16);
        profile.Controls.Add(profileTitle);
        var hint = Theme.Label(
            "Ustawia RAM, flagi JVM i grafikę w grze (przy następnym uruchomieniu).",
            Theme.Small, Theme.Muted, 600);
        hint.Location = new Point(20, 40);
        profile.Controls.Add(hint);
        _profileButton = Theme.Button(PresetCaption(_config.Profile), CycleProfile, false);
        _profileButton.Size = new Size(200, 34);
        _profileButton.Location = new Point(20, 64);
        profile.Controls.Add(_profileButton);
        _performanceCards.Add(profile);

        var ram = Theme.CardPanel(120);
        ram.Location = new Point(0, 122);
        ram.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _ramLabel = Theme.Label($"Przydział RAM: {_config.RamGb} GB", Theme.Heading, Theme.Text);
        _ramLabel.Location = new Point(20, 16);
        ram.Controls.Add(_ramLabel);
        _ramSlider = new TrackBar
        {
            Minimum = 1,
            Maximum = _maxRam,
            Value = Math.Clamp(_config.RamGb, 1, _maxRam),
            TickFrequency = Math.Max(1, _maxRam / 8),
            LargeChange = 1,
            SmallChange = 1,
            Location = new Point(16, 44),
            Width = 600,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Theme.Panel
        };
        _ramSlider.ValueChanged += (_, _) => _ramLabel.Text = $"Przydział RAM: {_ramSlider.Value} GB";
        _ramSlider.MouseCaptureChanged += (_, _) =>
        {
            _config.RamGb = _ramSlider.Value;
            _config.Save();
        };
        ram.Resize += (_, _) => _ramSlider.Width = Math.Max(200, ram.Width - 40);
        ram.Controls.Add(_ramSlider);
        var total = Theme.Label($"Pamięć komputera: {_totalRam} GB", Theme.Small, Theme.Muted);
        total.Location = new Point(20, 92);
        ram.Controls.Add(total);
        _performanceCards.Add(ram);

        var jvm = Theme.CardPanel(96);
        jvm.Location = new Point(0, 254);
        jvm.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        var jvmTitle = Theme.Label("Flagi JVM", Theme.Heading, Theme.Text);
        jvmTitle.Location = new Point(20, 16);
        jvm.Controls.Add(jvmTitle);
        _jvmButton = Theme.Button(_config.JvmPreset, CycleJvm, false);
        _jvmButton.Size = new Size(180, 34);
        _jvmButton.Location = new Point(20, 46);
        jvm.Controls.Add(_jvmButton);
        var jvmHint = Theme.Label(
            "Aikar: -XX:+AlwaysPreTouch i stały -Xms równy -Xmx. G1GC: lżejszy start.",
            Theme.Small, Theme.Muted, 460);
        jvmHint.Location = new Point(220, 54);
        jvm.Controls.Add(jvmHint);
        _performanceCards.Add(jvm);

        var pack = Theme.CardPanel(110);
        pack.Location = new Point(0, 362);
        pack.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        var packTitle = Theme.Label("Pakiet modów FPS", Theme.Heading, Theme.Text);
        packTitle.Location = new Point(20, 14);
        pack.Controls.Add(packTitle);
        var listed = Theme.Label(string.Join(", ", Modrinth.FpsPack.Values), Theme.Small, Theme.Muted, 620);
        listed.Location = new Point(20, 38);
        pack.Controls.Add(listed);
        _packButton = Theme.Button("Zainstaluj pakiet", InstallPack, true);
        _packButton.Size = new Size(180, 34);
        _packButton.Location = new Point(20, 62);
        pack.Controls.Add(_packButton);
        _performanceCards.Add(pack);

        foreach (var control in _performanceCards)
            page.Controls.Add(control);
        page.Resize += (_, _) => SizePerformanceCards();
        return page;
    }

    private void SizePerformanceCards()
    {
        var width = Math.Max(420, _profileButton.Parent!.Parent!.ClientSize.Width - 60);
        foreach (var control in _performanceCards)
            control.Width = width;
    }

    private static string PresetCaption(string name) => "Profil: " + name;

    private void CycleJvm()
    {
        var names = Game.JvmPresets.Keys.ToList();
        var index = (names.IndexOf(_config.JvmPreset) + 1) % names.Count;
        _config.JvmPreset = names[index];
        _config.Save();
        _jvmButton.Text = _config.JvmPreset;
    }

    private void CycleProfile()
    {
        var names = Game.Profiles.Keys.ToList();
        var index = (names.IndexOf(_config.Profile) + 1) % names.Count;
        ApplyProfile(names[index]);
    }

    /// <summary>Ustawia RAM, flagi JVM i grafikę w grze według wybranego profilu.</summary>
    private void ApplyProfile(string name)
    {
        if (!Game.Profiles.TryGetValue(name, out var profile))
            profile = Game.Profiles.Values.First();
        _profileButton.Text = PresetCaption(name);
        _config.Profile = name;
        _config.RamGb = Math.Min(profile.Ram, Math.Min(_maxRam, (int)Math.Max(2, _totalRam / 2)));
        _config.JvmPreset = profile.Jvm;
        _config.GraphicsPending = name;
        _config.Save();
        _ramSlider.Value = Math.Clamp(_config.RamGb, 1, _maxRam);
        _ramLabel.Text = $"Przydział RAM: {_ramSlider.Value} GB";
        _jvmButton.Text = _config.JvmPreset;
        SetStatus($"Profil {name} zapisany — grafika zmieni się przy następnym uruchomieniu gry.");
    }

    private async void InstallPack()
    {
        if (_busy || _modsRunning)
        {
            ShowError(new LauncherException("Zamknij grę lub poczekaj na koniec pobierania."));
            return;
        }
        _modsRunning = true;
        _packButton.Enabled = false;
        try
        {
            var result = await Modrinth.InstallAsync(Modrinth.FpsPack, _config.Version,
                _config.ModsDir(), SetStatus, CancellationToken.None);
            SetStatus($"Pakiet FPS: pobrano {result.Done.Count}, błędy: {result.Errors.Count}");
            await RefreshModsAsync();
            if (result.Errors.Count > 0)
                ShowError(new LauncherException("Nie pobrano:\n" + string.Join('\n', result.Errors)));
        }
        catch (Exception error)
        {
            ShowError(error);
        }
        finally
        {
            _modsRunning = false;
            _packButton.Enabled = true;
        }
    }
}
