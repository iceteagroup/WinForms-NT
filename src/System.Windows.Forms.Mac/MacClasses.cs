// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The Objective-C classes the backend registers at run time: <c>WinFormsNTWindow</c> (an <c>NSWindow</c> that is its
///  own delegate), <c>WinFormsNTView</c> (an <c>NSView</c> that takes the mouse and keyboard events and implements
///  <c>NSTextInputClient</c> and the file drop destination) and <c>WinFormsNTAppDelegate</c>. Their methods find the
///  <see cref="MacWindow"/> of the receiver; an exception goes to <see cref="MacPlatform.Fail"/> (it cannot unwind
///  through AppKit).
/// </summary>
internal static unsafe class MacClasses
{
    private const string Range = "{_NSRange=QQ}";
    private const string Rect = "{CGRect={CGPoint=dd}{CGSize=dd}}";
    private const string Point = "{CGPoint=dd}";

    private static bool s_registered;

    public static nint WindowClass { get; private set; }

    public static nint ViewClass { get; private set; }

    public static nint AppDelegateClass { get; private set; }

    public static nint StatusHandlerClass { get; private set; }

    /// <summary>The notification icon of each status item handler.</summary>
    public static Dictionary<nint, MacNotifyIcon> StatusIcons { get; } = [];

    /// <summary>The managed window of each <c>NSWindow</c>.</summary>
    public static Dictionary<nint, MacWindow> Windows { get; } = [];

    /// <summary>The managed window of each content view.</summary>
    public static Dictionary<nint, MacWindow> Views { get; } = [];

    public static void Register()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        string b = ObjC.BoolEncoding;

        // The window.
        nint window = ObjC.AllocateClassPair(ObjC.Class("NSWindow"), "WinFormsNTWindow", 0);
        ObjC.AddMethod(window, "canBecomeKeyWindow", (nint)(delegate* unmanaged<nint, nint, byte>)&CanBecomeKey, b + "@:");
        ObjC.AddMethod(window, "canBecomeMainWindow", (nint)(delegate* unmanaged<nint, nint, byte>)&CanBecomeKey, b + "@:");
        ObjC.AddMethod(window, "windowDidMove:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&FrameChanged, "v@:@");
        ObjC.AddMethod(window, "windowDidResize:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&FrameChanged, "v@:@");
        ObjC.AddMethod(window, "windowDidBecomeKey:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&BecameKey, "v@:@");
        ObjC.AddMethod(window, "windowDidResignKey:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&ResignedKey, "v@:@");
        ObjC.AddMethod(window, "windowDidMiniaturize:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Miniaturized, "v@:@");
        ObjC.AddMethod(window, "windowDidDeminiaturize:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Deminiaturized, "v@:@");
        ObjC.AddMethod(window, "windowDidChangeBackingProperties:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&BackingChanged, "v@:@");
        ObjC.AddMethod(window, "windowDidChangeOcclusionState:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OcclusionChanged, "v@:@");
        ObjC.AddMethod(window, "windowShouldClose:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&ShouldClose, b + "@:@");
        // WINFORMS_NT_UNCONSTRAINED=1: AppKit does not move or shrink a window to make it fit its screen (it does so for
        // titled windows, and when a window is ordered front): the frame asked is the frame used, even when it is
        // larger than the screen (screenshots of a fixed size on a machine with a small display).
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_UNCONSTRAINED") is "1" or "true")
        {
            ObjC.AddMethod(window, "constrainFrameRect:toScreen:", (nint)(delegate* unmanaged<nint, nint, CGRect, nint, CGRect>)&UnconstrainedFrame, Rect + "@:" + Rect + "@");
        }

        ObjC.AddProtocol(window, ObjC.GetProtocol("NSWindowDelegate"));
        ObjC.RegisterClassPair(window);
        WindowClass = window;

        // The content view.
        nint view = ObjC.AllocateClassPair(ObjC.Class("NSView"), "WinFormsNTView", 0);
        ObjC.AddMethod(view, "acceptsFirstResponder", (nint)(delegate* unmanaged<nint, nint, byte>)&Yes, b + "@:");
        ObjC.AddMethod(view, "acceptsFirstMouse:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&YesWithArgument, b + "@:@");
        ObjC.AddMethod(view, "wantsUpdateLayer", (nint)(delegate* unmanaged<nint, nint, byte>)&Yes, b + "@:");
        ObjC.AddMethod(view, "updateLayer", (nint)(delegate* unmanaged<nint, nint, void>)&UpdateLayer, "v@:");
        ObjC.AddMethod(view, "mouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&LeftDown, "v@:@");
        ObjC.AddMethod(view, "mouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&LeftUp, "v@:@");
        ObjC.AddMethod(view, "rightMouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&RightDown, "v@:@");
        ObjC.AddMethod(view, "rightMouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&RightUp, "v@:@");
        ObjC.AddMethod(view, "otherMouseDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OtherDown, "v@:@");
        ObjC.AddMethod(view, "otherMouseUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OtherUp, "v@:@");
        ObjC.AddMethod(view, "mouseMoved:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Moved, "v@:@");
        ObjC.AddMethod(view, "mouseDragged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Moved, "v@:@");
        ObjC.AddMethod(view, "rightMouseDragged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Moved, "v@:@");
        ObjC.AddMethod(view, "otherMouseDragged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Moved, "v@:@");
        ObjC.AddMethod(view, "mouseEntered:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Entered, "v@:@");
        ObjC.AddMethod(view, "mouseExited:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Exited, "v@:@");
        ObjC.AddMethod(view, "cursorUpdate:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&CursorUpdate, "v@:@");
        ObjC.AddMethod(view, "scrollWheel:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&Wheel, "v@:@");
        ObjC.AddMethod(view, "keyDown:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&KeyDown, "v@:@");
        ObjC.AddMethod(view, "keyUp:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&KeyUp, "v@:@");
        ObjC.AddMethod(view, "flagsChanged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&FlagsChanged, "v@:@");

        // NSTextInputClient.
        ObjC.AddMethod(view, "insertText:replacementRange:", (nint)(delegate* unmanaged<nint, nint, nint, NSRange, void>)&InsertText, "v@:@" + Range);
        ObjC.AddMethod(view, "insertText:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&InsertTextLegacy, "v@:@");
        ObjC.AddMethod(view, "setMarkedText:selectedRange:replacementRange:", (nint)(delegate* unmanaged<nint, nint, nint, NSRange, NSRange, void>)&SetMarkedText, "v@:@" + Range + Range);
        ObjC.AddMethod(view, "unmarkText", (nint)(delegate* unmanaged<nint, nint, void>)&UnmarkText, "v@:");
        ObjC.AddMethod(view, "hasMarkedText", (nint)(delegate* unmanaged<nint, nint, byte>)&HasMarkedText, b + "@:");
        ObjC.AddMethod(view, "markedRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&MarkedRange, Range + "@:");
        ObjC.AddMethod(view, "selectedRange", (nint)(delegate* unmanaged<nint, nint, NSRange>)&SelectedRange, Range + "@:");
        ObjC.AddMethod(view, "validAttributesForMarkedText", (nint)(delegate* unmanaged<nint, nint, nint>)&ValidAttributes, "@@:");
        ObjC.AddMethod(view, "attributedSubstringForProposedRange:actualRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, nint, nint>)&AttributedSubstring, "@@:" + Range + "^" + Range);
        ObjC.AddMethod(view, "firstRectForCharacterRange:actualRange:", (nint)(delegate* unmanaged<nint, nint, NSRange, nint, CGRect>)&FirstRect, Rect + "@:" + Range + "^" + Range);
        ObjC.AddMethod(view, "characterIndexForPoint:", (nint)(delegate* unmanaged<nint, nint, CGPoint, nuint>)&CharacterIndex, "Q@:" + Point);
        ObjC.AddMethod(view, "doCommandBySelector:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&DoCommand, "v@::");
        ObjC.AddProtocol(view, ObjC.GetProtocol("NSTextInputClient"));

        // Drop destination (NSDraggingDestination) and drag source (NSDraggingSource).
        ObjC.AddMethod(view, "draggingEntered:", (nint)(delegate* unmanaged<nint, nint, nint, nuint>)&DragEntered, "Q@:@");
        ObjC.AddMethod(view, "draggingUpdated:", (nint)(delegate* unmanaged<nint, nint, nint, nuint>)&DragUpdated, "Q@:@");
        ObjC.AddMethod(view, "draggingExited:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&DragExited, "v@:@");
        ObjC.AddMethod(view, "draggingSession:sourceOperationMaskForDraggingContext:", (nint)(delegate* unmanaged<nint, nint, nint, nint, nuint>)&SourceOperationMask, "Q@:@q");
        ObjC.AddMethod(view, "draggingSession:endedAtPoint:operation:", (nint)(delegate* unmanaged<nint, nint, nint, CGPoint, nuint, void>)&SessionEnded, "v@:@" + Point + "Q");
        ObjC.AddMethod(view, "prepareForDragOperation:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&YesWithArgument, b + "@:@");
        ObjC.AddMethod(view, "performDragOperation:", (nint)(delegate* unmanaged<nint, nint, nint, byte>)&PerformDrop, b + "@:@");
        ObjC.RegisterClassPair(view);
        ViewClass = view;
        MacAccessibility.Register(view);

        // The application delegate: Quit asks the windows to close.
        nint appDelegate = ObjC.AllocateClassPair(ObjC.Class("NSObject"), "WinFormsNTAppDelegate", 0);
        ObjC.AddMethod(appDelegate, "applicationShouldTerminate:", (nint)(delegate* unmanaged<nint, nint, nint, nuint>)&ShouldTerminate, "Q@:@");
        ObjC.AddMethod(appDelegate, "applicationDidBecomeActive:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&BecameActive, "v@:@");
        ObjC.AddMethod(appDelegate, "localeChanged:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&LocaleChanged, "v@:@");
        ObjC.RegisterClassPair(appDelegate);
        AppDelegateClass = appDelegate;

        // The target of the status items (notification icons) and of their menu entries.
        nint statusHandler = ObjC.AllocateClassPair(ObjC.Class("NSObject"), "WinFormsNTStatusHandler", 0);
        ObjC.AddMethod(statusHandler, "statusItemClicked:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&StatusItemClicked, "v@:@");
        ObjC.AddMethod(statusHandler, "menuItemClicked:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&StatusMenuItemClicked, "v@:@");
        ObjC.RegisterClassPair(statusHandler);
        StatusHandlerClass = statusHandler;
    }

    private static void Run(Dictionary<nint, MacWindow> map, nint self, Action<MacWindow> action)
    {
        try
        {
            if (map.TryGetValue(self, out MacWindow? window) && !window.IsDisposed)
            {
                action(window);
            }
        }
        catch (Exception ex)
        {
            MacPlatform.Current?.Fail(ex);
        }
    }

    private static T Get<T>(Dictionary<nint, MacWindow> map, nint self, Func<MacWindow, T> func, T fallback)
    {
        try
        {
            return map.TryGetValue(self, out MacWindow? window) && !window.IsDisposed ? func(window) : fallback;
        }
        catch (Exception ex)
        {
            MacPlatform.Current?.Fail(ex);
            return fallback;
        }
    }

    // Window ------------------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static byte CanBecomeKey(nint self, nint sel) => Get(Windows, self, w => w.CanBecomeKey, false) ? (byte)1 : (byte)0;

    [UnmanagedCallersOnly]
    private static CGRect UnconstrainedFrame(nint self, nint sel, CGRect frame, nint screen) => frame;

    [UnmanagedCallersOnly]
    private static void FrameChanged(nint self, nint sel, nint notification) => Run(Windows, self, w => w.OnFrameChanged());

    [UnmanagedCallersOnly]
    private static void BecameKey(nint self, nint sel, nint notification) => Run(Windows, self, w => w.Sink.OnActivated(true));

    [UnmanagedCallersOnly]
    private static void ResignedKey(nint self, nint sel, nint notification) => Run(Windows, self, w => w.Sink.OnActivated(false));

    [UnmanagedCallersOnly]
    private static void Miniaturized(nint self, nint sel, nint notification) => Run(Windows, self, w => w.OnMiniaturized());

    [UnmanagedCallersOnly]
    private static void Deminiaturized(nint self, nint sel, nint notification) => Run(Windows, self, w => w.OnDeminiaturized());

    [UnmanagedCallersOnly]
    private static void BackingChanged(nint self, nint sel, nint notification) => Run(Windows, self, w => w.OnBackingChanged());

    [UnmanagedCallersOnly]
    private static byte ShouldClose(nint self, nint sel, nint sender)
    {
        // WinForms-NT closes the form (and disposes the window) itself.
        Run(Windows, self, w => w.Sink.OnCloseRequested());
        return 0;
    }

    [UnmanagedCallersOnly]
    private static void OcclusionChanged(nint self, nint sel, nint notification) => Run(Windows, self, w => w.OnOcclusionChanged());

    // View --------------------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static byte Yes(nint self, nint sel) => 1;

    [UnmanagedCallersOnly]
    private static byte YesWithArgument(nint self, nint sel, nint argument) => 1;

    [UnmanagedCallersOnly]
    private static void UpdateLayer(nint self, nint sel) => Run(Views, self, w => w.ApplyContents());

    [UnmanagedCallersOnly]
    private static void LeftDown(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnMouseDown(ev, MouseButtons.Left));

    [UnmanagedCallersOnly]
    private static void LeftUp(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnMouseUp(ev, MouseButtons.Left));

    [UnmanagedCallersOnly]
    private static void RightDown(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnMouseDown(ev, MouseButtons.Right));

    [UnmanagedCallersOnly]
    private static void RightUp(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnMouseUp(ev, MouseButtons.Right));

    [UnmanagedCallersOnly]
    private static void OtherDown(nint self, nint sel, nint ev)
        => Run(Views, self, w => w.OnMouseDown(ev, MacGeometry.OtherButton(ObjC.Send(ev, "buttonNumber"))));

    [UnmanagedCallersOnly]
    private static void OtherUp(nint self, nint sel, nint ev)
        => Run(Views, self, w => w.OnMouseUp(ev, MacGeometry.OtherButton(ObjC.Send(ev, "buttonNumber"))));

    [UnmanagedCallersOnly]
    private static void Moved(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnMouseMoved(ev));

    [UnmanagedCallersOnly]
    private static void Entered(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnMouseEntered());

    [UnmanagedCallersOnly]
    private static void Exited(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnMouseExited());

    [UnmanagedCallersOnly]
    private static void CursorUpdate(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnCursorUpdate());

    [UnmanagedCallersOnly]
    private static void Wheel(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnScrollWheel(ev));

    [UnmanagedCallersOnly]
    private static void KeyDown(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnKeyDown(ev));

    [UnmanagedCallersOnly]
    private static void KeyUp(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnKeyUp(ev));

    [UnmanagedCallersOnly]
    private static void FlagsChanged(nint self, nint sel, nint ev) => Run(Views, self, w => w.OnFlagsChanged(ev));

    // NSTextInputClient -----------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static void InsertText(nint self, nint sel, nint text, NSRange replacement) => Run(Views, self, w => w.InsertText(text));

    [UnmanagedCallersOnly]
    private static void InsertTextLegacy(nint self, nint sel, nint text) => Run(Views, self, w => w.InsertText(text));

    [UnmanagedCallersOnly]
    private static void SetMarkedText(nint self, nint sel, nint text, NSRange selected, NSRange replacement)
        => Run(Views, self, w => w.SetMarkedText(text, selected));

    [UnmanagedCallersOnly]
    private static void UnmarkText(nint self, nint sel) => Run(Views, self, w => w.UnmarkText());

    [UnmanagedCallersOnly]
    private static byte HasMarkedText(nint self, nint sel) => Get(Views, self, w => w.HasMarkedText, false) ? (byte)1 : (byte)0;

    [UnmanagedCallersOnly]
    private static NSRange MarkedRange(nint self, nint sel) => Get(Views, self, w => w.MarkedRange, new NSRange(NSRange.NotFound, 0));

    [UnmanagedCallersOnly]
    private static NSRange SelectedRange(nint self, nint sel) => new(0, 0);

    [UnmanagedCallersOnly]
    private static nint ValidAttributes(nint self, nint sel) => ObjC.Send(ObjC.Class("NSArray"), "array");

    [UnmanagedCallersOnly]
    private static nint AttributedSubstring(nint self, nint sel, NSRange range, nint actual) => 0;

    [UnmanagedCallersOnly]
    private static CGRect FirstRect(nint self, nint sel, NSRange range, nint actual)
    {
        if (actual != 0)
        {
            *(NSRange*)actual = range;
        }

        return Get(Views, self, w => w.CaretOnScreen(), default);
    }

    [UnmanagedCallersOnly]
    private static nuint CharacterIndex(nint self, nint sel, CGPoint point) => unchecked((nuint)NSRange.NotFound);

    /// <summary>Editing commands (insertNewline:, deleteBackward:...): the keys already went to WinForms-NT as key presses.</summary>
    [UnmanagedCallersOnly]
    private static void DoCommand(nint self, nint sel, nint command)
    {
    }

    // Drop destination ------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static nuint DragEntered(nint self, nint sel, nint info) => Get(Views, self, w => w.OnDraggingEntered(info), 0u);

    [UnmanagedCallersOnly]
    private static nuint DragUpdated(nint self, nint sel, nint info) => Get(Views, self, w => w.OnDraggingUpdated(info), 0u);

    [UnmanagedCallersOnly]
    private static void DragExited(nint self, nint sel, nint info) => Run(Views, self, w => w.OnDraggingExited());

    [UnmanagedCallersOnly]
    private static nuint SourceOperationMask(nint self, nint sel, nint session, nint context)
        => MacPlatform.Current?.DragOperationMask ?? 0;

    [UnmanagedCallersOnly]
    private static void SessionEnded(nint self, nint sel, nint session, CGPoint point, nuint operation)
        => MacPlatform.Current?.OnDragEnded(operation);

    [UnmanagedCallersOnly]
    private static byte PerformDrop(nint self, nint sel, nint info) => Get(Views, self, w => w.PerformDrop(info), false) ? (byte)1 : (byte)0;

    // Application -----------------------------------------------------------------------------------------------

    [UnmanagedCallersOnly]
    private static nuint ShouldTerminate(nint self, nint sel, nint app)
    {
        try
        {
            MacPlatform.Current?.OnQuitRequested();
        }
        catch (Exception ex)
        {
            MacPlatform.Current?.Fail(ex);
        }

        return 0; // NSTerminateCancel
    }

    [UnmanagedCallersOnly]
    private static void StatusItemClicked(nint self, nint sel, nint sender)
    {
        try
        {
            if (StatusIcons.TryGetValue(self, out MacNotifyIcon? icon))
            {
                icon.OnClicked();
            }
        }
        catch (Exception ex)
        {
            MacPlatform.Current?.Fail(ex);
        }
    }

    [UnmanagedCallersOnly]
    private static void StatusMenuItemClicked(nint self, nint sel, nint menuItem)
    {
        try
        {
            if (StatusIcons.TryGetValue(self, out MacNotifyIcon? icon))
            {
                icon.OnMenuItemClicked(menuItem);
            }
        }
        catch (Exception ex)
        {
            MacPlatform.Current?.Fail(ex);
        }
    }

    [UnmanagedCallersOnly]
    private static void BecameActive(nint self, nint sel, nint notification) => MacPlatform.Current?.InvalidateMetrics();

    /// <summary>NSCurrentLocaleDidChangeNotification: SystemEvents.UserPreferenceChanged (Locale).</summary>
    [UnmanagedCallersOnly]
    private static void LocaleChanged(nint self, nint sel, nint notification)
    {
        try
        {
            MacPlatform.ApplyUserCulture();
            System.Windows.Forms.Platform.PlatformEvents.OnUserPreferenceChanged(Microsoft.Win32.UserPreferenceCategory.Locale);
        }
        catch (Exception ex)
        {
            MacPlatform.Current?.Fail(ex);
        }
    }
}
