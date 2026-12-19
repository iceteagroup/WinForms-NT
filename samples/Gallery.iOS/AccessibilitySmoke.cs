// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform.iOS;
using Foundation;
using ObjCRuntime;
using UIKit;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The smoke run of the UIAccessibility bridge: the accessibility elements VoiceOver reads from the WinForms view (their
///  labels, values, traits and frames), and a double tap (accessibilityActivate) on the "Say hello" button, which opens
///  the message box whose text is then read from the elements.
/// </summary>
internal static class AccessibilitySmoke
{
    private static UIAccessibilityElement[] Elements()
    {
        WinFormsView? view = ((UIApplication.SharedApplication.Delegate as WinFormsApplicationDelegate)?.Window?.RootViewController as WinFormsViewController)?.WinFormsView;
        return view is null ? [] : NSArray.FromArray<UIAccessibilityElement>(view.AccessibilityElementsArray());
    }

    // accessibilityActivate returns a BOOL (NSObject.PerformSelector would read it as an object).
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern byte SendBool(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendInteger(IntPtr receiver, IntPtr selector, nint value);

    private static bool Has(UIAccessibilityElement element, UIAccessibilityTrait trait) => ((ulong)element.AccessibilityTraits & (ulong)trait) != 0;

    internal static async Task RunAsync(Form main)
    {
        UIAccessibilityElement[] elements = Elements();
        Smoke.Log($"accessibility elements: {elements.Length}");
        foreach (UIAccessibilityElement e in elements.Take(40))
        {
            Smoke.Log($"  \"{e.AccessibilityLabel}\" value \"{e.AccessibilityValue}\" traits {e.AccessibilityTraits} frame {e.AccessibilityFrame}");
        }

        Smoke.Check(elements.Length > 5, $"the view has {elements.Length} accessibility elements");
        UIAccessibilityElement? hello = elements.FirstOrDefault(e => e.AccessibilityLabel == "Say hello");
        Smoke.Check(hello is not null && Has(hello, UIAccessibilityTrait.Button), "no \"Say hello\" element with the button trait");
        Smoke.Check(hello is null || hello.AccessibilityFrame.Width > 0, "the \"Say hello\" element has no frame");
        TextBox name = Smoke.All(main).OfType<TextBox>().First(t => t.PlaceholderText == "Tap to type");
        UIAccessibilityElement? nameElement = elements.FirstOrDefault(e => e.AccessibilityLabel == "Your name:" && !Has(e, UIAccessibilityTrait.StaticText));
        Smoke.Check(nameElement is not null && nameElement.AccessibilityValue == name.Text, $"the name box element: value \"{nameElement?.AccessibilityValue}\", text \"{name.Text}\"");

        if (hello is null)
        {
            return;
        }

        // A double tap of VoiceOver: the button opens the message box, whose text VoiceOver reads.
        bool activated = SendBool(hello.Handle, Selector.GetHandle("accessibilityActivate")) != 0;
        Smoke.Check(activated, "accessibilityActivate on \"Say hello\" returned NO");
        bool opened = await Smoke.WaitFor(() => System.Windows.Forms.Application.OpenForms.Count > 1, 3000);
        Smoke.Check(opened, "accessibilityActivate on \"Say hello\" did not open the message box");
        await Smoke.Delay(300);
        UIAccessibilityElement[] dialogElements = Elements();
        Smoke.Log($"message box elements: {string.Join(", ", dialogElements.Select(e => $"\"{e.AccessibilityLabel}\""))}");
        Smoke.Check(dialogElements.Any(e => e.AccessibilityLabel?.StartsWith("Hello,", StringComparison.Ordinal) == true), "the message box text is not an accessibility element");
        Smoke.Check(dialogElements.Any(e => e.AccessibilityLabel == "OK" && Has(e, UIAccessibilityTrait.Button)), "the OK button of the message box is not an element");
        Smoke.Check(!dialogElements.Any(e => e.AccessibilityLabel == "Say hello"), "the form under the message box is still read");
        Form? dialog = System.Windows.Forms.Application.OpenForms.Cast<Form>().LastOrDefault(f => f != main);
        dialog?.Close();
        await Smoke.Delay(300);

        await CheckTextAndGridAsync(main);
    }

    /// <summary>
    ///  The multi-line notes box read line by line (UIAccessibilityReadingContent) and the cells of the grid, with their
    ///  row and column in the hint (the rows themselves are not elements).
    /// </summary>
    private static async Task CheckTextAndGridAsync(Form main)
    {
        TextBox notes = Smoke.All(main).OfType<TextBox>().First(t => t.Multiline);
        if (notes.Parent is ScrollableControl notesScroller)
        {
            notesScroller.ScrollControlIntoView(notes);
        }

        await Smoke.Delay(400);
        UIAccessibilityElement? notesElement = Elements().FirstOrDefault(e => e.AccessibilityValue?.StartsWith("Notes (multiline)", StringComparison.Ordinal) == true);
        Smoke.Check(notesElement is not null, "the notes box is not an accessibility element");
        if (notesElement is not null)
        {
            Selector content = new("accessibilityContentForLineNumber:");
            Smoke.Check(notesElement.RespondsToSelector(content), "the notes element does not answer accessibilityContentForLineNumber:");
            NSString? line = Runtime.GetNSObject<NSString>(SendInteger(notesElement.Handle, content.Handle, 0));
            Smoke.Log($"notes line 0: \"{line}\"");
            Smoke.Check(line?.ToString() == "Notes (multiline): drag to scroll.", $"line 0 of the notes box is \"{line}\"");
            NSString? page = Runtime.GetNSObject<NSString>(SendIntPtr(notesElement.Handle, Selector.GetHandle("accessibilityPageContent")));
            Smoke.Check(page?.ToString().StartsWith("Notes (multiline)", StringComparison.Ordinal) == true, "the page content of the notes box");

            // VoiceOver's rotor by character and word: the element's text input responder (UITextInput over the text)
            // moves the caret of the text box; the textual context and the attributed value.
            IUITextInput? input = notesElement.GetAccessibilityTextInputResponder();
            Smoke.Check(input is not null, "the notes element has no accessibilityTextInputResponder");
            if (input is not null)
            {
                UITextPosition? position = input.GetPosition(input.BeginningOfDocument, 6);
                input.SelectedTextRange = position is null ? null : input.GetTextRange(position, position);
                await Smoke.Delay(300);
                Smoke.Log($"notes caret after the text input moved it: {notes.SelectionStart}");
                Smoke.Check(notes.SelectionStart == 6 && notes.SelectionLength == 0, $"the text input did not move the caret ({notes.SelectionStart})");
                UITextRange? word = input.GetTextRange(input.BeginningOfDocument, input.GetPosition(input.BeginningOfDocument, 5)!);
                Smoke.Check(word is not null && input.TextInRange(word) == "Notes", $"textInRange: \"{(word is null ? null : input.TextInRange(word))}\"");
            }

            Smoke.Check(notesElement.AccessibilityTextualContext == UIAccessibilityTextualContext.WordProcessing.GetConstant()?.ToString(),
                $"textual context \"{notesElement.AccessibilityTextualContext}\"");
            NSAttributedString? attributed = Runtime.GetNSObject<NSAttributedString>(SendIntPtr(notesElement.Handle, Selector.GetHandle("accessibilityAttributedValue")));
            Smoke.Check(attributed?.Value == notesElement.AccessibilityValue, "the attributed value is not the value");
        }

        DataGridView grid = Smoke.All(main).OfType<DataGridView>().First();
        if (grid.Parent is ScrollableControl gridScroller)
        {
            gridScroller.ScrollControlIntoView(grid);
        }

        await Smoke.Delay(400);
        UIAccessibilityElement[] elements = Elements();
        UIAccessibilityElement? grace = elements.FirstOrDefault(e => e.AccessibilityValue == "Grace");
        Smoke.Log($"grid cell: \"{grace?.AccessibilityLabel}\" value \"{grace?.AccessibilityValue}\" hint \"{grace?.AccessibilityHint}\"");
        Smoke.Check(grace is not null, "the grid cell 'Grace' is not an element");
        Smoke.Check(grace?.AccessibilityHint?.Contains("row 2", StringComparison.Ordinal) == true, $"the cell hint has no row: \"{grace?.AccessibilityHint}\"");
        Smoke.Check(!elements.Any(e => e.AccessibilityLabel == "Row 2"), "a grid row is an element (its cells are)");
    }

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendIntPtr(IntPtr receiver, IntPtr selector);
}
