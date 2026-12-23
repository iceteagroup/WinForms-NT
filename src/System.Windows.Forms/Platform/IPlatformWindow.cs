// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  A top-level surface created by an <see cref="IPlatform"/>. WinForms-NT draws the whole surface, including the
///  form caption and borders, and hands it over with <see cref="Present"/>.
/// </summary>
public interface IPlatformWindow : IDisposable
{
    /// <summary>The bounds in screen coordinates. Setting them moves/resizes the surface.</summary>
    Rectangle Bounds { get; set; }

    /// <summary>
    ///  The ratio between surface pixels and logical units (1 on standard displays, 2 on most HiDPI displays, the
    ///  display density on Android). The controls work in logical units (bounds, input coordinates, the caret); the
    ///  surface passed to <see cref="Present"/> is the logical size multiplied by this scale (rounded up), painted
    ///  through a scale transform. Call <see cref="IPlatformWindowSink.OnScaleChanged"/> when it changes.
    /// </summary>
    float Scale { get; }

    string Title { get; set; }

    bool Visible { get; }

    FormWindowState WindowState { get; set; }

    bool TopMost { get; set; }

    /// <summary>Opacity from 0 (invisible) to 1 (opaque).</summary>
    double Opacity { get; set; }

    Size MinimumSize { get; set; }

    Size MaximumSize { get; set; }

    void Show(bool activate);

    void Hide();

    /// <summary>
    ///  Whether the system may play its own animation when the window is shown, hidden or destroyed (Win32: the DWM
    ///  transitions of the windows with a caption, which also animate their minimize and restore). WinForms-NT turns
    ///  them off while it plays a show animation or a close ghost of its own (the theme and Animator animations),
    ///  so that two animations do not play at once, and on again when its show animation ends. The default
    ///  implementation does nothing.
    /// </summary>
    bool SystemTransitionsEnabled
    {
        get => true;
        set { }
    }

    /// <summary>Brings the window to the front and gives it the keyboard focus.</summary>
    void Activate();

    /// <summary>
    ///  Copies <paramref name="dirty"/> (surface pixels) of <paramref name="surface"/> to the screen.
    ///  <paramref name="surface"/> is a 32bpp premultiplied-free ARGB bitmap the size of the window times
    ///  <see cref="Scale"/>.
    /// </summary>
    void Present(Bitmap surface, Rectangle dirty);

    /// <summary>Sets the window icon (task bar, switcher). <see langword="null"/> restores the default.</summary>
    void SetIcon(Bitmap? icon);

    /// <summary>Sets the mouse cursor shown while the mouse is over this window.</summary>
    void SetCursor(PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default);

    /// <summary>Keeps receiving mouse events while a button is pressed, even outside the window.</summary>
    void SetMouseCapture(bool capture);

    /// <summary>Starts receiving <see cref="IPlatformWindowSink.OnTextInput"/> (and IME composition) events.</summary>
    /// <param name="caret">The caret rectangle in window (logical) coordinates, used to place the IME candidate window.</param>
    void StartTextInput(Rectangle caret);

    void StopTextInput();

    /// <summary>
    ///  Commits the input method composition in progress (ImmNotifyIME NI_COMPOSITIONSTR CPS_COMPLETE): the platform
    ///  delivers the composed text with <see cref="IPlatformWindowSink.OnTextInput"/>, ends the composition
    ///  (<see cref="IPlatformWindowSink.OnTextComposition"/> with an empty text) and makes the input method forget it.
    ///  The default implementation does nothing.
    /// </summary>
    void CompleteComposition()
    {
    }

    /// <summary>
    ///  Tells whether the focused control of this window edits text (an editable <see cref="TextBox"/>, the edit field
    ///  of a <see cref="ComboBox"/>, a <see cref="NumericUpDown"/>, a DataGridView cell editor...). Called when such a
    ///  control gets or loses the focus and when its caret moves. Platforms with an on-screen keyboard show it while
    ///  <paramref name="editing"/> is <see langword="true"/> and keep <paramref name="caret"/> visible above it.
    ///  The default implementation does nothing (desktop platforms have a physical keyboard).
    /// </summary>
    /// <param name="editing">Whether text is being edited.</param>
    /// <param name="caret">The caret rectangle in window (logical) coordinates; empty when <paramref name="editing"/> is false.</param>
    void SetTextEditing(bool editing, Rectangle caret)
    {
    }

    /// <summary>
    ///  The kind of on-screen keyboard the focused text editor wants (number pad, e-mail, password, return key label,
    ///  autofill hint...). Called before <see cref="SetTextEditing"/> when a text editor gets the focus and when its
    ///  options change. The default implementation does nothing.
    /// </summary>
    void SetTextInputOptions(PlatformTextInputOptions options)
    {
    }

    /// <summary>
    ///  The native handle of the window (an HWND on Windows, an NSWindow on macOS, an X11 window id), or 0 when the
    ///  platform has none (the default). For interop only: WinForms-NT never uses it, and <see cref="Control.Handle"/>
    ///  stays a managed identifier. See <see cref="NativeWindowHandles.GetNativeWindowHandle(Control)"/>.
    /// </summary>
    nint NativeHandle => 0;

    /// <summary>
    ///  The accessibility bridge of the window (screen readers), or <see langword="null"/> when the platform has none
    ///  (the default). WinForms-NT gives it the accessibility tree of the window right after creating the window. See
    ///  <see cref="IPlatformAccessibility"/>.
    /// </summary>
    IPlatformAccessibility? Accessibility => null;

    /// <summary>
    ///  Whether the window is the surface of the application (<see cref="IPlatform.MainFormIsSurface"/>): set by
    ///  WinForms-NT on the window of the main form, right after creating it or when the main form changes. The platform
    ///  then gives the window the bounds of the surface at once (so that <see cref="Bounds"/> can be read back), keeps
    ///  them there (a request for other bounds is answered with <see cref="IPlatformWindowSink.OnBoundsChanged"/>, as a
    ///  window manager refuses a move), follows the surface's size, keeps the window below the others and ignores
    ///  <see cref="WindowState"/>. The default implementation does nothing.
    /// </summary>
    bool IsApplicationSurface
    {
        get => false;
        set
        {
        }
    }
}

/// <summary>
///  Receives the events of an <see cref="IPlatformWindow"/>. Implemented by WinForms-NT; all calls happen on the UI
///  thread, from inside <see cref="IPlatform.ProcessEvents"/>. Coordinates are in window logical units (surface
///  pixels divided by <see cref="IPlatformWindow.Scale"/>).
/// </summary>
public interface IPlatformWindowSink
{
    void OnMouseMove(Point location);

    /// <summary>A button was pressed. <paramref name="clicks"/> is 2 for a double click.</summary>
    void OnMouseDown(Point location, MouseButtons button, int clicks);

    void OnMouseUp(Point location, MouseButtons button);

    /// <summary>Wheel rotation in WHEEL_DELTA units (120 per notch); positive is away from the user / to the right.</summary>
    void OnMouseWheel(Point location, int deltaX, int deltaY);

    void OnMouseLeave();

    /// <summary>A key went down. <paramref name="keyData"/> carries the key code and the modifiers.</summary>
    void OnKeyDown(Keys keyData, bool repeat);

    void OnKeyUp(Keys keyData);

    /// <summary>Committed text input (after keyboard layout and IME processing).</summary>
    void OnTextInput(string text);

    /// <summary>IME composition in progress (empty when it ends).</summary>
    void OnTextComposition(string text, int cursor, int selectionLength);

    /// <summary>The window moved, by the user or the window manager. <paramref name="bounds"/> is in screen coordinates.</summary>
    void OnBoundsChanged(Rectangle bounds);

    void OnWindowStateChanged(FormWindowState state);

    /// <summary>
    ///  The window was shown or hidden from outside WinForms-NT (a native call on its handle), not by
    ///  <see cref="IPlatformWindow.Show"/> or <see cref="IPlatformWindow.Hide"/>. <see cref="IPlatformWindow.Visible"/>
    ///  has the new value already.
    /// </summary>
    void OnVisibilityChanged(bool visible)
    {
    }

    /// <summary>The window gained or lost the activation (keyboard focus).</summary>
    void OnActivated(bool active);

    /// <summary>The user asked to close the window. Return <see langword="false"/> to keep it open.</summary>
    bool OnCloseRequested();

    /// <summary>The surface content was lost and must be presented again.</summary>
    void OnExposed();

    /// <summary>The <see cref="IPlatformWindow.Scale"/> changed (moved to another monitor).</summary>
    void OnScaleChanged(float scale);

    /// <summary>Which part of the window <paramref name="location"/> is in, used by the platform to move and resize undecorated windows.</summary>
    PlatformHitTest HitTest(Point location);

    /// <summary>Files dropped from outside the application.</summary>
    void OnFilesDropped(Point location, string[] files);
}

/// <summary>The clipboard as seen by WinForms-NT. Formats are DataFormats names (text, unicode text, bitmap...).</summary>
public interface IPlatformClipboard
{
    /// <summary>
    ///  Replaces the clipboard content with all the formats of <paramref name="content"/> at once. The default
    ///  implementation publishes the image (<see cref="SetImage"/>) and the text (<see cref="SetText"/>), or clears
    ///  the clipboard when there is neither.
    /// </summary>
    void SetContent(PlatformDataContent content)
    {
        if (content.Png is null && content.Text is null)
        {
            Clear();
            return;
        }

        if (content.Png is not null)
        {
            SetImage(content.Png);
        }

        if (content.Text is not null)
        {
            SetText(content.Text);
        }
    }

    /// <summary>Gets the file paths on the clipboard (CF_HDROP), or <see langword="null"/>. Defaults to <see langword="null"/>.</summary>
    IReadOnlyList<string>? GetFileDropList() => null;

    /// <summary>Gets the HTML clipboard format (the CF_HTML text with its header), or <see langword="null"/>.</summary>
    string? GetHtml() => null;

    /// <summary>Gets the rich text format, or <see langword="null"/>.</summary>
    string? GetRtf() => null;

    /// <summary>
    ///  Whether the clipboard still holds what this application published last (<see langword="null"/> when the platform
    ///  cannot tell: WinForms-NT then compares the text and image).
    /// </summary>
    bool? IsOwnedByApplication => null;

    /// <summary>Gets text, or <see langword="null"/> when there is none.</summary>
    string? GetText();

    void SetText(string text);

    bool ContainsText();

    /// <summary>Gets an image (encoded as PNG by backends), or <see langword="null"/>.</summary>
    byte[]? GetImage();

    void SetImage(byte[] png);

    void Clear();
}

/// <summary>
///  The formats of a clipboard or drag and drop content that WinForms-NT exchanges with other applications. Every
///  member is optional.
/// </summary>
public sealed class PlatformDataContent
{
    /// <summary>Unicode text (<see cref="DataFormats.UnicodeText"/>).</summary>
    public string? Text { get; init; }

    /// <summary>An image encoded as PNG (<see cref="DataFormats.Bitmap"/>).</summary>
    public byte[]? Png { get; init; }

    /// <summary>File paths (<see cref="DataFormats.FileDrop"/>).</summary>
    public IReadOnlyList<string>? Files { get; init; }

    /// <summary>The HTML clipboard format, header included (<see cref="DataFormats.Html"/>).</summary>
    public string? Html { get; init; }

    /// <summary>Rich text (<see cref="DataFormats.Rtf"/>).</summary>
    public string? Rtf { get; init; }

    /// <summary>
    ///  Whether the data is not available yet: the members only announce the formats of a drag, with empty values
    ///  (empty text, an empty image, an empty file list). Android and iOS give the data of a drag from another
    ///  application only when it is dropped; <see cref="IPlatformDropTarget.OnDragDrop"/> then gets the data.
    /// </summary>
    public bool IsPending { get; init; }

    /// <summary>Whether no format is present.</summary>
    public bool IsEmpty => Text is null && Png is null && Files is null && Html is null && Rtf is null;
}

/// <summary>
///  Optional platform capability (<see cref="IPlatform.DragSource"/>): runs a drag and drop operation with the
///  platform's drag loop, so that other applications can be drop targets.
/// </summary>
public interface IPlatformDragSource
{
    /// <summary>
    ///  Runs a drag operation until the mouse button is released or the drag is canceled, and returns the effect
    ///  chosen by the drop target (<see cref="DragDropEffects.None"/> when canceled). The windows of the application
    ///  are drop targets during the drag too: their <see cref="IPlatformDropTarget"/> methods are called.
    /// </summary>
    /// <param name="data">What other applications see.</param>
    /// <param name="allowedEffects">The effects the source allows.</param>
    /// <param name="giveFeedback">
    ///  Called when the effect under the mouse changes; returns whether the platform shows its default cursors.
    /// </param>
    DragDropEffects DoDragDrop(PlatformDataContent data, DragDropEffects allowedEffects, Func<DragDropEffects, bool>? giveFeedback);
}

/// <summary>
///  Implemented by the window sinks of WinForms-NT (next to <see cref="IPlatformWindowSink"/>) for platforms with
///  native drag and drop: a drag from another application (or from this one, through
///  <see cref="IPlatformDragSource"/>) moves over the window. Locations are in window logical units.
/// </summary>
public interface IPlatformDropTarget
{
    /// <summary>The drag entered or moved over the window. Returns the effect the control under the mouse accepts.</summary>
    /// <param name="keyState">The mouse buttons and modifier keys, as in <see cref="DragEventArgs.KeyState"/>.</param>
    DragDropEffects OnDragOver(Point location, PlatformDataContent data, int keyState, DragDropEffects allowedEffects);

    /// <summary>The drag left the window or was canceled.</summary>
    void OnDragLeave();

    /// <summary>The data was dropped. Returns the effect performed.</summary>
    DragDropEffects OnDragDrop(Point location, PlatformDataContent data, int keyState, DragDropEffects allowedEffects);
}

/// <summary>Access to the native windows behind WinForms-NT top-level controls, for interop with native code.</summary>
public static class NativeWindowHandles
{
    /// <summary>
    ///  Returns the native handle (an HWND with the Win32 and SDL backends on Windows) of the top-level window that
    ///  shows <paramref name="control"/>, or 0 when the control is not shown or the platform has no native windows.
    ///  Unlike <see cref="Control.Handle"/> (a managed identifier), the handle can be passed to native APIs; it changes
    ///  when the window is recreated.
    /// </summary>
    public static nint GetNativeWindowHandle(this Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTTopLevel?.Window.NativeHandle ?? 0;
    }
}
