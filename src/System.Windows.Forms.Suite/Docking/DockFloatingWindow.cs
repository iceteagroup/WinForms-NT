// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Suite;

/// <summary>
///  A window with one or more groups of panes. It has no title bar of its own: the caption or the tabs of its group move
///  it, and with several groups a bar above them.
/// </summary>
internal sealed class DockFloatingWindow : Form
{
    private readonly WindowBar _bar;
    private Rectangle _restored;
    private bool _discarded;

    internal DockFloatingWindow(DockWorkspace workspace, DockNode root, Rectangle bounds, bool maximized)
    {
        Workspace = workspace;
        FormBorderStyle = FormBorderStyle.Sizable;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        KeyPreview = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(120, 80);
        WindowChrome = new WindowChrome { CaptionHeight = 0, UseAeroCaptionButtons = false };
        Font = workspace.Font;
        RightToLeft = workspace.RightToLeft;
        BindingContext = workspace.BindingContext;
        Surface = new DockSurface(workspace, this) { Root = root, Dock = DockStyle.Fill };
        _bar = new WindowBar(this) { Dock = DockStyle.Top, Visible = false };
        Controls.Add(Surface);
        Controls.Add(_bar);
        Bounds = _restored = bounds;
        if (maximized)
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    internal DockWorkspace Workspace { get; }

    internal DockSurface Surface { get; }

    /// <summary>The bar above several groups, for the tests.</summary>
    internal Control Bar => _bar;

    internal IEnumerable<DockPane> Panes => Surface.Groups.SelectMany(g => g.Panes);

    /// <summary>The bounds when it is not maximized.</summary>
    internal Rectangle RestoredBounds => _restored;

    protected override bool ShowWithoutActivation => true;

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        NoteBounds();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        NoteBounds();
    }

    private void NoteBounds()
    {
        if (WindowState == FormWindowState.Normal && _restored != Bounds && Workspace is not null && Surface is not null)
        {
            _restored = Bounds;
            Workspace.NoteLayoutChanged();
        }
    }

    /// <summary>The tree has changed.</summary>
    internal void Sync()
    {
        _bar.Visible = Surface.Groups.Count(g => g.IsShown) > 1;
        PerformLayout();
        Surface.Arrange();
        UpdateTitle();
    }

    internal void UpdateTitle()
    {
        DockPane? pane = Panes.FirstOrDefault(p => p.IsActive) ?? Surface.Groups.FirstOrDefault(g => g.Selected is not null)?.Selected;
        Text = pane?.Text ?? string.Empty;
        _bar.Invalidate();
    }

    /// <summary>Shows it over the window of the workspace, or hides it.</summary>
    internal void ShowFor(Form? host)
    {
        if (_discarded || IsDisposed)
        {
            return;
        }

        if (host is null)
        {
            if (Visible)
            {
                Hide();
            }

            return;
        }

        if (Owner != host)
        {
            Owner = host;
        }

        if (!Visible)
        {
            Show();
        }
    }

    /// <summary>Its panes are gone: closes the window without asking anyone.</summary>
    internal void Discard()
    {
        _discarded = true;
        Owner = null;
        Dispose();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (!_discarded && Workspace.ActivePane is { } active && !Panes.Contains(active) && ActiveControl is not null
            && Panes.FirstOrDefault(p => p.ContainsFocus) is { } focused)
        {
            Workspace.NoteActive(focused);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (_discarded || e.CloseReason != CloseReason.UserClosing)
        {
            // The window of the workspace closes: the panes stay in the layout, which may still be saved.
            return;
        }

        // Alt+F4: closes its panes, as their buttons do. The window goes when the last one is gone.
        e.Cancel = true;
        ClosePanes();
    }

    internal void ClosePanes()
    {
        foreach (DockPane pane in Panes.ToArray())
        {
            if (pane.CanClose && pane.Workspace == Workspace && !Workspace.Close(pane))
            {
                break;
            }
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => Workspace.ProcessKey(keyData) || base.ProcessCmdKey(ref msg, keyData);

    /// <summary>The bar that moves a window with several groups.</summary>
    private sealed class WindowBar : Control
    {
        private readonly DockFloatingWindow _window;
        private Point? _pressed;
        private bool _closePressed;
        private bool _closeHot;

        internal WindowBar(DockFloatingWindow window)
        {
            _window = window;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 26;
            AccessibleRole = AccessibleRole.TitleBar;
        }

        private Rectangle CloseButton => new(RightToLeft == RightToLeft.Yes ? 4 : Width - 24, 3, 20, 20);

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _closePressed = CloseButton.Contains(e.Location);
                _pressed = _closePressed ? null : e.Location;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_window.Workspace.Drag is { } drag)
            {
                drag.Move(MousePosition);
                return;
            }

            Size slack = SystemInformation.DragSize;
            if (_pressed is { } from && e.Button == MouseButtons.Left && (Math.Abs(e.X - from.X) > slack.Width || Math.Abs(e.Y - from.Y) > slack.Height))
            {
                _pressed = null;
                _window.Workspace.StartDrag(this, [.. _window.Panes], wholeWindow: true, from);
                return;
            }

            if (_closeHot != CloseButton.Contains(e.Location))
            {
                _closeHot = !_closeHot;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _closeHot = false;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = null;
            bool close = _closePressed && CloseButton.Contains(e.Location);
            _closePressed = false;
            if (_window.Workspace.Drag is { } drag)
            {
                drag.Move(MousePosition);
                drag.Drop();
            }
            else if (close)
            {
                _window.ClosePanes();
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && !CloseButton.Contains(e.Location))
            {
                _pressed = null;
                _window.ToggleMaximized();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                _pressed = null;
                if (_window.Workspace.Drag is { } drag && drag.Source == this)
                {
                    drag.CaptureLost();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            bool rtl = RightToLeft == RightToLeft.Yes;
            g.FillRectangle(NTThemeBrushes.Brush(DockColors.Back), ClientRectangle);
            Rectangle text = rtl ? new Rectangle(28, 0, Math.Max(0, Width - 36), Height) : new Rectangle(8, 0, Math.Max(0, Width - 36), Height);
            VisualPaint.Text(g, _window.Text, Font, text, DockColors.Text, rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left, rtl);
            Rectangle close = CloseButton;
            if (_closeHot)
            {
                g.FillRectangle(NTThemeBrushes.Brush(DockColors.Hot), close);
            }

            NTThemePainter.DrawGlyph(g, NTGlyph.Close, new Rectangle(close.X + 5, close.Y + 5, 10, 10), DockColors.Text, 1.2f);
        }
    }

    internal void ToggleMaximized() => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
}
