// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.PropertyGridInternal;

/// <summary>
///  The in-place tooltip of the property grid (truncated labels and values).
/// </summary>
/// <remarks>
///  <para>
///   NT: upstream wraps a native TOOLTIPS_CLASS window with TTF_TRANSPARENT | TTF_SUBCLASS tools for the grid view and
///   its edit box; the owners move it over the truncated text in TTN_SHOW. Here it is a managed tooltip popup
///   (<see cref="PlatformWindowKind.Tooltip"/>, never hit) with the same timing: it appears after the hover time
///   while the mouse rests on a tool, the owner places it (<see cref="Showing"/>, the TTN_SHOW notification) and it
///   hides when the mouse leaves or is pressed, or after the auto pop delay.
///  </para>
/// </remarks>
internal class GridToolTip : Control
{
    private const string ThemeClass = "TOOLTIP";
    private const int InitialDelay = 500;
    private const int AutoPopDelay = 5000;
    private const int MaximumToolTipLength = 1000;

    private readonly Control[] _controls;
    private string? _toolTipText;
    private NTTimer? _initialTimer;
    private NTTimer? _autoPopTimer;
    private Control? _hotControl;
    private Point _lastMouse = new(int.MinValue, int.MinValue);

    internal GridToolTip(Control[] controls)
    {
        _controls = controls;
        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Visible = false;
        Font = controls[0].Font;

        foreach (Control control in controls)
        {
            control.MouseMove += OnToolMouseMove;
            control.MouseLeave += OnToolMouseLeave;
            control.MouseDown += OnToolMouseDown;
            control.HandleDestroyed += OnToolMouseLeave;
        }
    }

    /// <summary>The tip is about to be shown for a tool (TTN_SHOW): the handler places it with <see cref="ShowOver"/>.</summary>
    internal Func<Control, bool>? Showing { get; set; }

    internal override bool NTCanActivate => false;

    public string? ToolTip
    {
        get => _toolTipText;
        set
        {
            if (value is not null && value.Length > MaximumToolTipLength)
            {
                // Let the user know the text was truncated by throwing on an ellipsis.
                value = string.Concat(value.AsSpan(0, MaximumToolTipLength), "...");
            }

            if (value == _toolTipText)
            {
                return;
            }

            _toolTipText = value;
            HideTip();

            // If we give the tooltip an empty string, it won't come back so we just force it hidden instead.
            if (!string.IsNullOrEmpty(value) && _hotControl is not null)
            {
                StartInitialTimer();
            }
        }
    }

    public void Reset() => HideTip();

    private void OnToolMouseMove(object? sender, MouseEventArgs e)
    {
        Control tool = (Control)sender!;
        Point screen = tool.PointToScreen(e.Location);
        if (tool == _hotControl && screen == _lastMouse)
        {
            return;
        }

        _hotControl = tool;
        _lastMouse = screen;
        if (!Visible && !string.IsNullOrEmpty(_toolTipText))
        {
            StartInitialTimer();
        }
    }

    private void OnToolMouseLeave(object? sender, EventArgs e)
    {
        if (sender == _hotControl)
        {
            _hotControl = null;
            HideTip();
        }
    }

    private void OnToolMouseDown(object? sender, MouseEventArgs e) => HideTip();

    private void StartInitialTimer()
    {
        _initialTimer ??= new NTTimer(OnInitialTimer);
        _initialTimer.Stop();
        _initialTimer.Interval = InitialDelay;
        _initialTimer.Start();
    }

    private void OnInitialTimer()
    {
        _initialTimer?.Stop();
        if (_hotControl is not { IsDisposed: false } tool || string.IsNullOrEmpty(_toolTipText) || !tool.Visible)
        {
            return;
        }

        if (Showing?.Invoke(tool) != true)
        {
            // Not placed by the owner: below the cursor, like a standard tooltip.
            Size size = MeasureTip();
            Point cursor = Cursor.Position;
            ShowAt(new Rectangle(new Point(cursor.X, cursor.Y + 20), size));
        }
    }

    private void OnAutoPopTimer() => HideTip();

    private Padding Margins
        => NTVisualStyles.GetMargins(ThemeClass, 1, 1, VisualStyles.MarginProperty.ContentMargins) ?? new Padding(5, 2, 5, 3);

    private static TextFormatFlags TextFlags => TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

    private Size MeasureTip()
    {
        Padding margins = Margins;
        int maxWidth = Math.Max(100, SystemInformation.VirtualScreen.Width - margins.Horizontal);
        Size text = TextRenderer.MeasureText(_toolTipText ?? string.Empty, Font, new Size(maxWidth, int.MaxValue), TextFlags);
        return new Size(text.Width + margins.Horizontal, text.Height + margins.Vertical);
    }

    /// <summary>
    ///  Shows the tip so that its text is drawn at the location of <paramref name="screenTextBounds"/>
    ///  (TTM_ADJUSTRECT), kept inside the virtual screen.
    /// </summary>
    internal void ShowOver(Rectangle screenTextBounds)
    {
        Padding margins = Margins;
        Size size = MeasureTip();
        Point location = new(screenTextBounds.X - margins.Left, screenTextBounds.Y - margins.Top);
        int overhang = location.X + size.Width - SystemInformation.VirtualScreen.Right;
        if (overhang > 0)
        {
            location.X -= overhang;
        }

        ShowAt(new Rectangle(location, size));
    }

    private void ShowAt(Rectangle bounds)
    {
        if (string.IsNullOrEmpty(_toolTipText) || IsDisposed)
        {
            return;
        }

        NTShowPopup(_hotControl, bounds, new NTPopupOptions { Kind = PlatformWindowKind.Tooltip, AutoClose = false });
        Invalidate();
        _autoPopTimer ??= new NTTimer(OnAutoPopTimer);
        _autoPopTimer.Stop();
        _autoPopTimer.Interval = AutoPopDelay;
        _autoPopTimer.Start();
    }

    private void HideTip()
    {
        _initialTimer?.Stop();
        _autoPopTimer?.Stop();
        if (Visible && !IsDisposed)
        {
            NTHidePopup();
        }
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!value)
        {
            _autoPopTimer?.Stop();
        }

        base.SetVisibleCore(value);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Rectangle bounds = ClientRectangle;
        NTVisualStyles.DrawBackground(e.Graphics, ThemeClass, 1, 1, bounds);
        Padding margins = Margins;
        Rectangle text = new(margins.Left, margins.Top, bounds.Width - margins.Horizontal, bounds.Height - margins.Vertical);
        Color color = NTVisualStyles.GetTextColor(ThemeClass, 1, 1, disabled: false);
        TextRenderer.DrawText(e.Graphics, _toolTipText, Font, text, color, TextFlags);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _initialTimer?.Stop();
            _autoPopTimer?.Stop();
            foreach (Control control in _controls)
            {
                control.MouseMove -= OnToolMouseMove;
                control.MouseLeave -= OnToolMouseLeave;
                control.MouseDown -= OnToolMouseDown;
                control.HandleDestroyed -= OnToolMouseLeave;
            }
        }

        base.Dispose(disposing);
    }
}
