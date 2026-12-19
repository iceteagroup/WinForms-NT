// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The document a native keyboard edits (UITextInput on iOS): the text of the focused control's
///  <see cref="NTTextEngine"/> (the plain or the rich text engine) with the marked text of a composition at the caret,
///  and its geometry. The platform keeps a mirror of this document for the keyboard; these functions compute it from the
///  engine and map its indexes and rectangles back to the engine.
/// </summary>
/// <remarks>
///  <para>
///   Indexes are UTF-16 offsets in the engine's <see cref="NTTextEngine.InputText"/> (which has the indexes of its
///   text); while a composition is in progress the marked text is part of the document at the caret (the engine draws
///   it at the caret, outside of its text), so the indexes after it are shifted by its length.
///  </para>
/// </remarks>
internal static class NTTextInputDocument
{
    /// <summary>The control that edits text among the focused one, and its engine (null when it has none).</summary>
    internal static (Control? Control, NTTextEngine? Engine) Target(Control? focused) => focused switch
    {
        TextBoxBase box => (box, box.NTEngine),
        ComboBox combo when combo.DropDownStyle != ComboBoxStyle.DropDownList => (combo, combo.NTEditor),
        _ => (focused, null),
    };

    /// <summary>
    ///  The document of an engine. <paramref name="marked"/>, <paramref name="markedStart"/>, <paramref name="selectionStart"/>
    ///  and <paramref name="selectionLength"/> are the keyboard's current state: when the engine's composition is the
    ///  marked text the keyboard set, the marked text stays in the document at the caret with the keyboard's selection
    ///  in it; otherwise the document is the engine's text and selection.
    /// </summary>
    internal static (string Text, int SelectionStart, int SelectionLength, int MarkedStart, int MarkedLength) Snapshot(
        NTTextEngine engine, string marked, int markedStart, int selectionStart, int selectionLength)
    {
        string value = engine.InputText;
        string composition = engine.Composition;
        if (composition.Length > 0 && markedStart >= 0 && composition == marked)
        {
            int caret = Math.Clamp(engine.CaretIndex, 0, value.Length);
            int start = caret + Math.Clamp(selectionStart - markedStart, 0, composition.Length);
            int length = Math.Clamp(selectionLength, 0, composition.Length - (start - caret));
            return (value.Insert(caret, composition), start, length, caret, composition.Length);
        }

        return (value, engine.SelectionStart, engine.SelectionLength, -1, 0);
    }

    /// <summary>The engine index of a document index, and the x offset in the composition when it is in the marked text.</summary>
    internal static (int Index, float Offset) ToEngine(NTTextEngine engine, int index, int markedStart, int markedLength)
    {
        float offset = 0;
        if (markedStart >= 0)
        {
            if (index > markedStart + markedLength)
            {
                index -= markedLength;
            }
            else if (index >= markedStart)
            {
                offset = engine.MeasureComposition(index - markedStart);
                index = markedStart;
            }
        }

        return (Math.Clamp(index, 0, engine.TextLength), offset);
    }

    /// <summary>The document index of an engine index (after the marked text when it is past the caret).</summary>
    internal static int FromEngine(int index, int markedStart, int markedLength, int documentLength)
        => Math.Clamp(markedStart >= 0 && index > markedStart ? index + markedLength : index, 0, documentLength);

    /// <summary>The caret rectangle before document index <paramref name="index"/>, in the client coordinates of the control.</summary>
    internal static Rectangle CaretRectangle(NTTextEngine engine, int index, int markedStart, int markedLength)
    {
        (int engineIndex, float offset) = ToEngine(engine, index, markedStart, markedLength);
        Point position = engine.GetPositionFromIndex(engineIndex);
        return new Rectangle(position.X + (int)Math.Round(offset), position.Y, 2, engine.LineHeightAt(engineIndex));
    }

    /// <summary>The document index nearest to a client point.</summary>
    internal static int IndexAt(NTTextEngine engine, Point client, int markedStart, int markedLength, int documentLength)
        => FromEngine(engine.GetIndexFromPosition(client), markedStart, markedLength, documentLength);

    /// <summary>Text typed on a keyboard with the engine's line break for a new line (a multiline engine).</summary>
    internal static string WithLineBreaks(NTTextEngine? engine, string text)
        => engine is { Multiline: true } ? text.Replace("\r\n", "\n").Replace("\n", engine.InputLineBreak) : text;
}
