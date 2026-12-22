using System.Drawing.Drawing2D;

namespace BibleStudy.Setup;

/// <summary>
/// The small window while the program updates itself with the whole installer: the program is closed meanwhile, and without it nobody would know why.
/// The same as the window of the quick update (UpdateWindow.cs in the program), with the same file as the link between the two: made here when
/// the window is on the screen, deleted by the new version when its own window is up.
/// </summary>
sealed class NoticeForm : Form
{
    static string Signal => Path.Combine(Path.GetTempPath(), "BibleStudy-update-notice-" + Environment.UserName);

    readonly Options _o;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    readonly DateTime _started = DateTime.UtcNow;
    readonly Bitmap? _logo;
    DateTime? _installed;
    bool _signalled;

    public bool Failed { get; private set; }

    public NoticeForm(Options o)
    {
        _o = o;
        Text = Tr.T("noticeTitle"); FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(27, 31, 42); DoubleBuffered = true; Opacity = 0.9;
        ClientSize = new Size(S(380), S(132));
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        using (var round = Round(new Rectangle(Point.Empty, ClientSize), S(18))) Region = new Region(round);
        try { using var icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); _logo = icon?.ToBitmap(); } catch (Exception ex) when (ex is IOException or ArgumentException) { }
        _timer.Tick += (_, _) => { Invalidate(LineArea); if (Over()) { _timer.Stop(); Close(); } };
    }

    protected override bool ShowWithoutActivation => true;

    int S(int v) => (int)Math.Round(v * DeviceDpi / 96.0);
    Rectangle LineArea => new(S(20), ClientSize.Height - S(24), ClientSize.Width - S(40), S(4));

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try { File.WriteAllText(Signal, Environment.ProcessId.ToString()); _signalled = true; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _timer.Start();
        try
        {
            await Task.Run(() => Installer.Run(_o, _ => { }));
            _installed = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            Failed = true; _timer.Stop();
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "BibleStudy-Setup-error.txt"), ex.ToString()); File.Delete(Signal); } catch (Exception io) when (io is IOException or UnauthorizedAccessException) { }
            Hide();
            MessageBox.Show(Tr.T("error") + ex.Message, "BibleStudy", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Close();
        }
    }

    /// <summary>The new version has its window up (it deleted the file), or it did not say so for a long time.</summary>
    bool Over() => _installed is { } at && ((_signalled && !File.Exists(Signal)) || DateTime.UtcNow - at > TimeSpan.FromSeconds(40));

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        try { File.Delete(Signal); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        base.OnFormClosed(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (_logo is not null) g.DrawImage(_logo, new Rectangle(S(20), S(20), S(44), S(44)));
        using var titleFont = new Font("Segoe UI Semibold", 12f); using var textFont = new Font("Segoe UI", 9.5f);
        var left = S(80); var width = ClientSize.Width - left - S(18);
        TextRenderer.DrawText(g, Tr.T("noticeTitle"), titleFont, new Rectangle(left, S(16), width, S(26)), Color.White, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Tr.T("noticeText"), textFont, new Rectangle(left, S(43), width, S(60)), Color.FromArgb(196, 204, 222), TextFormatFlags.Left | TextFormatFlags.WordBreak);

        // the light that runs along the line
        var line = LineArea; var spot = S(100);
        var t = (DateTime.UtcNow - _started).TotalSeconds % 1.9 / 1.9;
        var x = (int)(line.X - spot + (line.Width + spot) * (0.5 - 0.5 * Math.Cos(Math.PI * t)));
        using var track = Round(line, line.Height); using var ground = new SolidBrush(Color.FromArgb(60, 68, 88)); using var light = new SolidBrush(Color.FromArgb(125, 178, 242));
        g.FillPath(ground, track);
        g.SetClip(track); g.FillRectangle(light, x, line.Y, spot, line.Height); g.ResetClip();
    }

    static GraphicsPath Round(Rectangle r, int d)
    {
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
