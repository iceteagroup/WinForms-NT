// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The smoke run of the keyboard's text input (UITextInput): an input method composition (marked text, as the Japanese
///  and Chinese keyboards send it) shown underlined and committed, a candidate committed while composing, an
///  auto-correction (replaceRange), the caret rectangle UIKit gets, and the system edit menu (long press, select all,
///  copy, paste, cut). The marked text is fed through the view's UITextInput methods (the simulator's keyboard cannot be
///  typed on from a script); the Japanese keyboard is shown when the simulator has it (enabled by the CI script).
/// </summary>
internal static class TextInputSmoke
{
    internal static async Task RunAsync(Form main, TextBox box)
    {
        Smoke.Log($"keyboards: {string.Join(", ", Smoke.Platform.KeyboardLanguages)}; current {Smoke.Platform.CurrentKeyboardLanguage}");
        if (Smoke.Platform.KeyboardLanguages.Any(l => l.StartsWith("ja", StringComparison.Ordinal)))
        {
            Smoke.Platform.PreferredKeyboardLanguage = "ja";
            await Smoke.Delay(800);
            Smoke.Log($"keyboard shown: {Smoke.Platform.CurrentKeyboardLanguage}");
        }

        box.Text = string.Empty;
        await Smoke.Delay(300);

        // Composition: kana while typing (cursor at the end), then the conversion with its target clause selected.
        Smoke.Platform.SimulateMarkedText("にほんご", 4);
        await Smoke.Delay(300);
        var state = Smoke.Platform.TextInputState;
        Smoke.Log($"marked text: document \"{state.Text}\", marked {state.MarkedStart}+{state.MarkedLength}, selection {state.SelectionStart}+{state.SelectionLength}, box \"{box.Text}\"");
        Smoke.Check(box.Text.Length == 0, $"the marked text reached the text before it was committed: \"{box.Text}\"");
        Smoke.Check(state.Text == "にほんご" && state.MarkedStart == 0 && state.MarkedLength == 4, "the keyboard's document does not hold the marked text");
        RectangleF caret = Smoke.Platform.TextInputCaretRect(4);
        Rectangle bounds = box.RectangleToScreen(box.ClientRectangle);
        Smoke.Log($"caret rect after the marked text: {caret}; text box {bounds}");
        Smoke.Check(caret.Height > 0 && bounds.Contains(Point.Round(new PointF(caret.X, caret.Y + caret.Height / 2))), "the caret rectangle given to UIKit is not in the text box");
        await Smoke.Shot("ime-composition");

        Smoke.Platform.SimulateMarkedText("日本語", 0, 3);
        await Smoke.Delay(300);
        await Smoke.Shot("ime-conversion");

        Smoke.Platform.SimulateUnmarkText();
        await Smoke.Delay(400);
        Smoke.Check(box.Text == "日本語", $"committed composition: \"{box.Text}\"");
        state = Smoke.Platform.TextInputState;
        Smoke.Check(state.MarkedStart < 0 && state.SelectionStart == 3, $"after the commit: marked {state.MarkedStart}, caret {state.SelectionStart}");

        // Chinese pinyin: the candidate is committed with insertText while the pinyin is marked.
        Smoke.Platform.SimulateMarkedText("ni hao", 6);
        await Smoke.Delay(200);
        Smoke.Platform.SimulateTyping("你好");
        await Smoke.Delay(400);
        Smoke.Check(box.Text == "日本語你好", $"pinyin candidate: \"{box.Text}\"");

        // A composition cancelled by the keyboard (empty marked text) leaves the text alone.
        Smoke.Platform.SimulateMarkedText("ㅎ", 1);
        await Smoke.Delay(200);
        Smoke.Platform.SimulateMarkedText(string.Empty, 0);
        await Smoke.Delay(300);
        Smoke.Check(box.Text == "日本語你好", $"cancelled composition: \"{box.Text}\"");
        await Smoke.Shot("ime-committed");

        // Auto-correction: the keyboard replaces "teh" with "the" after the space was typed; the caret stays after it.
        Smoke.Platform.PreferredKeyboardLanguage = null;
        Smoke.Platform.SimulateTyping(" teh ");
        await Smoke.Delay(400);
        int start = box.Text.Length - 4;
        Smoke.Platform.SimulateReplaceText(start, start + 3, "the");
        await Smoke.Delay(400);
        Smoke.Platform.SimulateTyping("end");
        await Smoke.Delay(400);
        Smoke.Log($"auto-correction: \"{box.Text}\", caret {box.SelectionStart}");
        Smoke.Check(box.Text == "日本語你好 the end", $"auto-correction: \"{box.Text}\"");

        // Delete key through the document (deleteBackward).
        Smoke.Platform.SimulateDeleteBackward(3);
        await Smoke.Delay(400);
        Smoke.Check(box.Text == "日本語你好 the ", $"delete key: \"{box.Text}\"");
        state = Smoke.Platform.TextInputState;
        Smoke.Check(state.Text == box.Text && state.SelectionStart == box.SelectionStart, $"the document does not follow the text box: \"{state.Text}\" caret {state.SelectionStart}");

        // The program changes the text: the document follows (the keyboard is told through its input delegate).
        box.Text = "Edit menu";
        box.Select(box.TextLength, 0);
        await Smoke.Delay(500);
        state = Smoke.Platform.TextInputState;
        Smoke.Check(state.Text == "Edit menu" && state.SelectionStart == 9, $"after a change by the program: \"{state.Text}\" caret {state.SelectionStart}");

        // The edit menu: a long press in the text box (the real gesture path), then its actions.
        await Smoke.Tap(box, hold: 700);
        bool menu = await Smoke.WaitFor(() => Smoke.Platform.IsEditMenuVisible, 3000);
        Smoke.Log($"edit menu after a long press: {menu}");
        Smoke.Check(menu, "a long press in the text box did not show the edit menu");
        await Smoke.Delay(600);
        await Smoke.SystemShot("edit-menu");
        Smoke.Platform.HideEditMenu();

        Smoke.Check(Smoke.Platform.PerformEditAction("selectAll:"), "Select All is not offered");
        await Smoke.Delay(300);
        Smoke.Check(box.SelectionLength == box.TextLength, "Select All did not select the text");
        Smoke.Platform.ShowEditMenu(Smoke.Center(box));
        await Smoke.WaitFor(() => Smoke.Platform.IsEditMenuVisible, 3000);
        await Smoke.Delay(600);
        await Smoke.SystemShot("edit-menu-selection");
        Smoke.Platform.HideEditMenu();

        Smoke.Check(Smoke.Platform.PerformEditAction("copy:"), "Copy is not offered for a selection");
        await Smoke.Delay(300);
        Smoke.Check(Clipboard.GetText() == "Edit menu", $"copy: clipboard \"{Clipboard.GetText()}\"");
        box.Select(box.TextLength, 0);
        await Smoke.Delay(200);
        Smoke.Check(Smoke.Platform.PerformEditAction("paste:"), "Paste is not offered");
        await Smoke.Delay(300);
        Smoke.Check(box.Text == "Edit menuEdit menu", $"paste: \"{box.Text}\"");
        Smoke.Platform.PerformEditAction("selectAll:");
        await Smoke.Delay(200);
        Smoke.Check(Smoke.Platform.PerformEditAction("cut:"), "Cut is not offered for a selection");
        await Smoke.Delay(300);
        Smoke.Check(box.Text.Length == 0 && Clipboard.GetText() == "Edit menuEdit menu", $"cut: \"{box.Text}\", clipboard \"{Clipboard.GetText()}\"");
        Smoke.Log($"edit menu actions: select all, copy, paste, cut OK");
    }
}
