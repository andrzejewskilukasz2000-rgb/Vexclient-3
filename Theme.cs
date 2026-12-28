using System.Drawing;
using System.Drawing.Drawing2D;

namespace VexClient;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(11, 12, 16);
    public static readonly Color Panel = Color.FromArgb(20, 22, 28);
    public static readonly Color Card = Color.FromArgb(28, 31, 39);
    public static readonly Color Accent = Color.FromArgb(124, 92, 255);
    public static readonly Color AccentHover = Color.FromArgb(104, 72, 238);
    public static readonly Color Muted = Color.FromArgb(154, 160, 174);
    public static readonly Color Text = Color.White;
    public static readonly Font Title = new("Segoe UI", 18F, FontStyle.Bold);
    public static readonly Font Heading = new("Segoe UI", 11F, FontStyle.Bold);
    public static readonly Font Body = new("Segoe UI", 9.75F);
    public static readonly Font Small = new("Segoe UI", 8.5F);
    public static readonly Font Play = new("Segoe UI", 15F, FontStyle.Bold);

    public static void StyleForm(Form form)
    {
        form.BackColor = Background;
        form.ForeColor = Text;
        form.Font = Body;
        form.FormBorderStyle = FormBorderStyle.Sizable;
        form.MaximizeBox = true;
        form.MinimumSize = new Size(900, 620);
    }

    public static Label Label(string text, Font? font = null, Color? color = null, int width = 0)
    {
        var label = new Label
        {
            Text = text,
            Font = font ?? Body,
            ForeColor = color ?? Text,
            AutoSize = width == 0,
            BackColor = Color.Transparent
        };
        if (width > 0)
        {
            label.AutoSize = false;
            label.Width = width;
            label.Height = (int)Math.Ceiling(font?.GetHeight() ?? Body.GetHeight()) + 4;
        }
        return label;
    }

    public static Button Button(string text, Action action, bool primary = true)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Card,
            ForeColor = Text,
            Font = Body,
            Height = 34,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Color.FromArgb(42, 46, 57);
        button.Click += (_, _) => action();
        return button;
    }

    public static Panel CardPanel(int height)
    {
        var panel = new Panel { BackColor = Panel, Height = height, Dock = DockStyle.Top };
        panel.Paint += (_, e) => RoundedBorder(e.Graphics, panel.ClientRectangle, 10);
        return panel;
    }

    public static void RoundedBorder(Graphics graphics, Rectangle bounds, int radius)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        var box = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        path.AddArc(box.X, box.Y, radius, radius, 180, 90);
        path.AddArc(box.Right - radius, box.Y, radius, radius, 270, 90);
        path.AddArc(box.Right - radius, box.Bottom - radius, radius, radius, 0, 90);
        path.AddArc(box.X, box.Bottom - radius, radius, radius, 90, 90);
        path.CloseFigure();
        using var pen = new Pen(Color.FromArgb(38, 42, 52));
        graphics.DrawPath(pen, path);
    }

    /// <summary>Rysuje ikonę okna dokładnie taką samą jak ta wstawiana do pliku .exe.</summary>
    public static Icon BuildIcon()
    {
        using var bitmap = new Bitmap(256, 256);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var background = new SolidBrush(Color.FromArgb(20, 22, 28));
            using var path = new GraphicsPath();
            path.AddArc(8, 8, 56, 56, 180, 90);
            path.AddArc(192, 8, 56, 56, 270, 90);
            path.AddArc(192, 192, 56, 56, 0, 90);
            path.AddArc(8, 192, 56, 56, 90, 90);
            path.CloseFigure();
            graphics.FillPath(background, path);
            using var accent = new SolidBrush(Accent);
            graphics.FillPolygon(accent, new[]
            {
                new Point(52, 68), new Point(94, 68), new Point(128, 150),
                new Point(162, 68), new Point(204, 68), new Point(146, 196), new Point(110, 196)
            });
        }
        var handle = bitmap.GetHicon();
        if (handle == IntPtr.Zero)
            return SystemIcons.Application;
        using var temporary = Icon.FromHandle(handle);
        return (Icon)temporary.Clone();
    }
}
