// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Devices;
using CoreAnimation;
using CoreGraphics;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

// Edge to edge: the view covers the whole screen, the full-screen windows are laid out in the safe area (WorkingArea),
// and a layer below them paints the status bar strip (the top safe area inset) with Device.StatusBar.BackColor. The
// view controller reports the status bar style (light/dark content) and visibility.
public sealed partial class IOSPlatform
{
    private readonly CALayer _statusBarLayer = new() { AnchorPoint = CGPoint.Empty };
    private Color _statusBarColor = Color.Empty;
    private StatusBarTextColor? _statusBarTextColor;
    private bool _statusBarVisible = true;
    private IOSDevice? _device;

    /// <summary>The native device features (<see cref="Devices.Device"/>).</summary>
    public IPlatformDevice Device => DeviceFeatures;

    internal IOSDevice DeviceFeatures => _device ??= new IOSDevice(this);

    private Apple.AVFoundationMediaPlayback? _media;

    /// <summary>Audio and video through AVFoundation (System.Windows.Forms.MediaPlayer, docs/MEDIA.md).</summary>
    public IPlatformMediaPlayback MediaPlayback => _media ??= new Apple.AVFoundationMediaPlayback();

    private Apple.AppleSystemMediaControls? _mediaControls;

    /// <summary>The system media controls: Now Playing (lock screen, Control Center) and the remote commands (docs/MEDIA.md).</summary>
    public IPlatformSystemMediaControls SystemMediaControls => _mediaControls ??= new Apple.AppleSystemMediaControls();

    /// <summary>Layers below the windows (the status bar strip).</summary>
    private const int StatusBarLayerCount = 1;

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
    internal Color EffectiveStatusBarColor
        => !_statusBarColor.IsEmpty ? Color.FromArgb(255, _statusBarColor) : _metrics.PrefersDarkMode ? Color.FromArgb(0x20, 0x20, 0x20) : Color.White;

    private static bool IsLight(Color color) => (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) > 150;

    /// <summary>The status bar style for the view controller.</summary>
    internal UIStatusBarStyle StatusBarStyle => StatusBarTextColor == StatusBarTextColor.Black ? UIStatusBarStyle.DarkContent : UIStatusBarStyle.LightContent;

    /// <summary>Applies the status bar settings: style, visibility (the safe area follows) and the strip color.</summary>
    internal void ApplySystemBars()
    {
        Controller.SetNeedsStatusBarAppearanceUpdate();
        ScheduleFlush();
        OnLayoutChanged();
    }

    /// <summary>The status bar strip: the top inset of the safe area, in the status bar color. In a transaction.</summary>
    private void UpdateStatusBarLayer()
    {
        if (_statusBarLayer.SuperLayer != View.Layer)
        {
            View.Layer.InsertSublayer(_statusBarLayer, 0);
        }

        Color color = EffectiveStatusBarColor;
        _statusBarLayer.BackgroundColor = new CGColor(color.R / 255f, color.G / 255f, color.B / 255f);
        _statusBarLayer.Frame = new CGRect(0, 0, View.Bounds.Width, View.SafeAreaInsets.Top);
    }
}

/// <summary>The status bar (<see cref="DeviceStatusBar"/>).</summary>
internal sealed class IOSStatusBar : IPlatformStatusBar
{
    private readonly IOSPlatform _platform;

    internal IOSStatusBar(IOSPlatform platform) => _platform = platform;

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
