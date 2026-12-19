// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  The text box that has the focus, as a browser mirrors it (<see cref="IPlatformTextMirror"/>): its text area in window
///  coordinates, the text, the selection, the font, the scroll offsets of the text (pixels) and the number of edits and
///  selections the platform reported that WinForms-NT has applied (<paramref name="Ack"/>: the page keeps its own text
///  while its later changes are on their way).
/// </summary>
internal sealed record PlatformTextMirror(
    Rectangle Area,
    string Text,
    int SelectionStart,
    int SelectionEnd,
    bool Backward,
    bool Multiline,
    bool WordWrap,
    bool ReadOnly,
    bool RightToLeft,
    string FontFamily,
    float FontSize,
    int LineHeight,
    int ScrollX,
    int ScrollY,
    int Ack)
{
    /// <summary>
    ///  The numbers the page takes (winforms-nt.js, setTextMirror): active, x, y, width, height, selection start and end,
    ///  backward, multiline, word wrap, read-only, right to left, font size, line height, scroll x and y, ack. Null: none.
    /// </summary>
    internal static double[] ToValues(PlatformTextMirror? mirror) => mirror is null
        ? [0]
        : [
            1, mirror.Area.X, mirror.Area.Y, mirror.Area.Width, mirror.Area.Height, mirror.SelectionStart, mirror.SelectionEnd,
            mirror.Backward ? 1 : 0, mirror.Multiline ? 1 : 0, mirror.WordWrap ? 1 : 0, mirror.ReadOnly ? 1 : 0, mirror.RightToLeft ? 1 : 0,
            mirror.FontSize, mirror.LineHeight, mirror.ScrollX, mirror.ScrollY, mirror.Ack,
        ];
}

/// <summary>
///  A window of a browser backend (WebAssembly, remote) that puts an invisible text field over the focused text box on a
///  phone or tablet (<see cref="NativeUI.TextSelection"/>): the browser's own selection handles and edit menu work on it,
///  and its edits and selection come back through <see cref="IPlatformTextMirrorSink"/>.
/// </summary>
internal interface IPlatformTextMirror
{
    /// <summary>Shows the field over the text box, or removes it (null).</summary>
    void SetTextMirror(PlatformTextMirror? mirror);
}

/// <summary>What the browser's text field reports (the window sink of the focused text box).</summary>
internal interface IPlatformTextMirrorSink
{
    /// <summary>The user replaced the text from <paramref name="start"/> to <paramref name="end"/> with <paramref name="text"/>.</summary>
    void OnTextMirrorEdit(int start, int end, string text);

    /// <summary>The user selected from <paramref name="anchor"/> to <paramref name="caret"/>.</summary>
    void OnTextMirrorSelect(int anchor, int caret);

    /// <summary>The user scrolled the field to these offsets (pixels).</summary>
    void OnTextMirrorScroll(int x, int y);
}
