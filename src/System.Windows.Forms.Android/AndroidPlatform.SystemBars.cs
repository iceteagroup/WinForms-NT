// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Devices;
using AColor = Android.Graphics.Color;
using ASystemUiFlags = Android.Views.SystemUiFlags;
using AWindowManagerFlags = Android.Views.WindowManagerFlags;

namespace System.Windows.Forms.Platform.Android;

// Edge to edge: the view covers the status bar (and the display cutout); the system insets reach it through
// WinFormsView.OnApplyWindowInsets, and the full-screen windows are laid out in the safe area (WorkingArea). The
// status bar shows the color the view draws behind it (Device.StatusBar.BackColor).
public sealed partial class AndroidPlatform
{
    private volatile int _insetLeft;
    private volatile int _insetTop;
    private volatile int _insetRight;
    private volatile int _insetBottom;
    private Color _statusBarColor = Color.Empty;
    private StatusBarTextColor? _statusBarTextColor;
    private bool _statusBarVisible = true;
    private PlatformTextInputOptions _textInputOptions = PlatformTextInputOptions.Default;

    /// <summary>The native device features (<see cref="Device"/>).</summary>
    public IPlatformDevice Device => DeviceFeatures;

    internal AndroidDevice DeviceFeatures => _device ??= new AndroidDevice(this);

    private AndroidDevice? _device;

    private AndroidMediaPlayback? _media;

    /// <summary>
    ///  Audio and video through <c>android.media.MediaPlayer</c>, the frames decoded into an <c>ImageReader</c>
    ///  (System.Windows.Forms.MediaPlayer, docs/MEDIA.md).
    /// </summary>
    public IPlatformMediaPlayback MediaPlayback => _media ??= new AndroidMediaPlayback(Activity.ApplicationContext!);

    private AndroidSystemMediaControls? _mediaControls;

    /// <summary>The system media controls: a MediaSession per player with its notification (docs/MEDIA.md).</summary>
    public IPlatformSystemMediaControls SystemMediaControls => _mediaControls ??= new AndroidSystemMediaControls(this);

    private AndroidPictureInPicture? _pictureInPicture;

    /// <summary>The activity's picture-in-picture mode (MediaPlayerView.PictureInPicture, docs/MEDIA.md).</summary>
    public IPlatformPictureInPicture PictureInPicture => PictureInPictureMode;

    internal AndroidPictureInPicture PictureInPictureMode => _pictureInPicture ??= new AndroidPictureInPicture(this);

    /// <summary>The system bars and cutouts around the safe area, in logical units.</summary>
    public Padding SafeAreaInsets
    {
        get
        {
            float density = _density;
            return new Padding((int)Math.Ceiling(_insetLeft / density), (int)Math.Ceiling(_insetTop / density),
                (int)Math.Ceiling(_insetRight / density), (int)Math.Ceiling(_insetBottom / density));
        }
    }

    /// <summary>The keyboard options of the focused text editor (<see cref="IPlatformWindow.SetTextInputOptions"/>).</summary>
    internal PlatformTextInputOptions TextInputOptions => _textInputOptions;

    /// <summary>The options of the current input connection (to restart it when they change).</summary>
    internal PlatformTextInputOptions? AppliedTextInputOptions { get; set; }

    internal void SetTextInputOptions(PlatformTextInputOptions options)
    {
        _textInputOptions = options;
        UpdateTextInput();
    }

    /// <summary>The system insets changed (bars shown or hidden, rotation, keyboard): pixels.</summary>
    internal void OnInsetsChanged(int left, int top, int right, int bottom)
    {
        if (left == _insetLeft && top == _insetTop && right == _insetRight && bottom == _insetBottom)
        {
            return;
        }

        _insetLeft = left;
        _insetTop = top;
        _insetRight = right;
        _insetBottom = bottom;
        Post(FitWindows);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Status bar
    // ---------------------------------------------------------------------------------------------------------

    internal Color StatusBarColor
    {
        get => _statusBarColor;
        set
        {
            _statusBarColor = value;
            ApplySystemBars();
        }
    }

    internal StatusBarTextColor StatusBarTextColor
    {
        get => _statusBarTextColor ?? (IsLight(EffectiveStatusBarColor) ? StatusBarTextColor.Black : StatusBarTextColor.White);
        set
        {
            _statusBarTextColor = value;
            ApplySystemBars();
        }
    }

    internal bool StatusBarVisible
    {
        get => _statusBarVisible;
        set
        {
            _statusBarVisible = value;
            ApplySystemBars();
        }
    }

    /// <summary>The color drawn behind the status bar: <see cref="StatusBarColor"/>, else the background of the view.</summary>
    internal AColor EffectiveStatusBarColor
    {
        get
        {
            Color color = _statusBarColor;
            return color.IsEmpty ? BackgroundColor : new AColor(color.R, color.G, color.B, (byte)255);
        }
    }

    private static bool IsLight(AColor color) => (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) > 150;

    /// <summary>
    ///  Lays the activity out edge to edge (under the status bar and in the display cutout) and applies the status
    ///  bar settings: transparent bar over the color the view draws, light or dark icons, visibility. Main thread.
    /// </summary>
    internal void ApplySystemBars()
    {
        RunOnMainThread(() =>
        {
            global::Android.Views.Window? window = Activity.Window;
            if (window is null || (Activity as WinFormsActivity)?.EdgeToEdge == false)
            {
                if (window is not null && !_statusBarColor.IsEmpty)
                {
                    window.SetStatusBarColor(EffectiveStatusBarColor);
                }

                return;
            }

            window.ClearFlags(AWindowManagerFlags.TranslucentStatus);
            window.AddFlags(AWindowManagerFlags.DrawsSystemBarBackgrounds);
            window.SetStatusBarColor(AColor.Transparent);
            if (AndroidDevice.SdkInt >= 28 && window.Attributes is { } attributes)
            {
                attributes.LayoutInDisplayCutoutMode = global::Android.Views.LayoutInDisplayCutoutMode.ShortEdges;
                window.Attributes = attributes;
            }

#pragma warning disable CS0618 // SystemUiVisibility: deprecated on API 30 (WindowInsetsController), the only API before.
            ASystemUiFlags flags = ASystemUiFlags.LayoutFullscreen;
            if (StatusBarTextColor == StatusBarTextColor.Black && AndroidDevice.SdkInt >= 23)
            {
                flags |= ASystemUiFlags.LightStatusBar;
            }

            if (!_statusBarVisible)
            {
                flags |= ASystemUiFlags.Fullscreen;
            }

            window.DecorView.SystemUiVisibility = (global::Android.Views.StatusBarVisibility)flags;
#pragma warning restore CS0618
            View.RequestApplyInsets();
            View.PostInvalidate();
        });
    }

    /// <summary>Draws the status bar background (the strip of the top inset).</summary>
    private void DrawSystemBars(global::Android.Graphics.Canvas canvas)
    {
        int top = _insetTop;
        if (top <= 0)
        {
            return;
        }

        using global::Android.Graphics.Paint paint = new() { Color = EffectiveStatusBarColor };
        canvas.DrawRect(0, 0, canvas.Width, top, paint);
    }
}

/// <summary>The status bar (<see cref="DeviceStatusBar"/>).</summary>
internal sealed class AndroidStatusBar : IPlatformStatusBar
{
    private readonly AndroidPlatform _platform;

    internal AndroidStatusBar(AndroidPlatform platform) => _platform = platform;

    public Color BackColor
    {
        get => _platform.StatusBarColor;
        set => _platform.StatusBarColor = value;
    }

    public StatusBarTextColor TextColor
    {
        get => _platform.StatusBarTextColor;
        set => _platform.StatusBarTextColor = value;
    }

    public bool Visible
    {
        get => _platform.StatusBarVisible;
        set => _platform.StatusBarVisible = value;
    }
}
