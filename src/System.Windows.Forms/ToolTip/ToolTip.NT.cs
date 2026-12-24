// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// The managed replacement of the comctl32 tooltip control: mouse tracking (the window manager reports the control
// under the mouse, see the NTOn* hooks called by NTTopLevelWindow), the initial/reshow/autopop delays, and the tip
// window (a Tooltip popup drawn with the TOOLTIP parts of the theme).
public partial class ToolTip
{
    private const int StemHeight = 12;
    private const int StemOffset = 16;
    private const int CursorOffsetY = 20;

    private static readonly HashSet<ToolTip> s_toolTips = [];
    private static Control? s_hotControl;
    private static long s_navigationKeyTicks = long.MinValue / 2;

    private NTToolTipWindow? _window;
    private Control? _currentTool;
    private IWin32Window? _currentWindow;
    private string? _currentText;
    private bool _currentIsAuto;
    private NTTipPlacement _placement;
    private Point _placementPoint;
    private NTTimer? _initialTimer;
    private NTTimer? _autoPopTimer;
    private Control? _pendingTool;
    private Control? _suppressedTool;
    private long _lastAutoHideTicks = long.MinValue / 2;

    internal enum NTTipPlacement
    {
        /// <summary>Below the mouse cursor (mouse tips).</summary>
        Cursor,

        /// <summary>At a screen point (Show with a location, keyboard tips): top-left corner, or stem tip for balloons.</summary>
        Point,
    }

    /// <summary>The tip window, when created (for tests and diagnostics).</summary>
    internal Control? NTTipWindow => _window;

    /// <summary>The tool whose tip is shown, if any.</summary>
    internal Control? NTCurrentTool => _window is { Visible: true } ? _currentTool : null;

    /// <summary>Whether a key that moves the focus (Tab, arrows, Alt, F10, Escape) was just pressed.</summary>
    internal static bool NTIsNavigationKeyDown => Environment.TickCount64 - s_navigationKeyTicks < 500;

    // ---------------------------------------------------------------------------------------------------------------
    // Hooks called by the window manager
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The mouse moved in <paramref name="window"/>: the control under it (enabled or not) is the hot tool.</summary>
    internal static void NTOnMouseMove(NTTopLevelWindow window, Point surfaceLocation)
    {
        if (s_toolTips.Count == 0 || window.Root is NTToolTipWindow)
        {
            return;
        }

        SetHotControl(window.HitTest(surfaceLocation, out _));
    }

    internal static void NTOnMouseLeave(NTTopLevelWindow window)
    {
        if (s_hotControl is null || s_hotControl.IsDisposed || s_hotControl.NTTopLevel == window || s_hotControl.NTTopLevel is null)
        {
            SetHotControl(null);
        }
    }

    /// <summary>A mouse button went down: mouse tips are hidden and not shown again until the mouse leaves the tool.</summary>
    internal static void NTOnMouseDown()
    {
        foreach (ToolTip toolTip in s_toolTips.ToArray())
        {
            toolTip.NTSuppressAutoTip();
        }
    }

    /// <summary>A key went down: mouse tips are hidden.</summary>
    internal static void NTOnKeyDown(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) is Keys.Tab or Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Menu or Keys.F10 or Keys.Escape
            || (keyData & Keys.Alt) != 0)
        {
            s_navigationKeyTicks = Environment.TickCount64;
        }

        foreach (ToolTip toolTip in s_toolTips.ToArray())
        {
            toolTip.NTSuppressAutoTip();
        }
    }

    private static void SetHotControl(Control? control)
    {
        if (control is not null && (control.IsDisposed || !control.IsHandleCreated))
        {
            control = null;
        }

        if (s_hotControl == control)
        {
            return;
        }

        Control? old = s_hotControl;
        s_hotControl = control;
        foreach (ToolTip toolTip in s_toolTips.ToArray())
        {
            toolTip.NTOnHotControlChanged(old, control);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Mouse tips
    // ---------------------------------------------------------------------------------------------------------------

    private void NTOnHotControlChanged(Control? old, Control? hot)
    {
        if (old is not null)
        {
            if (_pendingTool == old)
            {
                _pendingTool = null;
                _initialTimer?.Stop();
            }

            if (_suppressedTool == old)
            {
                _suppressedTool = null;
            }

            if (_currentIsAuto && _currentTool == old && _window?.Visible == true)
            {
                NTHideTip();
                _lastAutoHideTicks = Environment.TickCount64;
            }
        }

        if (hot is null || !_active || DesignMode || !_tools.TryGetValue(hot, out TipInfo? tipInfo)
            || (tipInfo.TipType & TipInfo.Type.Auto) == 0 || string.IsNullOrEmpty(tipInfo.Caption) || !NTCanShowFor(hot))
        {
            return;
        }

        // comctl32: moving from one tool to another while tips are showing uses the (shorter) reshow delay.
        bool reshow = _window?.Visible == true || Environment.TickCount64 - _lastAutoHideTicks < Math.Max(InitialDelay, 100);
        int delay = reshow ? ReshowDelay : InitialDelay;
        _pendingTool = hot;
        if (delay <= 0)
        {
            NTOnInitialTimer();
            return;
        }

        _initialTimer ??= new NTTimer(NTOnInitialTimer);
        _initialTimer.Stop();
        _initialTimer.Interval = delay;
        _initialTimer.Start();
    }

    private bool NTCanShowFor(Control tool)
    {
        if (!tool.NTShowsToolTipAt(Cursor.Position))
        {
            return false;
        }

        NTTopLevelWindow? window = tool.NTTopLevel;
        return window is not null && (_showAlways || window.IsActive || !window.Root.NTCanActivate);
    }

    private void NTOnInitialTimer()
    {
        _initialTimer?.Stop();
        Control? tool = _pendingTool;
        _pendingTool = null;
        if (tool is null || tool != s_hotControl || tool == _suppressedTool || tool.IsDisposed || !_active
            || !_tools.TryGetValue(tool, out TipInfo? tipInfo))
        {
            return;
        }

        NTShowTip(tool, tool, tipInfo, NTTipPlacement.Cursor, Point.Empty, auto: true);
    }

    private void NTOnAutoPopTimer()
    {
        _autoPopTimer?.Stop();
        NTSuppressAutoTip();
    }

    /// <summary>Hides the mouse tip and keeps it hidden until the mouse leaves the tool.</summary>
    private void NTSuppressAutoTip()
    {
        if (_pendingTool is not null)
        {
            _suppressedTool = _pendingTool;
            _pendingTool = null;
            _initialTimer?.Stop();
        }

        if (_currentIsAuto && _window?.Visible == true)
        {
            _suppressedTool = _currentTool;
            NTHideTip();
            _lastAutoHideTicks = long.MinValue / 2;
        }
    }

    private void NTHideAutoTip()
    {
        _pendingTool = null;
        _initialTimer?.Stop();
        if (_currentIsAuto)
        {
            NTHideTip();
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Showing and hiding the tip window
    // ---------------------------------------------------------------------------------------------------------------

    private void CreateHandle()
    {
        if (!GetHandleCreated())
        {
            _window = new NTToolTipWindow(this);
        }
    }

    internal void DestroyHandle()
    {
        NTToolTipWindow? window = _window;
        _window = null;
        if (window is not null && !window.IsDisposed)
        {
            window.NTHidePopup();
            window.Dispose();
        }
    }

    /// <summary>Shows the tip of <paramref name="tool"/> (TTM_TRACKACTIVATE / TTN_SHOW).</summary>
    private void NTShowTip(Control tool, IWin32Window window, TipInfo tipInfo, NTTipPlacement placement, Point point, bool auto = false)
    {
        string? text = tipInfo.Caption;
        if (string.IsNullOrEmpty(text) || tool.IsDisposed || _isDisposing)
        {
            return;
        }

        CreateHandle();
        NTToolTipWindow tip = _window!;

        _currentTool = tool;
        _currentWindow = window;
        _currentText = text;
        _currentIsAuto = auto;
        _placement = placement;
        _placementPoint = placement == NTTipPlacement.Cursor ? Cursor.Position : point;

        NTUpdateTipLayout(raisePopup: true);

        if (auto && !IsPersistent && tip.Visible)
        {
            _autoPopTimer ??= new NTTimer(NTOnAutoPopTimer);
            _autoPopTimer.Stop();
            _autoPopTimer.Interval = Math.Max(1, AutoPopDelay);
            _autoPopTimer.Start();
        }
    }

    /// <summary>Measures, places and shows (or refreshes) the current tip.</summary>
    private void NTUpdateTipLayout(bool raisePopup = false)
    {
        if (_window is not { } tip || _currentTool is not { } tool || (!raisePopup && !tip.Visible))
        {
            return;
        }

        string text = _currentText ?? string.Empty;
        tip.Configure(text, _toolTipTitle, _toolTipIcon, _isBalloon, _stripAmpersands);

        // TTF_RTLREADING: the tool's top-level window reads right to left (as upstream, unless the tool is mirrored).
        tip.RightToLeftReading = tool.TopLevelControl?.RightToLeft == RightToLeft.Yes && !tool.IsMirrored;
        Size size = tip.Measure();

        if (raisePopup)
        {
            PopupEventArgs e = new(_currentWindow, tool, _isBalloon, size);
            OnPopup(e);
            if (e.Cancel)
            {
                NTHideTip();
                return;
            }

            size = e.ToolTipSize;
        }

        Rectangle bounds = NTPlaceTip(size, out bool stemOnTop);
        if (tip.StemOnTop != stemOnTop)
        {
            // The stem moved to the other side: lay the content out again.
            tip.StemOnTop = stemOnTop;
            tip.Measure();
        }

        tip.StemX = _isBalloon ? Math.Clamp(_placementPoint.X - bounds.X, 8, Math.Max(8, bounds.Width - 8)) : 0;
        tip.UpdateShape(bounds.Size);

        Control owner = tool.TopLevelControlInternal ?? tool;
        tip.NTThemeSource = tool;
        tip.NTShowPopup(owner, bounds, new NTPopupOptions { Kind = PlatformWindowKind.Tooltip, AutoClose = false });
        tip.Invalidate();
    }

    /// <summary>The screen bounds of the tip window (TTN_SHOW/WM_WINDOWPOSCHANGING placement rules).</summary>
    private Rectangle NTPlaceTip(Size size, out bool stemOnTop)
    {
        Point p = _placementPoint;
        Rectangle area = Screen.FromPoint(p).WorkingArea;
        stemOnTop = true;
        Rectangle bounds;
        if (_isBalloon)
        {
            // The stem tip is at the point; the bubble goes below it, or above when there is no room.
            bounds = new Rectangle(p.X - StemOffset, p.Y, size.Width, size.Height);
            if (bounds.Bottom > area.Bottom)
            {
                bounds.Y = p.Y - size.Height;
                stemOnTop = false;
            }
        }
        else if (_placement == NTTipPlacement.Cursor)
        {
            bounds = new Rectangle(p.X, p.Y + CursorOffsetY, size.Width, size.Height);
            if (bounds.Bottom > area.Bottom)
            {
                bounds.Y = p.Y - size.Height;
            }
        }
        else
        {
            bounds = new Rectangle(p, size);
        }

        return NTPopupManager.FitToScreen(bounds, area);
    }

    /// <summary>Hides the tip window (TTN_POP).</summary>
    private void NTHideTip()
    {
        _autoPopTimer?.Stop();
        Control? tool = _currentTool;
        bool wasVisible = _window?.Visible == true;
        if (_window is { IsDisposed: false } window)
        {
            window.NTHidePopup();
        }

        _currentTool = null;
        _currentWindow = null;
        _currentIsAuto = false;
        if (wasVisible && tool is not null && _tools.TryGetValue(tool, out TipInfo? tipInfo))
        {
            NTOnTipPopped(tool, tipInfo);
        }
    }

    private void NTPaintTip(PaintEventArgs e, NTToolTipWindow tip)
    {
        if (OwnerDraw && !_isBalloon && _currentWindow is not null)
        {
            OnDraw(new DrawToolTipEventArgs(
                e.Graphics,
                _currentWindow,
                _currentTool,
                tip.ClientRectangle,
                _currentText,
                _backColor,
                _foreColor,
                tip.Font));
            return;
        }

        tip.PaintThemed(e.Graphics, _backColor, _foreColor);
    }

    /// <summary>
    ///  The tip window: a parentless control shown as a <see cref="PlatformWindowKind.Tooltip"/> popup. It paints
    ///  the TOOLTIP parts of the theme (standard: TTP_STANDARD/TTP_STANDARDTITLE; balloon: TTP_BALLOON with a stem).
    /// </summary>
    internal sealed class NTToolTipWindow : Control
    {
        private const string ThemeClass = "TOOLTIP";
        private const int IconSize = 16;
        private readonly ToolTip _owner;
        private string _text = string.Empty;
        private string _title = string.Empty;
        private ToolTipIcon _icon;
        private bool _balloon;
        private bool _stripAmpersands;
        private Rectangle _titleBounds;
        private Rectangle _iconBounds;
        private Rectangle _textBounds;

        internal NTToolTipWindow(ToolTip owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable, false);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            Visible = false;
            Font = SystemFonts.StatusFont ?? DefaultFont;
        }

        internal bool StemOnTop { get; set; } = true;

        internal int StemX { get; set; }

        internal bool IsBalloon => _balloon;

        internal string TipText => _text;

        internal override bool NTCanActivate => false;

        /// <summary>TTF_RTLREADING: the text reads right to left and is right-aligned.</summary>
        internal bool RightToLeftReading { get; set; }

        private TextFormatFlags TextFlags => TextFormatFlags.WordBreak | TextFormatFlags.NoPadding
            | (_stripAmpersands ? TextFormatFlags.HidePrefix : TextFormatFlags.NoPrefix)
            | (RightToLeftReading ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : 0);

        internal void Configure(string text, string title, ToolTipIcon icon, bool balloon, bool stripAmpersands)
        {
            _text = text;
            _title = title;
            _icon = icon;
            _balloon = balloon;
            _stripAmpersands = stripAmpersands;
        }

        private bool HasTitle => _title.Length > 0 || _icon != ToolTipIcon.None;

        /// <summary>Lays the content out and returns the window size (including the balloon stem).</summary>
        internal Size Measure()
        {
            Padding margins = NTVisualStyles.GetMargins(ThemeClass, _balloon ? 3 : 1, 1, VisualStyles.MarginProperty.ContentMargins) ?? new Padding(5, 2, 5, 3);
            int maxWidth = Math.Max(100, Screen.FromPoint(Cursor.Position).WorkingArea.Width - margins.Horizontal - (_balloon ? 2 * BalloonOffsetX : 0));
            using Graphics g = CreateGraphicsInternal();
            Size text = TextRenderer.MeasureText(g, _text, Font, new Size(maxWidth, int.MaxValue), TextFlags);
            int top = margins.Top + (_balloon && StemOnTop ? StemHeight : 0);
            int width = text.Width;
            int y = top;
            if (HasTitle)
            {
                using Font titleFont = new(Font, FontStyle.Bold);
                Size title = _title.Length > 0 ? TextRenderer.MeasureText(g, _title, titleFont, new Size(maxWidth, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding) : Size.Empty;
                int iconWidth = _icon != ToolTipIcon.None ? IconSize + 6 : 0;
                int rowHeight = Math.Max(_icon != ToolTipIcon.None ? IconSize : 0, title.Height);
                _iconBounds = _icon != ToolTipIcon.None ? new Rectangle(margins.Left, y + (rowHeight - IconSize) / 2, IconSize, IconSize) : Rectangle.Empty;
                _titleBounds = new Rectangle(margins.Left + iconWidth, y + (rowHeight - title.Height) / 2, title.Width, title.Height);
                width = Math.Max(width, iconWidth + title.Width);
                y += rowHeight + 6;
            }
            else
            {
                _iconBounds = _titleBounds = Rectangle.Empty;
            }

            _textBounds = new Rectangle(margins.Left, y, text.Width, text.Height);
            int height = y + text.Height + margins.Bottom + (_balloon && !StemOnTop ? StemHeight : 0);
            return new Size(width + margins.Horizontal, height);
        }

        protected override void OnPaint(PaintEventArgs e) => _owner.NTPaintTip(e, this);

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
        }

        internal void PaintThemed(Graphics g, Color backColor, Color foreColor)
        {
            NTThemeDefinition theme = NTTheme.Current;
            bool customBack = backColor != SystemColors.Info;
            bool customFore = foreColor != SystemColors.InfoText;
            Rectangle bounds = ClientRectangle;
            Color textColor = customFore ? NTTheme.Resolve(foreColor) : NTVisualStyles.GetTextColor(ThemeClass, _balloon ? 3 : 1, 1, disabled: false);

            if (_balloon)
            {
                NTPartStyle style = theme.GetPart(ThemeClass, 3, 1);
                using GraphicsPath path = BalloonPath(bounds, style.Radius ?? 5);
                SmoothingMode smoothing = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush fill = new(customBack ? NTTheme.Resolve(backColor) : theme.ParseColor(style.Fill) ?? Color.White))
                {
                    g.FillPath(fill, path);
                }

                if (theme.ParseColor(style.Border) is { } border)
                {
                    using Pen pen = new(border);
                    using GraphicsPath outline = BalloonPath(new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1), style.Radius ?? 5);
                    g.DrawPath(pen, outline);
                }

                g.SmoothingMode = smoothing;
            }
            else
            {
                if (customBack)
                {
                    using SolidBrush fill = new(NTTheme.Resolve(backColor));
                    g.FillRectangle(fill, bounds);
                    NTPartStyle style = theme.GetPart(ThemeClass, 1, 1);
                    using Pen pen = new(theme.ParseColor(style.Border) ?? Color.Gray);
                    g.DrawRectangle(pen, 0, 0, bounds.Width - 1, bounds.Height - 1);
                }
                else
                {
                    NTVisualStyles.DrawBackground(g, ThemeClass, 1, 1, bounds);
                }
            }

            if (_icon != ToolTipIcon.None)
            {
                DrawIcon(g, _iconBounds, _icon);
            }

            if (_title.Length > 0)
            {
                using Font titleFont = new(Font, FontStyle.Bold);
                TextRenderer.DrawText(g, _title, titleFont, _titleBounds, textColor, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }

            TextRenderer.DrawText(g, _text, Font, _textBounds, textColor, TextFlags);
        }

        /// <summary>Balloons are not rectangular: their window has a region (and a transparent surface).</summary>
        internal void UpdateShape(Size size)
        {
            if (!_balloon)
            {
                Region = null;
                return;
            }

            NTPartStyle style = NTTheme.Current.GetPart(ThemeClass, 3, 1);
            using GraphicsPath path = BalloonPath(new Rectangle(Point.Empty, size), style.Radius ?? 5);
            Region = new Region(path);
        }

        private GraphicsPath BalloonPath(Rectangle r, int radius)
        {
            Rectangle body = StemOnTop
                ? new Rectangle(r.X, r.Y + StemHeight, r.Width, r.Height - StemHeight)
                : new Rectangle(r.X, r.Y, r.Width, r.Height - StemHeight);
            int d = Math.Min(radius * 2, Math.Min(body.Width, body.Height));
            int stemX = Math.Clamp(StemX, body.X + d / 2 + 1, body.Right - d / 2 - StemHeight - 1);
            GraphicsPath path = new();
            path.StartFigure();
            if (StemOnTop)
            {
                // Top edge with the stem: a right triangle whose tip is above its left side, like comctl32.
                AddCorner(body.X, body.Y, 180);
                path.AddLine(stemX, body.Y, stemX, r.Y);
                path.AddLine(stemX, r.Y, stemX + StemHeight, body.Y);
                AddCorner(body.Right - d, body.Y, 270);
                AddCorner(body.Right - d, body.Bottom - d, 0);
                AddCorner(body.X, body.Bottom - d, 90);
            }
            else
            {
                AddCorner(body.X, body.Y, 180);
                AddCorner(body.Right - d, body.Y, 270);
                AddCorner(body.Right - d, body.Bottom - d, 0);
                path.AddLine(stemX + StemHeight, body.Bottom, stemX, r.Bottom);
                path.AddLine(stemX, r.Bottom, stemX, body.Bottom);
                AddCorner(body.X, body.Bottom - d, 90);
            }

            path.CloseFigure();
            return path;

            // A theme with square corners (classic) has a radius of 0, which AddArc refuses: the corner is a point.
            void AddCorner(int x, int y, int startAngle)
            {
                if (d > 0)
                {
                    path.AddArc(x, y, d, d, startAngle, 90);
                }
                else
                {
                    path.AddLine(x, y, x, y);
                }
            }
        }

        /// <summary>The standard tooltip icons (TTI_INFO, TTI_WARNING, TTI_ERROR), drawn from the theme palette.</summary>
        internal static void DrawIcon(Graphics g, Rectangle r, ToolTipIcon icon)
        {
            SmoothingMode smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string glyph;
            Color back;
            Color fore;
            switch (icon)
            {
                case ToolTipIcon.Warning:
                    back = NTTheme.Get("ToolTip.WarningIcon");
                    fore = NTTheme.Get("ToolTip.WarningIconGlyph");
                    using (SolidBrush brush = new(back))
                    {
                        g.FillPolygon(brush, new PointF[] { new(r.X + r.Width / 2f, r.Y), new(r.Right, r.Bottom - 1), new(r.X, r.Bottom - 1) });
                    }

                    glyph = "!";
                    break;
                case ToolTipIcon.Error:
                    back = NTTheme.Get("ToolTip.ErrorIcon");
                    fore = NTTheme.Get("ToolTip.IconGlyph");
                    using (SolidBrush brush = new(back))
                    {
                        g.FillEllipse(brush, r);
                    }

                    glyph = string.Empty;
                    using (Pen pen = new(fore, 1.6f))
                    {
                        g.DrawLine(pen, r.X + 5, r.Y + 5, r.Right - 5, r.Bottom - 5);
                        g.DrawLine(pen, r.Right - 5, r.Y + 5, r.X + 5, r.Bottom - 5);
                    }

                    break;
                default:
                    back = NTTheme.Get("ToolTip.InfoIcon");
                    fore = NTTheme.Get("ToolTip.IconGlyph");
                    using (SolidBrush brush = new(back))
                    {
                        g.FillEllipse(brush, r);
                    }

                    glyph = "i";
                    break;
            }

            if (glyph.Length > 0)
            {
                using Font font = new("Segoe UI", 8f, FontStyle.Bold);
                TextRenderer.DrawText(g, glyph, font, new Rectangle(r.X, r.Y + (icon == ToolTipIcon.Warning ? 2 : 0), r.Width, r.Height), fore,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }

            g.SmoothingMode = smoothing;
        }
    }
}
