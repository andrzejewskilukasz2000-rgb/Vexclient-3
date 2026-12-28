using System.Diagnostics;

namespace VexClient;

/// <summary>Zakładka „Ustawienia": ścieżki, Client ID Azure, rozdzielczość i zapis do JSON.</summary>
internal sealed partial class MainForm
{
    private readonly Dictionary<string, TextBox> _fields = new();
    private CheckBox _minimize = null!;
    private string _clientIdActual = "";
    private int _settingsTop = 6;
    private const string ClientIdPlaceholder = "wbudowany";

    private Panel BuildSettingsPage()
    {
        var page = Page();
        page.Controls.Add(PageTitle("Ustawienia"));

        var scroll = new Panel
        {
            Location = new Point(0, 58),
            Width = page.Width,
            Height = Math.Max(320, page.ClientSize.Height - 88),
            AutoScroll = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Theme.Background,
            Padding = new Padding(22, 6, 22, 6)
        };
        page.Controls.Add(scroll);
        page.Resize += (_, _) =>
        {
            scroll.Width = Math.Max(420, page.ClientSize.Width - 10);
            scroll.Height = Math.Max(320, page.ClientSize.Height - 88);
        };

        _settingsTop = 6;
        _settingsTop = AddField(scroll, _settingsTop, "game_dir", "Folder danych gry",
            _config.GameDir, "folder");
        _settingsTop = AddField(scroll, _settingsTop, "java_path",
            "Własna Java (puste = pobierana automatycznie)", _config.JavaPath, "file");
        _settingsTop = AddField(scroll, _settingsTop, "extra_jvm", "Dodatkowe argumenty JVM",
            _config.ExtraJvm, null);
        _settingsTop = AddResolution(scroll, _settingsTop);
        _clientIdActual = _config.ClientId;
        _settingsTop = AddField(scroll, _settingsTop, "client_id", "Client ID aplikacji Azure",
            _clientIdActual, "clientid");

        _minimize = new CheckBox
        {
            Text = "Minimalizuj launcher podczas gry",
            Checked = _config.MinimizeOnPlay,
            Location = new Point(24, _settingsTop + 6),
            Size = new Size(320, 24),
            ForeColor = Theme.Text,
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Background
        };
        scroll.Controls.Add(_minimize);
        _settingsTop += 46;

        var save = Theme.Button("Zapisz ustawienia", SaveSettings, true);
        save.Size = new Size(180, 38);
        save.Location = new Point(24, _settingsTop);
        scroll.Controls.Add(save);

        var folder = Theme.Button("Otwórz folder konfiguracji",
            () => OpenFolder(AppConfig.DataFolder), false);
        folder.Size = new Size(210, 38);
        folder.Location = new Point(216, _settingsTop);
        scroll.Controls.Add(folder);
        return page;
    }

    private int AddField(Panel parent, int top, string key, string caption, string value,
        string? picker)
    {
        var label = Theme.Label(caption, Theme.Small, Theme.Muted);
        label.Location = new Point(24, top);
        parent.Controls.Add(label);
        var box = new TextBox
        {
            Text = value,
            Location = new Point(24, top + 22),
            Width = 560,
            Height = 28,
            BackColor = Theme.Card,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        parent.Controls.Add(box);
        _fields[key] = box;
        parent.Resize += (_, _) =>
        {
            box.Width = Math.Max(240, parent.ClientSize.Width - (picker is null ? 90 : 200));
        };
        box.Width = Math.Max(240, parent.ClientSize.Width - (picker is null ? 90 : 200));

        if (picker is "folder" or "file")
        {
            var choose = Theme.Button("Wybierz", () =>
            {
                if (picker == "folder")
                {
                    using var dialog = new FolderBrowserDialog();
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        box.Text = dialog.SelectedPath;
                }
                else
                {
                    using var dialog = new OpenFileDialog
                    {
                        Filter = "Java|javaw.exe;java.exe|Wszystkie pliki|*.*"
                    };
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        box.Text = dialog.FileName;
                }
            }, false);
            choose.Size = new Size(100, 28);
            choose.Location = new Point(24, top + 22);
            choose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            box.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            parent.Controls.Add(choose);
            parent.Resize += (_, _) => choose.Left = Math.Max(180, parent.ClientSize.Width - 130);
            choose.Left = Math.Max(180, parent.ClientSize.Width - 130);
            box.Width = Math.Max(160, choose.Left - 34);
            parent.Resize += (_, _) => box.Width = Math.Max(160, choose.Left - 34);
        }
        else if (picker == "clientid")
        {
            var paste = Theme.Button("Wklej", PasteClientId, false);
            paste.Size = new Size(100, 28);
            paste.Location = new Point(24, top + 22);
            paste.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            box.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            parent.Controls.Add(paste);
            parent.Resize += (_, _) => paste.Left = Math.Max(180, parent.ClientSize.Width - 130);
            paste.Left = Math.Max(180, parent.ClientSize.Width - 130);
            box.Width = Math.Max(160, paste.Left - 34);
            parent.Resize += (_, _) => box.Width = Math.Max(160, paste.Left - 34);
            SetClientIdPlaceholder();
            box.GotFocus += (_, _) =>
            {
                if (box.Text != ClientIdPlaceholder)
                    return;
                box.Text = _clientIdActual;
                box.ForeColor = Theme.Text;
            };
            box.LostFocus += (_, _) => SetClientIdPlaceholder();
        }
        return top + 64;
    }

    private int AddResolution(Panel parent, int top)
    {
        var label = Theme.Label("Rozdzielczość okna gry (szerokość / wysokość)",
            Theme.Small, Theme.Muted);
        label.Location = new Point(24, top);
        parent.Controls.Add(label);
        var width = new TextBox
        {
            Text = _config.Width.ToString(),
            Location = new Point(24, top + 22),
            Width = 100,
            BackColor = Theme.Card,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        var height = new TextBox
        {
            Text = _config.Height.ToString(),
            Location = new Point(134, top + 22),
            Width = 100,
            BackColor = Theme.Card,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle
        };
        parent.Controls.Add(width);
        parent.Controls.Add(height);
        _fields["width"] = width;
        _fields["height"] = height;
        return top + 64;
    }

    private void SetClientIdPlaceholder()
    {
        var box = _fields["client_id"];
        if (_clientIdActual.Length > 0 || box.Focused)
            return;
        box.Text = ClientIdPlaceholder;
        box.ForeColor = Theme.Muted;
    }

    private void PasteClientId()
    {
        var text = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
        if (text.Length == 0)
            return;
        _clientIdActual = text;
        _fields["client_id"].Text = text;
        _fields["client_id"].ForeColor = Theme.Text;
    }

    private void SaveSettings()
    {
        if (_busy || _modsRunning)
        {
            ShowError(new LauncherException("Zamknij grę lub poczekaj na koniec pobierania."));
            return;
        }
        if (!int.TryParse(_fields["width"].Text.Trim(), out var width) ||
            !int.TryParse(_fields["height"].Text.Trim(), out var height) ||
            Math.Min(width, height) < 200)
        {
            ShowError(new LauncherException(
                "Rozdzielczość musi być liczbą całkowitą, co najmniej 200."));
            return;
        }
        var gameDir = _fields["game_dir"].Text.Trim();
        if (gameDir.Length == 0 || !Path.IsPathFullyQualified(gameDir))
        {
            ShowError(new LauncherException("Podaj pełną ścieżkę do folderu gry."));
            return;
        }
        try
        {
            Directory.CreateDirectory(gameDir);
            Game.JvmArguments(new AppConfig
            {
                RamGb = _config.RamGb,
                JvmPreset = _config.JvmPreset,
                ExtraJvm = _fields["extra_jvm"].Text
            });
        }
        catch (Exception error)
        {
            ShowError(error);
            return;
        }
        _config.GameDir = gameDir;
        _config.JavaPath = _fields["java_path"].Text.Trim();
        _config.ExtraJvm = _fields["extra_jvm"].Text;
        _config.Width = width;
        _config.Height = height;
        _config.MinimizeOnPlay = _minimize.Checked;
        _config.ClientId = _clientIdActual.Trim();
        _config.Save();
        Debug.WriteLine("Ustawienia zapisane: " + AppConfig.DataFolder);
        MessageBox.Show(this, "Ustawienia zapisane.", "Vex Client", MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }
}
