namespace VexClient;

/// <summary>Okno startowe: sprawdza pliki, środowisko i konto, a potem otwiera okno główne.</summary>
internal sealed class LoadingForm : Form
{
    private readonly Label _title;
    private readonly Label _status;
    private readonly ProgressBar _bar;
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 150 };
    private readonly List<(string Title, string Action, Func<Task> Handler, bool Close)> _steps;
    private int _index;

    public LoadingForm(List<(string Title, string Action, Func<Task> Handler, bool Close)> steps)
    {
        _steps = steps;
        Text = "Vex Client";
        Theme.StyleForm(this);
        ClientSize = new Size(520, 210);
        StartPosition = FormStartPosition.CenterScreen;
        ControlBox = false;
        Icon = Theme.BuildIcon();

        _title = Theme.Label("Vex Client", Theme.Title);
        _title.Location = new Point(32, 30);
        Controls.Add(_title);

        _status = Theme.Label("Przygotowywanie…", Theme.Body, Theme.Muted, 456);
        _status.Location = new Point(32, 82);
        Controls.Add(_status);

        _bar = new ProgressBar
        {
            Location = new Point(32, 116),
            Size = new Size(456, 6),
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 22
        };
        Controls.Add(_bar);

        _clock.Tick += async (_, _) =>
        {
            _clock.Stop();
            await RunStepAsync();
        };
        Load += (_, _) => _clock.Start();
    }

    public void SetStatus(string text)
    {
        if (IsDisposed)
            return;
        if (InvokeRequired)
        {
            BeginInvoke(() => SetStatus(text));
            return;
        }
        _status.Text = text;
    }

    private async Task RunStepAsync()
    {
        if (_index >= _steps.Count)
            return;
        var step = _steps[_index++];
        SetStatus(step.Action);
        try
        {
            await Task.Run(step.Handler);
        }
        catch (Exception error)
        {
            SetStatus("Nie udało się: " + error.Message);
        }

        if (_index < _steps.Count)
        {
            _ = RunStepAsync();
            return;
        }

        _bar.Style = ProgressBarStyle.Continuous;
        _bar.Value = 100;
        Hide();
        var main = MainForm.Create();
        main.FormClosed += (_, _) => Close();
        main.Show();
        main.Activate();
    }
}

internal sealed class ContextServices
{
    public required Account Account { get; init; }
    public CancellationTokenSource Cancellation { get; } = new();
}
