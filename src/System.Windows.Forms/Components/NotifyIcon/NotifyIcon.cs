// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Specifies a component that creates an icon in the notification area.
/// </summary>
/// <remarks>
///  <para>
///   The icon is shown through the optional <see cref="IPlatformNotifyIcons"/> capability of the platform (SDL3:
///   SDL_CreateTray). Without it the component is inert: the properties keep their values and no icon is shown.
///   <see cref="ContextMenuStrip"/> becomes the menu of the icon (the desktop shows it natively, entries clicked there
///   call <see cref="ToolStripItem.PerformClick"/>). Balloon tips are a managed toast near the corner of the primary
///   screen.
///  </para>
/// </remarks>
[DefaultProperty(nameof(Text))]
[DefaultEvent(nameof(MouseDoubleClick))]
[Designer($"System.Windows.Forms.Design.NotifyIconDesigner, {Assemblies.SystemDesign}")]
[ToolboxItemFilter("System.Windows.Forms")]
[SRDescription(nameof(SR.DescriptionNotifyIcon))]
public sealed partial class NotifyIcon : Component, IPlatformNotifyIconSink
{
    private static readonly object s_mouseDownEvent = new();
    private static readonly object s_mouseMoveEvent = new();
    private static readonly object s_mouseUpEvent = new();
    private static readonly object s_clickEvent = new();
    private static readonly object s_doubleClickEvent = new();
    private static readonly object s_mouseClickEvent = new();
    private static readonly object s_mouseDoubleClickEvent = new();
    private static readonly object s_balloonTipShownEvent = new();
    private static readonly object s_balloonTipClickedEvent = new();
    private static readonly object s_balloonTipClosedEvent = new();

    private const int MaxTextSize = 127;

    private Icon? _icon;
    private string _text = string.Empty;
    private string _balloonTipText = string.Empty;
    private string _balloonTipTitle = string.Empty;
    private ToolTipIcon _balloonTipIcon;
    private ContextMenuStrip? _contextMenuStrip;
    private bool _visible;
    private IPlatformNotifyIcon? _platformIcon;
    private NTBalloonToast? _toast;
    private long _lastClickTicks;
    private MouseButtons _lastClickButton;
    private readonly Dictionary<int, ToolStripItem> _menuItems = [];
    private bool _menuDirty;

    public NotifyIcon()
    {
    }

    public NotifyIcon(IContainer container)
        : this()
    {
        ArgumentNullException.ThrowIfNull(container);
        container.Add(this);
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [DefaultValue("")]
    [SRDescription(nameof(SR.NotifyIconBalloonTipTextDescr))]
    [Editor($"System.ComponentModel.Design.MultilineStringEditor, {Assemblies.SystemDesign}", typeof(Drawing.Design.UITypeEditor))]
    public string BalloonTipText
    {
        get => _balloonTipText;
        set => _balloonTipText = value ?? string.Empty;
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(ToolTipIcon.None)]
    [SRDescription(nameof(SR.NotifyIconBalloonTipIconDescr))]
    public ToolTipIcon BalloonTipIcon
    {
        get => _balloonTipIcon;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            _balloonTipIcon = value;
        }
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [DefaultValue("")]
    [SRDescription(nameof(SR.NotifyIconBalloonTipTitleDescr))]
    public string BalloonTipTitle
    {
        get => _balloonTipTitle;
        set => _balloonTipTitle = value ?? string.Empty;
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.NotifyIconOnBalloonTipClickedDescr))]
    public event EventHandler? BalloonTipClicked
    {
        add => Events.AddHandler(s_balloonTipClickedEvent, value);
        remove => Events.RemoveHandler(s_balloonTipClickedEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.NotifyIconOnBalloonTipClosedDescr))]
    public event EventHandler? BalloonTipClosed
    {
        add => Events.AddHandler(s_balloonTipClosedEvent, value);
        remove => Events.RemoveHandler(s_balloonTipClosedEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.NotifyIconOnBalloonTipShownDescr))]
    public event EventHandler? BalloonTipShown
    {
        add => Events.AddHandler(s_balloonTipShownEvent, value);
        remove => Events.RemoveHandler(s_balloonTipShownEvent, value);
    }

    [DefaultValue(null)]
    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.NotifyIconMenuDescr))]
    public ContextMenuStrip? ContextMenuStrip
    {
        get => _contextMenuStrip;
        set
        {
            if (_contextMenuStrip == value)
            {
                return;
            }

            if (_contextMenuStrip is not null)
            {
                _contextMenuStrip.ItemAdded -= OnMenuChanged;
                _contextMenuStrip.ItemRemoved -= OnMenuChanged;
            }

            _contextMenuStrip = value;
            if (value is not null)
            {
                value.ItemAdded += OnMenuChanged;
                value.ItemRemoved += OnMenuChanged;
            }

            UpdatePlatformIcon();
        }
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.NotifyIconIconDescr))]
    [Design.DesignerActionList]
    public Icon? Icon
    {
        get => _icon;
        set
        {
            if (_icon != value)
            {
                _icon = value;
                UpdatePlatformIcon();
            }
        }
    }

    [SRCategory(nameof(SR.CatAppearance))]
    [Localizable(true)]
    [DefaultValue("")]
    [AllowNull]
    [SRDescription(nameof(SR.NotifyIconTextDescr))]
    [Editor($"System.ComponentModel.Design.MultilineStringEditor, {Assemblies.SystemDesign}", typeof(Drawing.Design.UITypeEditor))]
    [Design.DesignerActionList]
    public string Text
    {
        get => _text;
        set
        {
            value ??= string.Empty;
            if (value != _text)
            {
                if (value.Length > MaxTextSize)
                {
                    throw new ArgumentOutOfRangeException(nameof(Text), value, SR.TrayIcon_TextTooLong);
                }

                _text = value;
                UpdatePlatformIcon();
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [Localizable(true)]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.NotifyIconVisDescr))]
    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible != value)
            {
                _visible = value;
                UpdatePlatformIcon();
            }
        }
    }

    [SRCategory(nameof(SR.CatData))]
    [Localizable(false)]
    [Bindable(true)]
    [SRDescription(nameof(SR.ControlTagDescr))]
    [DefaultValue(null)]
    [TypeConverter(typeof(StringConverter))]
    public object? Tag { get; set; }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ControlOnClickDescr))]
    public event EventHandler? Click
    {
        add => Events.AddHandler(s_clickEvent, value);
        remove => Events.RemoveHandler(s_clickEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.ControlOnDoubleClickDescr))]
    public event EventHandler? DoubleClick
    {
        add => Events.AddHandler(s_doubleClickEvent, value);
        remove => Events.RemoveHandler(s_doubleClickEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.NotifyIconMouseClickDescr))]
    public event MouseEventHandler? MouseClick
    {
        add => Events.AddHandler(s_mouseClickEvent, value);
        remove => Events.RemoveHandler(s_mouseClickEvent, value);
    }

    [SRCategory(nameof(SR.CatAction))]
    [SRDescription(nameof(SR.NotifyIconMouseDoubleClickDescr))]
    public event MouseEventHandler? MouseDoubleClick
    {
        add => Events.AddHandler(s_mouseDoubleClickEvent, value);
        remove => Events.RemoveHandler(s_mouseDoubleClickEvent, value);
    }

    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseDownDescr))]
    public event MouseEventHandler? MouseDown
    {
        add => Events.AddHandler(s_mouseDownEvent, value);
        remove => Events.RemoveHandler(s_mouseDownEvent, value);
    }

    /// <summary>Not raised: the platforms do not report the mouse moving over a notification area icon.</summary>
    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseMoveDescr))]
    public event MouseEventHandler? MouseMove
    {
        add => Events.AddHandler(s_mouseMoveEvent, value);
        remove => Events.RemoveHandler(s_mouseMoveEvent, value);
    }

    [SRCategory(nameof(SR.CatMouse))]
    [SRDescription(nameof(SR.ControlOnMouseUpDescr))]
    public event MouseEventHandler? MouseUp
    {
        add => Events.AddHandler(s_mouseUpEvent, value);
        remove => Events.RemoveHandler(s_mouseUpEvent, value);
    }

    /// <summary>The platform icon, when the platform has a notification area and the icon is visible.</summary>
    internal IPlatformNotifyIcon? NTPlatformIcon => _platformIcon;

    /// <summary>The balloon tip currently shown, if any.</summary>
    internal Form? NTBalloonTip => _toast;

    /// <summary>Displays a balloon tip with the <see cref="BalloonTipTitle"/>, text and icon for the specified time.</summary>
    public void ShowBalloonTip(int timeout) => ShowBalloonTip(timeout, _balloonTipTitle, _balloonTipText, _balloonTipIcon);

    /// <summary>Displays a balloon tip with the specified title, text, and icon for the specified time.</summary>
    public void ShowBalloonTip(int timeout, string tipTitle, string tipText, ToolTipIcon tipIcon)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(timeout);
        if (string.IsNullOrEmpty(tipText))
        {
            throw new ArgumentException(SR.NotifyIconEmptyOrNullTipText);
        }

        SourceGenerated.EnumValidator.Validate(tipIcon, nameof(tipIcon));

        if (!_visible || DesignMode)
        {
            return;
        }

        CloseToast(raiseClosed: true);

        // Mobile platforms: a system notification (a tap raises BalloonTipClicked).
        if (NTPlatform.IsInitialized && NTPlatform.Current.Device?.LocalNotifications is not null)
        {
            NTShowNotification(tipTitle, tipText);
            return;
        }

        NTBalloonToast toast = new(tipTitle ?? string.Empty, tipText, tipIcon, timeout);
        toast.BalloonClicked += (s, e) =>
        {
            OnBalloonTipClicked();
            CloseToast(raiseClosed: false);
        };
        toast.BalloonClosed += (s, e) =>
        {
            if (_toast == toast)
            {
                _toast = null;
                OnBalloonTipClosed();
            }
        };
        _toast = toast;
        toast.ShowToast();
        OnBalloonTipShown();
    }

    private int _ntNotificationId;
    private EventHandler<Devices.LocalNotificationEventArgs>? _ntNotificationHandler;

    /// <summary>Posts the balloon tip as a notification of the platform (<see cref="Devices.Device.LocalNotification"/>).</summary>
    private void NTShowNotification(string? title, string text)
    {
        Devices.DeviceLocalNotification notifications = Devices.Device.LocalNotification;
        if (_ntNotificationId != 0)
        {
            notifications.Cancel(_ntNotificationId);
        }

        _ntNotificationId = notifications.Show(string.IsNullOrEmpty(title) ? Text : title, text, data: "NotifyIcon");
        if (_ntNotificationHandler is null)
        {
            _ntNotificationHandler = (s, e) =>
            {
                if (e.Id == _ntNotificationId && !_ntDisposed)
                {
                    _ntNotificationId = 0;
                    OnBalloonTipClicked();
                }
            };
            notifications.Responded += _ntNotificationHandler;
        }

        OnBalloonTipShown();
    }

    private bool _ntDisposed;

    private void CloseToast(bool raiseClosed)
    {
        if (_toast is not { } toast)
        {
            return;
        }

        _toast = null;
        toast.Close();
        toast.Dispose();
        if (raiseClosed)
        {
            OnBalloonTipClosed();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseToast(raiseClosed: false);
            _ntDisposed = true;
            if (_ntNotificationHandler is not null)
            {
                Devices.Device.LocalNotification.Responded -= _ntNotificationHandler;
                _ntNotificationHandler = null;
            }

            _platformIcon?.Dispose();
            _platformIcon = null;
            ContextMenuStrip = null;
            _icon = null;
        }

        base.Dispose(disposing);
    }

    private void OnBalloonTipClicked() => ((EventHandler?)Events[s_balloonTipClickedEvent])?.Invoke(this, EventArgs.Empty);

    private void OnBalloonTipClosed() => ((EventHandler?)Events[s_balloonTipClosedEvent])?.Invoke(this, EventArgs.Empty);

    private void OnBalloonTipShown() => ((EventHandler?)Events[s_balloonTipShownEvent])?.Invoke(this, EventArgs.Empty);

    private void OnClick(EventArgs e) => ((EventHandler?)Events[s_clickEvent])?.Invoke(this, e);

    private void OnDoubleClick(EventArgs e) => ((EventHandler?)Events[s_doubleClickEvent])?.Invoke(this, e);

    private void OnMouseClick(MouseEventArgs e) => ((MouseEventHandler?)Events[s_mouseClickEvent])?.Invoke(this, e);

    private void OnMouseDoubleClick(MouseEventArgs e) => ((MouseEventHandler?)Events[s_mouseDoubleClickEvent])?.Invoke(this, e);

    private void OnMouseDown(MouseEventArgs e) => ((MouseEventHandler?)Events[s_mouseDownEvent])?.Invoke(this, e);

    private void OnMouseUp(MouseEventArgs e) => ((MouseEventHandler?)Events[s_mouseUpEvent])?.Invoke(this, e);

    // ---------------------------------------------------------------------------------------------------------------
    // Platform icon

    private static IPlatformNotifyIcons? Capability => NTPlatform.IsInitialized ? NTPlatform.Current.NotifyIcons : null;

    private void UpdatePlatformIcon()
    {
        if (DesignMode)
        {
            return;
        }

        // A disposed icon stays away (Dispose clears the ContextMenuStrip after the platform icon).
        if (!_visible || _ntDisposed)
        {
            _platformIcon?.Dispose();
            _platformIcon = null;
            return;
        }

        if (Capability is not { } capability)
        {
            return;
        }

        PlatformNotifyIconState state = CreateState();
        if (_platformIcon is null)
        {
            _platformIcon = capability.Create(state, this);
        }
        else
        {
            _platformIcon.Update(state);
        }
    }

    private PlatformNotifyIconState CreateState()
    {
        Bitmap? bitmap = null;
        if (_icon is not null)
        {
            using Icon sized = new(_icon, new Size(32, 32));
            bitmap = sized.ToBitmap();
        }

        _menuItems.Clear();
        _menuDirty = false;
        return new PlatformNotifyIconState
        {
            Icon = bitmap,
            Text = _text,
            Menu = _contextMenuStrip is { } strip ? CreateMenu(strip.Items) : null,
        };
    }

    private List<PlatformMenuItem> CreateMenu(ToolStripItemCollection items)
    {
        List<PlatformMenuItem> menu = [];
        foreach (ToolStripItem item in items)
        {
            if (!item.Available)
            {
                continue;
            }

            int id = _menuItems.Count + 1;
            _menuItems[id] = item;
            switch (item)
            {
                case ToolStripSeparator:
                    menu.Add(new PlatformMenuItem { Id = id, Text = "-" });
                    break;
                case ToolStripMenuItem menuItem:
                    menuItem.TextChanged -= OnMenuChanged;
                    menuItem.TextChanged += OnMenuChanged;
                    menuItem.EnabledChanged -= OnMenuChanged;
                    menuItem.EnabledChanged += OnMenuChanged;
                    menuItem.CheckedChanged -= OnMenuChanged;
                    menuItem.CheckedChanged += OnMenuChanged;
                    menu.Add(new PlatformMenuItem
                    {
                        Id = id,
                        Text = StripMnemonic(menuItem.Text),
                        Enabled = menuItem.Enabled,
                        CheckOnClick = menuItem.CheckOnClick || menuItem.Checked,
                        Checked = menuItem.Checked,
                        Items = menuItem.HasDropDownItems ? CreateMenu(menuItem.DropDownItems) : null,
                    });
                    break;
                default:
                    menu.Add(new PlatformMenuItem { Id = id, Text = StripMnemonic(item.Text), Enabled = item.Enabled });
                    break;
            }
        }

        return menu;
    }

    private static string StripMnemonic(string? text)
        => string.IsNullOrEmpty(text) ? string.Empty : text.Replace("&&", "\u0001").Replace("&", "").Replace("\u0001", "&");

    private void OnMenuChanged(object? sender, EventArgs e)
    {
        // Several properties often change together: rebuild the platform menu once.
        if (_menuDirty || _platformIcon is null)
        {
            return;
        }

        _menuDirty = true;
        NTDispatcher.Post(() =>
        {
            if (_menuDirty)
            {
                UpdatePlatformIcon();
            }
        });
    }

    void IPlatformNotifyIconSink.OnClick(MouseButtons button)
    {
        long now = Environment.TickCount64;
        bool doubleClick = button == _lastClickButton && now - _lastClickTicks <= SystemInformation.DoubleClickTime;
        _lastClickTicks = doubleClick ? 0 : now;
        _lastClickButton = button;

        // WM_xBUTTONDOWN / WM_xBUTTONDBLCLK, then WM_xBUTTONUP (upstream WmMouseDown/WmMouseUp).
        if (doubleClick)
        {
            OnDoubleClick(new MouseEventArgs(button, 2, 0, 0, 0));
            OnMouseDoubleClick(new MouseEventArgs(button, 2, 0, 0, 0));
        }

        OnMouseDown(new MouseEventArgs(button, doubleClick ? 2 : 1, 0, 0, 0));
        OnMouseUp(new MouseEventArgs(button, 0, 0, 0, 0));
        if (!doubleClick)
        {
            OnClick(new MouseEventArgs(button, 0, 0, 0, 0));
            OnMouseClick(new MouseEventArgs(button, 0, 0, 0, 0));
        }
    }

    void IPlatformNotifyIconSink.OnMenuItemClicked(int id)
    {
        if (_menuItems.TryGetValue(id, out ToolStripItem? item) && item.Enabled)
        {
            item.PerformClick();
        }
    }
}
