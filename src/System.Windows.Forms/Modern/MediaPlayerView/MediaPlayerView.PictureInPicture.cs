// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>Picture in picture of <see cref="MediaPlayerView"/> (docs/MEDIA.md, Picture in picture).</summary>
public partial class MediaPlayerView
{
    private static readonly object s_pictureInPictureChangedEvent = new();

    private PictureInPictureMode _pip;
    private Form? _pipForm;
    private MediaPlayerView? _pipView;
    private Form? _pipOwnerForm;
    private FullScreenState? _pipWindowState;
    private bool _pipShowControls;
    private Point _dragStart;
    private Point _dragOrigin;
    private bool _dragging;
    private bool _dragged;

    /// <summary>How the video plays in picture in picture.</summary>
    internal enum PictureInPictureMode
    {
        /// <summary>Not in picture in picture.</summary>
        None,

        /// <summary>The media framework's own window (AVKit on macOS and iOS).</summary>
        Native,

        /// <summary>The application's window is the picture-in-picture window (Android): the view fills it.</summary>
        Window,

        /// <summary>A small borderless form on top of the other windows, drawn by WinForms-NT (desktops).</summary>
        MiniForm,
    }

    /// <summary>Occurs when <see cref="PictureInPicture"/> changes.</summary>
    [Category("Property Changed"), Description("Occurs when picture in picture starts or stops.")]
    public event EventHandler? PictureInPictureChanged
    {
        add => Events.AddHandler(s_pictureInPictureChangedEvent, value);
        remove => Events.RemoveHandler(s_pictureInPictureChangedEvent, value);
    }

    /// <summary>Raises <see cref="PictureInPictureChanged"/>.</summary>
    protected virtual void OnPictureInPictureChanged(EventArgs e) => (Events[s_pictureInPictureChangedEvent] as EventHandler)?.Invoke(this, e);

    /// <summary>
    ///  Gets whether the video can play in picture in picture here: through AVKit on macOS and iOS (where the device
    ///  supports it), the activity's picture-in-picture mode on Android 8+, a small always-on-top window of WinForms-NT on
    ///  the desktops (Windows, Linux, macOS without AVKit's).
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsPictureInPictureSupported
        => NativePictureInPictureSupported || NTPlatform.Current.PictureInPicture is { IsSupported: true } || IsDesktopPlatform;

    /// <summary>
    ///  Gets or sets whether the video plays in picture in picture: a small window on top of the others (see
    ///  <see cref="IsPictureInPictureSupported"/>) while the view shows that the video plays there. Setting it needs video;
    ///  leaving full screen comes first. The system's picture-in-picture windows start asynchronously:
    ///  <see cref="PictureInPictureChanged"/> follows.
    /// </summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool PictureInPicture
    {
        get => _pip != PictureInPictureMode.None;
        set
        {
            if (value == PictureInPicture)
            {
                return;
            }

            if (value)
            {
                EnterPictureInPicture();
            }
            else
            {
                ExitPictureInPicture();
            }
        }
    }

    /// <summary>Toggles <see cref="PictureInPicture"/>.</summary>
    public void TogglePictureInPicture() => PictureInPicture = !PictureInPicture;

    /// <summary>The mode of picture in picture (tests).</summary>
    internal PictureInPictureMode NTPictureInPictureMode => _pip;

    /// <summary>The window of the mini-form mode, or <see langword="null"/> (tests).</summary>
    internal Form? NTPictureInPictureForm => _pipForm;

    /// <summary>Whether this view is the one inside a picture-in-picture mini form (its PiP button and double click go back).</summary>
    internal MediaPlayerView? NTPictureInPictureOwner { get; private set; }

    /// <summary>Forces the desktop detection (tests).</summary>
    internal bool? NTDesktop { get; set; }

    private bool IsDesktopPlatform => NTDesktop ?? !(OperatingSystem.IsAndroid() || OperatingSystem.IsIOS());

    private bool NativePictureInPictureSupported => _player.NTNativePictureInPictureSupported;

    /// <summary>Whether the PiP button shows: supported, video, and not the PiP window of a mini form (which has its own button).</summary>
    internal bool HasPictureInPictureButton => (NTPictureInPictureOwner is not null || (IsPictureInPictureSupported && _player.HasVideo)) && !DesignMode;

    private void EnterPictureInPicture()
    {
        if (!_player.HasVideo || !IsPictureInPictureSupported || NTPictureInPictureOwner is not null || DesignMode)
        {
            return;
        }

        if (FullScreen)
        {
            FullScreen = false;
        }

        if (NativePictureInPictureSupported && _player.NTStartNativePictureInPicture(FindForm()?.NTOwnWindow?.Window))
        {
            SetPictureInPicture(PictureInPictureMode.Native);
            return;
        }

        if (NTPlatform.Current.PictureInPicture is { IsSupported: true } platform)
        {
            EnterWindowPictureInPicture(platform);
            return;
        }

        if (IsDesktopPlatform)
        {
            EnterMiniForm();
        }
    }

    private void ExitPictureInPicture()
    {
        switch (_pip)
        {
            case PictureInPictureMode.Native:
                _player.NTStopNativePictureInPicture();
                SetPictureInPicture(PictureInPictureMode.None);
                break;
            case PictureInPictureMode.Window:
                // The system leaves picture in picture when the user expands the window; the view follows (Changed).
                RestoreFromWindowPictureInPicture();
                break;
            case PictureInPictureMode.MiniForm:
                CloseMiniForm();
                break;
        }
    }

    private void SetPictureInPicture(PictureInPictureMode mode)
    {
        if (_pip == mode)
        {
            return;
        }

        _pip = mode;
        _bar.OnPlayerChanged();
        UpdateControlsVisibility();
        Invalidate();
        OnPictureInPictureChanged(EventArgs.Empty);
    }

    /// <summary>The player reports that the system's picture in picture started or stopped (AVKit).</summary>
    private void OnPlayerPictureInPicture(bool active)
    {
        if (!active && _pip == PictureInPictureMode.Native)
        {
            SetPictureInPicture(PictureInPictureMode.None);
        }
        else if (active && _pip == PictureInPictureMode.None)
        {
            SetPictureInPicture(PictureInPictureMode.Native);
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Window mode (Android): the activity's window becomes the picture-in-picture window; the view fills it
    // -------------------------------------------------------------------------------------------------------------

    private void EnterWindowPictureInPicture(IPlatformPictureInPicture platform)
    {
        Form? form = FindForm();
        if (form is null)
        {
            return;
        }

        _pipWindowState = new FullScreenState
        {
            Form = form,
            Parent = Parent,
            ChildIndex = Parent?.Controls.GetChildIndex(this) ?? 0,
            Bounds = Bounds,
            Dock = Dock,
            Anchor = Anchor,
            BorderStyle = form.FormBorderStyle,
            WindowState = form.WindowState,
            FormBounds = form.Bounds,
        };
        _pipShowControls = _showControls;
        if (!ReferenceEquals(Parent, form))
        {
            Parent?.Controls.Remove(this);
            form.Controls.Add(this);
        }

        // Over the whole form (on top of its other controls, as in full screen), following its size as the window shrinks.
        Dock = DockStyle.None;
        Anchor = AnchorStyles.Top | AnchorStyles.Left;
        Bounds = form.ClientRectangle;
        BringToFront();
        form.ClientSizeChanged += OnPictureInPictureFormResized;
        _showControls = false;
        platform.Changed += OnPlatformPictureInPictureChanged;
        if (!platform.Enter(new Size(Math.Max(1, _player.NaturalVideoWidth), Math.Max(1, _player.NaturalVideoHeight))))
        {
            platform.Changed -= OnPlatformPictureInPictureChanged;
            RestoreWindowState();
            return;
        }

        SetPictureInPicture(PictureInPictureMode.Window);
    }

    private void OnPlatformPictureInPictureChanged(bool active)
    {
        if (!active && _pip == PictureInPictureMode.Window)
        {
            RestoreFromWindowPictureInPicture();
        }
    }

    private void RestoreFromWindowPictureInPicture()
    {
        if (NTPlatform.Current.PictureInPicture is { } platform)
        {
            platform.Changed -= OnPlatformPictureInPictureChanged;
        }

        RestoreWindowState();
        SetPictureInPicture(PictureInPictureMode.None);
    }

    private void OnPictureInPictureFormResized(object? sender, EventArgs e)
    {
        if (_pipWindowState is { } state && !state.Form.IsDisposed)
        {
            Bounds = state.Form.ClientRectangle;
        }
    }

    private void RestoreWindowState()
    {
        if (_pipWindowState is not { } state)
        {
            return;
        }

        _pipWindowState = null;
        state.Form.ClientSizeChanged -= OnPictureInPictureFormResized;
        _showControls = _pipShowControls;
        if (state.Parent is { IsDisposed: false } parent && !ReferenceEquals(parent, Parent))
        {
            Parent?.Controls.Remove(this);
            parent.Controls.Add(this);
        }

        state.Parent?.Controls.SetChildIndex(this, state.ChildIndex);
        Anchor = state.Anchor;
        Dock = state.Dock;
        if (state.Dock == DockStyle.None)
        {
            Bounds = state.Bounds;
        }
    }

    // -------------------------------------------------------------------------------------------------------------
    // Mini form (desktops): a borderless, always-on-top form with a view of the same player
    // -------------------------------------------------------------------------------------------------------------

    private void EnterMiniForm()
    {
        Form? owner = FindForm();
        Rectangle area = owner is not null ? Screen.FromControl(owner).WorkingArea : Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
        int width = Math.Min(LogicalToDeviceUnits(360), Math.Max(160, area.Width / 3));
        int height = Math.Max(90, (int)Math.Round(width * (double)_player.NaturalVideoHeight / Math.Max(1, _player.NaturalVideoWidth)));
        int margin = LogicalToDeviceUnits(16);
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            TopMost = true,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(area.Right - width - margin, area.Bottom - height - margin, width, height),
            Text = owner?.Text ?? SR.NTMediaPlayer_PictureInPicture,
            BackColor = Color.Black,
            MinimumSize = new Size(120, 68),
        };
        MediaPlayerView view = new()
        {
            Dock = DockStyle.Fill,
            Player = _player,
            Stretch = MediaStretch.Uniform,
            PosterImage = _poster,
            CaptionScale = _captionScale,
            NTTouchInput = NTTouchInput,
            NTPictureInPictureOwner = this,
        };
        view.NTClock = NTClock;
        form.Controls.Add(view);
        _pipForm = form;
        _pipView = view;
        _pipOwnerForm = owner;
        form.FormClosed += OnMiniFormClosed;
        if (owner is not null)
        {
            owner.FormClosed += OnOwnerFormClosed;
        }

        SetPictureInPicture(PictureInPictureMode.MiniForm);
        form.Show();
    }

    private void OnMiniFormClosed(object? sender, FormClosedEventArgs e)
    {
        if (ReferenceEquals(sender, _pipForm))
        {
            CloseMiniForm();
        }
    }

    private void OnOwnerFormClosed(object? sender, FormClosedEventArgs e) => CloseMiniForm();

    private void CloseMiniForm()
    {
        Form? form = _pipForm;
        MediaPlayerView? view = _pipView;
        _pipForm = null;
        _pipView = null;
        if (_pipOwnerForm is { } owner)
        {
            owner.FormClosed -= OnOwnerFormClosed;
            _pipOwnerForm = null;
        }

        if (form is not null)
        {
            form.FormClosed -= OnMiniFormClosed;
            if (view is not null)
            {
                // The shared player goes back to this view alone (the mini view does not stop it).
                view.NTPictureInPictureOwner = null;
                view.DetachSharedPlayer();
            }

            if (!form.IsDisposed)
            {
                form.Close();
                form.Dispose();
            }
        }

        SetPictureInPicture(PictureInPictureMode.None);
        if (CanFocus)
        {
            Focus();
        }
    }

    /// <summary>Lets go of a shared player without pausing it (the mini form's view, when it closes).</summary>
    private void DetachSharedPlayer()
    {
        Detach(_player);
        _player = _ownPlayer;
        Attach(_ownPlayer);
    }

    /// <summary>The PiP button or a double click in the mini form's view: back to the owner view.</summary>
    internal void ReturnFromPictureInPicture() => NTPictureInPictureOwner?.ExitPictureInPicture();

    /// <summary>A drag on the mini form's video moves the form (it has no title bar).</summary>
    private bool HandlePictureInPictureDrag(MouseEventArgs e, bool down, bool up)
    {
        if (NTPictureInPictureOwner is null || FindForm() is not { } form)
        {
            return false;
        }

        // The form follows the pointer, so the point under it in the view stays the grabbed one: each move shifts
        // the form by the pointer's offset from that point.
        if (down && e.Button == MouseButtons.Left)
        {
            _dragging = true;
            _dragged = false;
            _dragStart = e.Location;
            _dragOrigin = Point.Empty; // the distance moved so far, for the drag threshold
            return false;
        }

        if (_dragging && !up)
        {
            Size delta = new(e.X - _dragStart.X, e.Y - _dragStart.Y);
            Size drag = SystemInformation.DragSize;
            if (_dragged || Math.Abs(delta.Width) > drag.Width || Math.Abs(delta.Height) > drag.Height)
            {
                _dragged = true;
                form.Location += delta;
            }

            return _dragged;
        }

        if (up)
        {
            _dragging = false;
        }

        return false;
    }

    /// <summary>Paints what the view shows while its video plays in picture in picture.</summary>
    private void PaintPictureInPicturePlaceholder(Graphics g, Rectangle area)
    {
        using (SolidBrush back = new(Color.FromArgb(255, 24, 24, 24)))
        {
            g.FillRectangle(back, area);
        }

        // A screen with a small screen in its corner, and the text.
        int size = Math.Min(LogicalToDeviceUnits(48), Math.Min(area.Width, area.Height) / 3);
        Rectangle glyph = new(area.X + ((area.Width - size) / 2), area.Y + (area.Height / 2) - size, size, (int)(size * 0.75));
        if (size >= 12)
        {
            using Pen pen = new(Color.FromArgb(200, 255, 255, 255), Math.Max(1.5f, size / 16f));
            g.DrawRectangle(pen, glyph);
            using SolidBrush inner = new(Color.FromArgb(200, 255, 255, 255));
            g.FillRectangle(inner, glyph.X + (glyph.Width / 2), glyph.Y + (glyph.Height / 2), (glyph.Width / 2) - 2, (glyph.Height / 2) - 2);
        }

        Rectangle text = new(area.X, glyph.Bottom + LogicalToDeviceUnits(8), area.Width, Math.Max(0, area.Bottom - glyph.Bottom - LogicalToDeviceUnits(8)));
        TextRenderer.DrawText(g, SR.NTMediaPlayer_PictureInPicturePlaying, Font, text, Color.FromArgb(230, 230, 230),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }
}
