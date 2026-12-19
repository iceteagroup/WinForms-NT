// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  Notification area icons as status items of the menu bar (<c>NSStatusItem</c>). A left click is reported as a click;
///  a right click or a Control-click shows the menu of the icon (the <see cref="NotifyIcon.ContextMenuStrip"/> items as
///  a native <c>NSMenu</c>), or is reported as a right click when there is no menu.
/// </summary>
internal sealed class MacNotifyIcons : IPlatformNotifyIcons
{
    public bool SupportsClicks => true;

    public IPlatformNotifyIcon Create(PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        using AutoreleasePool pool = new();
        return new MacNotifyIcon(state, sink);
    }
}

internal sealed unsafe class MacNotifyIcon : IPlatformNotifyIcon
{
    /// <summary>The icon height in the menu bar, in points.</summary>
    private const double IconHeight = 18;

    private nint _item;
    private nint _handler;
    private nint _menu;
    private PlatformNotifyIconState _state;

    internal MacNotifyIcon(PlatformNotifyIconState state, IPlatformNotifyIconSink sink)
    {
        Sink = sink;
        _state = state;
        nint statusBar = ObjC.Send(ObjC.Class("NSStatusBar"), "systemStatusBar");
        _item = ObjC.Retain(((delegate* unmanaged<nint, nint, double, nint>)ObjC.MsgSend)(statusBar, ObjC.Sel("statusItemWithLength:"), -1 /* NSVariableStatusItemLength */));
        _handler = ObjC.Send(ObjC.Send(MacClasses.StatusHandlerClass, "alloc"), "init");
        MacClasses.StatusIcons[_handler] = this;

        nint button = ObjC.Send(_item, "button");
        ObjC.Send(button, "setTarget:", _handler);
        ObjC.Send(button, "setAction:", ObjC.Sel("statusItemClicked:"));
        ObjC.Send(button, "sendActionOn:", (1 << 2) | (1 << 4) /* NSEventMaskLeftMouseUp | NSEventMaskRightMouseUp */);
        Apply(state);
    }

    internal IPlatformNotifyIconSink Sink { get; }

    public void Update(PlatformNotifyIconState state)
    {
        if (_item == 0)
        {
            return;
        }

        using AutoreleasePool pool = new();
        _state = state;
        Apply(state);
    }

    private unsafe void Apply(PlatformNotifyIconState state)
    {
        nint button = ObjC.Send(_item, "button");
        if (state.Icon is { Width: > 0, Height: > 0 } icon)
        {
            double width = Math.Round(IconHeight * icon.Width / icon.Height);
            ObjC.Send(button, "setImage:", MacNative.CreateNSImage(icon, new CGSize(width, IconHeight)));
            ObjC.Send(button, "setTitle:", ObjC.NSString(string.Empty));
        }
        else
        {
            ObjC.Send(button, "setImage:", 0);
            ObjC.Send(button, "setTitle:", ObjC.NSString(string.IsNullOrEmpty(state.Text) ? "•" : state.Text));
        }

        ObjC.Send(button, "setToolTip:", ObjC.NSString(state.Text));
        ObjC.Release(_menu);
        _menu = state.Menu is { Count: > 0 } items ? BuildMenu(items) : 0;
    }

    private nint BuildMenu(IReadOnlyList<PlatformMenuItem> items)
    {
        nint menu = ObjC.New("NSMenu");
        ObjC.SendBool(menu, "setAutoenablesItems:", false);
        foreach (PlatformMenuItem entry in items)
        {
            if (entry.IsSeparator)
            {
                ObjC.Send(menu, "addItem:", ObjC.Send(ObjC.Class("NSMenuItem"), "separatorItem"));
                continue;
            }

            nint item = ObjC.Send(
                ObjC.Send(ObjC.Class("NSMenuItem"), "alloc"),
                "initWithTitle:action:keyEquivalent:",
                ObjC.NSString(MenuText(entry.Text)),
                entry.Items is null ? ObjC.Sel("menuItemClicked:") : 0,
                ObjC.NSString(string.Empty));
            ObjC.Send(item, "setTarget:", _handler);
            ObjC.Send(item, "setTag:", entry.Id);
            ObjC.SendBool(item, "setEnabled:", entry.Enabled);
            ObjC.Send(item, "setState:", entry.Checked ? 1 : 0);
            if (entry.Items is { Count: > 0 } children)
            {
                nint submenu = BuildMenu(children);
                ObjC.Send(item, "setSubmenu:", submenu);
                ObjC.Release(submenu);
            }

            ObjC.Send(menu, "addItem:", item);
            ObjC.Release(item);
        }

        return menu;
    }

    /// <summary>The text of a menu entry without its mnemonic ampersands ("&amp;Open" is "Open", "&amp;&amp;" is "&amp;").</summary>
    internal static string MenuText(string text)
    {
        System.Text.StringBuilder builder = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '&' && i + 1 < text.Length)
            {
                i++;
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }

    /// <summary>The status item was clicked: a left click, or the menu (right click, Control-click).</summary>
    internal void OnClicked()
    {
        nint ev = ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"), "currentEvent");
        ulong type = ev == 0 ? 0 : (ulong)ObjC.Send(ev, "type");
        bool control = ev != 0 && ((ulong)ObjC.Send(ev, "modifierFlags") & MacMapping.ControlFlag) != 0;
        bool secondary = type is 3 or 4 /* RightMouseDown/Up */ || control;
        if (!secondary)
        {
            Sink.OnClick(MouseButtons.Left);
            return;
        }

        if (_menu != 0)
        {
            ShowMenu();
        }
        else
        {
            Sink.OnClick(MouseButtons.Right);
        }
    }

    /// <summary>Shows the menu under the icon (the menu is attached for the duration of the click, as AppKit expects).</summary>
    internal void ShowMenu()
    {
        ObjC.Send(_item, "setMenu:", _menu);
        ObjC.Send(ObjC.Send(_item, "button"), "performClick:", 0);
        ObjC.Send(_item, "setMenu:", 0);
    }

    internal void OnMenuItemClicked(nint menuItem) => Sink.OnMenuItemClicked((int)ObjC.Send(menuItem, "tag"));

    /// <summary>The status item (for tests).</summary>
    internal nint StatusItem => _item;

    /// <summary>The menu of the icon (for tests), or 0.</summary>
    internal nint Menu => _menu;

    public void Dispose()
    {
        if (_item == 0)
        {
            return;
        }

        using AutoreleasePool pool = new();
        MacClasses.StatusIcons.Remove(_handler);
        ObjC.Send(ObjC.Send(ObjC.Class("NSStatusBar"), "systemStatusBar"), "removeStatusItem:", _item);
        ObjC.Release(_item);
        ObjC.Release(_menu);
        ObjC.Release(_handler);
        _item = 0;
        _menu = 0;
        _handler = 0;
    }
}
