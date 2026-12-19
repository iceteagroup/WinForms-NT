// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The balloon tip of a <see cref="NotifyIcon"/>: a managed toast in the bottom right corner of the primary screen's
///  working area (where Windows 10/11 shows notifications). It does not take the activation; a click on it raises
///  <see cref="BalloonClicked"/>, the close glyph or the timeout raise <see cref="BalloonClosed"/>.
/// </summary>
internal sealed class NTBalloonToast : Form
{
    private const int ToastWidth = 364;
    private const int Margin_ = 16;
    private const int IconSize = 20;
    private const int CloseSize = 16;
    private const int MinimumTimeout = 5000;
    private const int MaximumTimeout = 30000;

    private readonly string _title;
    private readonly string _text;
    private readonly ToolTipIcon _icon;
    private readonly Timer _timer;
    private bool _closeHot;
    private bool _closedRaised;

    internal NTBalloonToast(string title, string text, ToolTipIcon icon, int timeout)
    {
        _title = title;
        _text = text;
        _icon = icon;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        ControlBox = false;
        Text = title;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);

        // Windows clamps the timeout of balloon tips between 10 and 30 seconds (and Windows 10+ uses the
        // accessibility setting); WinForms-NT keeps at least 5 s so that the tip can be read.
        _timer = new Timer { Interval = Math.Clamp(timeout, MinimumTimeout, MaximumTimeout) };
        _timer.Tick += (s, e) => Close();
    }

    internal event EventHandler? BalloonClicked;

    internal event EventHandler? BalloonClosed;

    protected override bool ShowWithoutActivation => true;

    private Font TitleFont => new(Font, FontStyle.Bold);

    private Rectangle CloseBounds => new(ClientSize.Width - Margin_ - CloseSize + 4, 10, CloseSize, CloseSize);

    private int TextLeft => Margin_ + (_icon != ToolTipIcon.None ? IconSize + 10 : 0);

    internal void ShowToast()
    {
        int textWidth = ToastWidth - TextLeft - Margin_ - CloseSize;
        int height = Margin_;
        if (_title.Length > 0)
        {
            using Font titleFont = TitleFont;
            height += TextRenderer.MeasureText(_title, titleFont, new Size(textWidth, 0), TextFormatFlags.WordBreak).Height + 4;
        }

        height += TextRenderer.MeasureText(_text, Font, new Size(textWidth, 0), TextFormatFlags.WordBreak).Height + Margin_;
        height = Math.Max(height, Margin_ * 2 + IconSize);

        Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
        int width = Math.Min(ToastWidth, area.Width - 2 * 12);
        Bounds = new Rectangle(area.Right - width - 12, area.Bottom - height - 12, width, height);
        Show();
        _timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle client = ClientRectangle;
        using (SolidBrush back = new(NTTheme.Get(KnownColor.Window)))
        {
            g.FillRectangle(back, client);
        }

        using (Pen border = new(NTTheme.Get(KnownColor.ControlDark)))
        {
            g.DrawRectangle(border, client.X, client.Y, client.Width - 1, client.Height - 1);
        }

        if (_icon != ToolTipIcon.None)
        {
            ToolTip.NTToolTipWindow.DrawIcon(g, new Rectangle(Margin_, Margin_, IconSize, IconSize), _icon);
        }

        int left = TextLeft;
        int width = client.Width - left - Margin_ - CloseSize;
        int y = Margin_;
        Color fore = NTTheme.Get(KnownColor.WindowText);
        if (_title.Length > 0)
        {
            using Font titleFont = TitleFont;
            Size size = TextRenderer.MeasureText(g, _title, titleFont, new Size(width, 0), TextFormatFlags.WordBreak);
            TextRenderer.DrawText(g, _title, titleFont, new Rectangle(left, y, width, size.Height), fore, TextFormatFlags.WordBreak);
            y += size.Height + 4;
        }

        TextRenderer.DrawText(g, _text, Font, new Rectangle(left, y, width, client.Height - y - Margin_ / 2), NTTheme.Get(KnownColor.GrayText), TextFormatFlags.WordBreak);

        // The close glyph.
        Rectangle close = CloseBounds;
        if (_closeHot)
        {
            using SolidBrush hot = new(NTTheme.Get(KnownColor.ControlLight));
            g.FillRectangle(hot, close);
        }

        using Pen glyph = new(fore);
        g.DrawLine(glyph, close.X + 4, close.Y + 4, close.Right - 5, close.Bottom - 5);
        g.DrawLine(glyph, close.Right - 5, close.Y + 4, close.X + 4, close.Bottom - 5);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool hot = CloseBounds.Contains(e.Location);
        if (hot != _closeHot)
        {
            _closeHot = hot;
            Invalidate(CloseBounds);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_closeHot)
        {
            _closeHot = false;
            Invalidate(CloseBounds);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (CloseBounds.Contains(e.Location))
        {
            Close();
        }
        else
        {
            BalloonClicked?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        base.OnFormClosed(e);
        if (!_closedRaised)
        {
            _closedRaised = true;
            BalloonClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
    }
}
