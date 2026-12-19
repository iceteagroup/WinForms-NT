// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Cocoa;
using System.Windows.Forms.Platform.Mac;

namespace MacSmoke;

internal static unsafe class Program
{
    private static int s_failures;
    private static MacPlatform s_platform = null!;

    private static void Check(string name, bool ok, string detail = "")
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? $": {detail}" : string.Empty)}");
        if (!ok)
        {
            s_failures++;
        }
    }

    private static void Pump(int milliseconds = 300)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string screenshot = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "mac-smoke.png");
        s_platform = new MacPlatform();
        Application.SetPlatform(s_platform);
        Console.WriteLine($"Platform: {s_platform.Name}");
        foreach (PlatformScreen screen in s_platform.GetScreens())
        {
            Console.WriteLine($"Screen: {screen.DeviceName} {screen.Bounds} working {screen.WorkingArea} scale {screen.Scale} primary {screen.Primary}");
        }

        Exception? threadException = null;
        Application.ThreadException += (s, e) => threadException = e.Exception;

        using Form form = new()
        {
            Text = "Mac smoke",
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(160, 120, 640, 420),
        };
        int clicks = 0;
        Button button = new() { Text = "Click me", Bounds = new Rectangle(20, 20, 140, 36) };
        button.Click += (s, e) => clicks++;
        TextBox textBox = new() { Bounds = new Rectangle(20, 70, 300, 28) };
        ComboBox combo = new() { Bounds = new Rectangle(20, 110, 200, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        combo.Items.AddRange(["Seattle", "Milan", "Tokyo"]);
        combo.SelectedIndex = 0;
        Button thrower = new() { Text = "Throw", Bounds = new Rectangle(180, 20, 100, 36) };
        thrower.Click += (s, e) => throw new InvalidOperationException("thrown by a click");
        ChipLabel chip = new() { Text = "Native AppKit", Location = new Point(20, 160) };
        form.Controls.AddRange([button, textBox, combo, thrower, chip]);
        form.Show();
        Pump(800);

        MacWindow window = s_platform.Windows.First(w => w.Kind == PlatformWindowKind.Normal);
        nint nsWindow = window.NativeHandle;
        Check("window created", nsWindow != 0);
        Check("window visible", ObjC.SendReturnBool(nsWindow, "isVisible"));
        Check("scale", window.Scale >= 1, $"backing scale {window.Scale}");
        Rectangle frame = MacGeometry.ToLogical(ObjC.SendReturnRect(nsWindow, "frame"), MacPlatform.PrimaryHeight);
        Check("frame matches the form bounds", frame == form.Bounds, $"frame {frame}, form {form.Bounds}");
        Check("layer has contents", ObjC.Send(ObjC.Send(ObjC.Send(nsWindow, "contentView"), "layer"), "contents") != 0);

        // Clicks: AppKit mouse events posted to the application, dispatched to the view.
        Click(form, nsWindow, button);
        Check("click reaches the button", clicks == 1, $"clicks {clicks}");

        // Typing: key events through interpretKeyEvents: and insertText:replacementRange:.
        Click(form, nsWindow, textBox);
        bool key = ObjC.SendReturnBool(nsWindow, "isKeyWindow");
        Console.WriteLine($"Key window: {key}");
        TypeKey(nsWindow, 0x00, "a");
        TypeKey(nsWindow, 0x0B, "b");
        TypeKey(nsWindow, 0x08, "c");
        Pump();
        Check("typed text", textBox.Text == "abc", $"'{textBox.Text}'");
        TypeKey(nsWindow, 0x33, "\u007f");
        Pump();
        Check("backspace", textBox.Text == "ab", $"'{textBox.Text}'");

        // NSTextInputClient through the runtime: marked text, then the committed text, and the candidate rectangle.
        nint view = ObjC.Send(nsWindow, "contentView");
        SetMarkedText(view, "にほ");
        Pump();
        Check("input method composition", ObjC.SendReturnBool(view, "hasMarkedText"));
        InsertText(view, "日本");
        Pump();
        Check("input method commit", textBox.Text == "ab日本", $"'{textBox.Text}'");
        CGRect caret = FirstRect(view);
        Check("candidate window rectangle", caret.Width > 0 && caret.Height > 0, caret.ToString());

        // An exception thrown by an event handler run from AppKit cannot unwind through AppKit: the backend throws it
        // again once AppKit returns, so it leaves Application.DoEvents (the message loop of Application.Run routes it
        // to Application.ThreadException), as on the other platforms.
        Exception? thrown = null;
        try
        {
            Click(form, nsWindow, thrower);
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }

        Check("exception from a click", (thrown ?? threadException) is InvalidOperationException { Message: "thrown by a click" }, (thrown ?? threadException)?.Message ?? "none");
        Pump();
        Click(form, nsWindow, button);
        Check("events after the exception", clicks == 2, $"clicks {clicks}");

        // Move and resize from WinForms.
        form.Bounds = new Rectangle(220, 160, 700, 460);
        Pump();
        frame = MacGeometry.ToLogical(ObjC.SendReturnRect(nsWindow, "frame"), MacPlatform.PrimaryHeight);
        Check("move and resize", frame == new Rectangle(220, 160, 700, 460), frame.ToString());

        // Moved by the system (as by a drag): WinForms follows.
        ObjC.SendRectBool(nsWindow, "setFrame:display:", MacGeometry.ToCocoa(new Rectangle(240, 180, 700, 460), MacPlatform.PrimaryHeight), true);
        Pump();
        Check("platform move reported", form.Location == new Point(240, 180), form.Location.ToString());

        // Maximize to the working area, then restore.
        form.WindowState = FormWindowState.Maximized;
        Pump();
        Rectangle working = Screen.FromControl(form).WorkingArea;
        Check("maximize fills the working area", form.Bounds == working, $"form {form.Bounds}, working {working}");
        form.WindowState = FormWindowState.Normal;
        Pump();
        Check("restore", form.Bounds == new Rectangle(240, 180, 700, 460), form.Bounds.ToString());

        // A drop-down list is a popup window above the form that does not take the keyboard focus.
        combo.DroppedDown = true;
        Pump();
        MacWindow? popup = s_platform.Windows.FirstOrDefault(w => w.Kind == PlatformWindowKind.Popup && w.Visible);
        Check("popup shown", popup is not null);
        if (popup is not null)
        {
            Check("popup level", ObjC.Send(popup.NativeHandle, "level") == 101, $"level {ObjC.Send(popup.NativeHandle, "level")}");
            Check("popup does not take the focus", !ObjC.SendReturnBool(popup.NativeHandle, "isKeyWindow"));
        }

        CaptureScreen(screenshot);
        combo.DroppedDown = false;
        Pump();

        // Clipboard.
        Clipboard.SetText("hello from WinForms-NT");
        nint pasteboard = ObjC.Send(ObjC.Class("NSPasteboard"), "generalPasteboard");
        string? native = ObjC.ToManagedString(ObjC.Send(pasteboard, "stringForType:", ObjC.NSString("public.utf8-plain-text")));
        Check("clipboard set", native == "hello from WinForms-NT", native ?? "null");
        Check("clipboard get", Clipboard.GetText() == "hello from WinForms-NT");

        // Minimize and restore.
        form.WindowState = FormWindowState.Minimized;
        Pump(1500);
        Check("minimize", ObjC.SendReturnBool(nsWindow, "isMiniaturized"));
        form.WindowState = FormWindowState.Normal;
        Pump(1500);
        Check("deminiaturize", !ObjC.SendReturnBool(nsWindow, "isMiniaturized") && form.WindowState == FormWindowState.Normal);

        // Wakeup from another thread ends a wait.
        Stopwatch watch = Stopwatch.StartNew();
        _ = Task.Run(() =>
        {
            Thread.Sleep(100);
            s_platform.Wakeup();
        });
        s_platform.ProcessEvents(TimeSpan.FromSeconds(10));
        Check("wakeup from another thread", watch.ElapsedMilliseconds < 5000, $"{watch.ElapsedMilliseconds} ms");

        // The native look by default, and the application's name in the menu bar.
        Check("macOS theme by default", Application.ThemeName.StartsWith("macos", StringComparison.Ordinal), Application.ThemeName);
        // The menu bar shows the LaunchServices display name (see smoke-tray.png); NSRunningApplication keeps the name it
        // read at launch ("dotnet"), so only the name the platform set is checked here.
        string? runningName = ObjC.ToManagedString(ObjC.Send(ObjC.Send(ObjC.Class("NSRunningApplication"), "currentApplication"), "localizedName"));
        Console.WriteLine($"NSRunningApplication name: {runningName}");
        Check("application name", s_platform.ApplicationName == "MacSmoke", s_platform.ApplicationName);

        // A notification icon is a status item of the menu bar, with its menu.
        int iconClicks = 0;
        int menuClicks = 0;
        ContextMenuStrip trayMenu = new();
        trayMenu.Items.Add("&Open").Click += (s, e) => menuClicks++;
        trayMenu.Items.Add("-");
        trayMenu.Items.Add("E&xit");
        using NotifyIcon notifyIcon = new() { Icon = SystemIcons.Information, Text = "WinForms-NT", ContextMenuStrip = trayMenu };
        notifyIcon.Click += (s, e) => iconClicks++;
        notifyIcon.Visible = true;
        Pump();
        CaptureScreen(Path.ChangeExtension(screenshot, null) + "-tray.png");
        MacNotifyIcon? status = MacClasses.StatusIcons.Values.FirstOrDefault();
        Check("status item created", status is not null);
        if (status is not null)
        {
            nint statusButton = ObjC.Send(status.StatusItem, "button");
            Check("status item image", ObjC.Send(statusButton, "image") != 0);
            Check("status item tooltip", ObjC.ToManagedString(ObjC.Send(statusButton, "toolTip")) == "WinForms-NT");
            nint menuItems = status.Menu == 0 ? 0 : ObjC.Send(status.Menu, "itemArray");
            Check("status menu", menuItems != 0 && ObjC.Send(menuItems, "count") == 3, $"{(menuItems == 0 ? 0 : ObjC.Send(menuItems, "count"))} items");
            if (menuItems != 0)
            {
                nint open = ObjC.Send(menuItems, "objectAtIndex:", 0);
                Check("status menu text", ObjC.ToManagedString(ObjC.Send(open, "title")) == "Open");
                ObjC.Send(ObjC.Send(open, "target"), "menuItemClicked:", open);
                Pump();
                Check("status menu click", menuClicks == 1, $"clicks {menuClicks}");
            }

            ObjC.Send(statusButton, "performClick:", 0);
            Pump();
            Check("status item click", iconClicks == 1, $"clicks {iconClicks}");
        }

        notifyIcon.Visible = false;
        Pump();
        Check("status item removed", MacClasses.StatusIcons.Count == 0);

        // A drop from another application: AppKit calls the view's NSDraggingDestination methods with a dragging info.
        string? dropped = null;
        Panel dropPanel = new() { Bounds = new Rectangle(360, 20, 200, 120), AllowDrop = true, BackColor = Color.LightSteelBlue };
        dropPanel.DragEnter += (s, e) => e.Effect = e.Data!.GetDataPresent(DataFormats.UnicodeText) ? DragDropEffects.Copy : DragDropEffects.None;
        dropPanel.DragOver += (s, e) => e.Effect = DragDropEffects.Copy;
        dropPanel.DragDrop += (s, e) => dropped = e.Data!.GetData(DataFormats.UnicodeText) as string;
        form.Controls.Add(dropPanel);
        Pump();
        nuint operation = SimulateDrop(form, nsWindow, dropPanel, "dropped from another app");
        Pump();
        Check("drop target accepts the drag", operation == 1 /* NSDragOperationCopy */, $"operation {operation}");
        Check("drop delivers the text", dropped == "dropped from another app", dropped ?? "null");

        // A drag without a mouse button down ends at once.
        Stopwatch dragWatch = Stopwatch.StartNew();
        DragDropEffects dragResult = dropPanel.DoDragDrop("text", DragDropEffects.Copy);
        Check("drag without a button", dragResult == DragDropEffects.None && dragWatch.ElapsedMilliseconds < 3000, $"{dragResult} in {dragWatch.ElapsedMilliseconds} ms");

        // Accessibility: the NSAccessibility elements of the content view, as VoiceOver reads and drives them.
        CheckAccessibility(form, nsWindow, button, textBox, () => clicks);
        CheckTextAndTables(form, nsWindow);

        form.Close();
        Pump();
        Console.WriteLine(s_failures == 0 ? "MAC SMOKE PASSED" : $"MAC SMOKE FAILED ({s_failures})");
        return s_failures;
    }

    private static void CheckAccessibility(Form form, nint nsWindow, Button button, TextBox textBox, Func<int> clicks)
    {
        using AutoreleasePool pool = new();
        button.Name = "clickButton";
        CheckBox check = new() { Text = "Remember me", Bounds = new Rectangle(20, 200, 160, 24) };
        form.Controls.Add(check);
        Pump();
        nint view = ObjC.Send(nsWindow, "contentView");
        nint children = ObjC.Send(view, "accessibilityChildren");
        Check("accessibility children of the view", children != 0 && ObjC.Send(children, "count") > 0, $"{(children == 0 ? 0 : ObjC.Send(children, "count"))}");
        List<nint> elements = [];
        if (children != 0)
        {
            Collect(children);
        }

        foreach (nint e in elements)
        {
            Console.WriteLine($"AX {Str(e, "accessibilityRole")} \"{Str(e, "accessibilityLabel")}\" id={Str(e, "accessibilityIdentifier")}");
        }

        nint buttonElement = elements.FirstOrDefault(e => Str(e, "accessibilityLabel") == "Click me");
        Check("button element", buttonElement != 0 && Str(buttonElement, "accessibilityRole") == "AXButton", buttonElement == 0 ? "missing" : Str(buttonElement, "accessibilityRole") ?? "null");
        if (buttonElement != 0)
        {
            Check("button identifier", Str(buttonElement, "accessibilityIdentifier") == "clickButton");
            Check("button parent is the view", ObjC.Send(buttonElement, "accessibilityParent") == view);
            Check("button role description", !string.IsNullOrEmpty(Str(buttonElement, "accessibilityRoleDescription")), Str(buttonElement, "accessibilityRoleDescription") ?? "null");
            CGRect frame = ObjC.SendReturnRect(buttonElement, "accessibilityFrame");
            CGRect expected = MacGeometry.ToCocoa(button.RectangleToScreen(button.ClientRectangle), MacPlatform.PrimaryHeight);
            Check("button frame", Math.Abs(frame.X - expected.X) < 1 && Math.Abs(frame.Y - expected.Y) < 1 && Math.Abs(frame.Width - expected.Width) < 1, $"{frame} expected {expected}");
            nint hit = HitTest(view, new CGPoint(expected.X + expected.Width / 2, expected.Y + expected.Height / 2));
            Check("hit test finds the button", hit == buttonElement);
            int before = clicks();
            bool pressed = ObjC.SendReturnBool(buttonElement, "accessibilityPerformPress");
            Pump();
            Check("press clicks the button", pressed && clicks() == before + 1, $"clicks {before} -> {clicks()}");
        }

        nint checkElement = elements.FirstOrDefault(e => Str(e, "accessibilityLabel") == "Remember me");
        Check("check box element", checkElement != 0 && Str(checkElement, "accessibilityRole") == "AXCheckBox");
        if (checkElement != 0)
        {
            ObjC.SendReturnBool(checkElement, "accessibilityPerformPress");
            Pump();
            nint value = ObjC.Send(checkElement, "accessibilityValue");
            Check("press toggles the check box", check.Checked && value != 0 && ObjC.Send(value, "integerValue") == 1);
        }

        nint textElement = elements.FirstOrDefault(e => Str(e, "accessibilityRole") == "AXTextField");
        Check("text field element", textElement != 0);
        if (textElement != 0)
        {
            ObjC.Send(textElement, "setAccessibilityValue:", ObjC.NSString("typed by VoiceOver"));
            Pump();
            Check("set value", textBox.Text == "typed by VoiceOver", textBox.Text);
            Check("value", Str(textElement, "accessibilityValue") == "typed by VoiceOver");
            ObjC.SendBool(textElement, "setAccessibilityFocused:", true);
            Pump();
            Check("focus", textBox.Focused && ObjC.Send(view, "accessibilityFocusedUIElement") == textElement);
        }

        CheckAXClient(clicks);

        void Collect(nint array)
        {
            for (nint i = 0, n = ObjC.Send(array, "count"); i < n; i++)
            {
                nint e = ObjC.Send(array, "objectAtIndex:", i);
                elements.Add(e);
                nint inner = ObjC.Send(e, "accessibilityChildren");
                if (inner != 0)
                {
                    Collect(inner);
                }
            }
        }
    }

    /// <summary>
    ///  The text attributes of a multi-line text box (VoiceOver's caret, word and line reading) and the table, row and
    ///  cell attributes of a grid, through the elements and, when the process is trusted, through the AX API.
    /// </summary>
    private static void CheckTextAndTables(Form form, nint nsWindow)
    {
        using AutoreleasePool pool = new();
        TextBox notes = new() { Name = "notesBox", Multiline = true, WordWrap = false, Bounds = new Rectangle(20, 240, 260, 80), Text = "Hello world\r\nSecond line\r\nThird" };
        DataGridView grid = new() { Name = "peopleGrid", Bounds = new Rectangle(300, 160, 300, 150), AllowUserToAddRows = false };
        grid.Columns.Add("name", "Name");
        grid.Columns.Add("city", "City");
        grid.Rows.Add("Ada", "London");
        grid.Rows.Add("Grace", "New York");
        RichTextBox rich = new() { Name = "richBox", Bounds = new Rectangle(20, 330, 260, 40), Text = "Plain bold red" };
        rich.Select(6, 4);
        rich.SelectionFont = new Font(rich.Font, FontStyle.Bold);
        rich.Select(11, 3);
        rich.SelectionColor = Color.Red;
        rich.Select(0, 0);
        ListView files = new() { Name = "filesList", View = View.Details, Bounds = new Rectangle(300, 320, 200, 70), FullRowSelect = true };
        files.Columns.Add("File", 90);
        files.Columns.Add("Size", 60);
        files.Items.Add(new ListViewItem(["a.txt", "1 KB"]));
        files.Items.Add(new ListViewItem(["b.txt", "2 KB"]));
        DataGridView big = new() { Name = "bigGrid", Bounds = new Rectangle(520, 320, 150, 70), AllowUserToAddRows = false };
        big.Columns.Add("n", "N");
        for (int i = 0; i < 1000; i++)
        {
            big.Rows.Add($"Value {i}");
        }

        form.Controls.AddRange([notes, grid, rich, files, big]);
        Pump();
        nint view = ObjC.Send(nsWindow, "contentView");
        List<nint> elements = [];
        Collect(ObjC.Send(view, "accessibilityChildren"));

        nint text = elements.FirstOrDefault(e => Str(e, "accessibilityIdentifier") == "notesBox");
        Check("multi-line text element", text != 0);
        if (text != 0)
        {
            nint count = ObjC.Send(text, "accessibilityNumberOfCharacters");
            Check("number of characters", count == notes.TextLength, $"{count}");
            Check("string for range (a word)", StringForRange(text, 6, 5) == "world", StringForRange(text, 6, 5) ?? "null");
            nint line = ObjC.Send(text, "accessibilityLineForIndex:", 15);
            Check("line for index", line == 1, $"{line}");
            NSRange lineRange = ((delegate* unmanaged<nint, nint, nint, NSRange>)ObjC.MsgSend)(text, ObjC.Sel("accessibilityRangeForLine:"), 1);
            Check("range for line", lineRange.Location == 13 && lineRange.Length == 13, $"{lineRange.Location},{lineRange.Length}");
            ((delegate* unmanaged<nint, nint, NSRange, void>)ObjC.MsgSend)(text, ObjC.Sel("setAccessibilitySelectedTextRange:"), new NSRange(13, 0));
            Pump();
            NSRange selected = ((delegate* unmanaged<nint, nint, NSRange>)ObjC.MsgSend)(text, ObjC.Sel("accessibilitySelectedTextRange"));
            Check("set selected text range (caret)", notes.SelectionStart == 13 && selected.Location == 13 && selected.Length == 0, $"{notes.SelectionStart}, {selected.Location}");
            Check("insertion point line", ObjC.Send(text, "accessibilityInsertionPointLineNumber") == 1);
            CGRect frame = FrameForRange(text, 6, 5);
            Check("frame for range", frame.Width > 5 && frame.Height > 5, $"{frame}");
        }

        // Text attributes: the attributed string of a range has the font (AXFont with its size) and the colors of its
        // runs; the style range of an index is its run.
        nint richElement = elements.FirstOrDefault(e => Str(e, "accessibilityIdentifier") == "richBox");
        Check("rich text element", richElement != 0);
        if (richElement != 0)
        {
            nint attributed = ((delegate* unmanaged<nint, nint, NSRange, nint>)ObjC.MsgSend)(richElement, ObjC.Sel("accessibilityAttributedStringForRange:"), new NSRange(0, 14));
            Check("attributed string", attributed != 0 && ObjC.ToManagedString(ObjC.Send(attributed, "string")) == "Plain bold red");
            if (attributed != 0)
            {
                NSRange effective = default;
                nint font = ((delegate* unmanaged<nint, nint, nint, nint, NSRange*, nint>)ObjC.MsgSend)(attributed, ObjC.Sel("attribute:atIndex:effectiveRange:"), ObjC.NSString("AXFont"), 7, &effective);
                Check("AXFont of the bold run", font != 0 && effective.Location == 6 && effective.Length == 4, $"{effective.Location},{effective.Length}");
                if (font != 0)
                {
                    nint size = ObjC.Send(font, "objectForKey:", ObjC.NSString("AXFontSize"));
                    nint name = ObjC.Send(font, "objectForKey:", ObjC.NSString("AXVisibleName"));
                    Check("AXFont size and name", size != 0 && Math.Abs(ObjC.SendReturnDouble(size, "doubleValue") - rich.Font.SizeInPoints) < 0.01
                        && ObjC.ToManagedString(name)?.Contains("Bold", StringComparison.Ordinal) == true, ObjC.ToManagedString(name) ?? "null");
                }

                nint color = ((delegate* unmanaged<nint, nint, nint, nint, NSRange*, nint>)ObjC.MsgSend)(attributed, ObjC.Sel("attribute:atIndex:effectiveRange:"), ObjC.NSString("AXForegroundColor"), 12, &effective);
                Check("AXForegroundColor of the red run", color != 0 && effective.Location == 11 && effective.Length == 3, $"{effective.Location},{effective.Length}");
            }

            NSRange style = ((delegate* unmanaged<nint, nint, nint, NSRange>)ObjC.MsgSend)(richElement, ObjC.Sel("accessibilityStyleRangeForIndex:"), 7);
            Check("style range for index", style.Location == 6 && style.Length == 4, $"{style.Location},{style.Length}");
        }

        // Tables: a details ListView is an AXTable of rows of cells (rows selected through the table); a large grid
        // realizes a far cell when VoiceOver asks for it.
        nint filesTable = elements.FirstOrDefault(e => Str(e, "accessibilityIdentifier") == "filesList");
        Check("details list view is an AXTable", filesTable != 0 && Str(filesTable, "accessibilityRole") == "AXTable");
        if (filesTable != 0)
        {
            nint sizeCell = ObjC.Send(filesTable, "accessibilityCellForColumn:row:", 1, 1);
            Check("list view cell", sizeCell != 0 && Str(sizeCell, "accessibilityLabel") == "2 KB", sizeCell == 0 ? "missing" : Str(sizeCell, "accessibilityLabel") ?? "null");
            nint fileRows = ObjC.Send(filesTable, "accessibilityRows");
            if (fileRows != 0 && ObjC.Send(fileRows, "count") == 2)
            {
                nint second = ObjC.Send(fileRows, "objectAtIndex:", 1);
                ObjC.Send(filesTable, "setAccessibilitySelectedRows:", ObjC.Send(ObjC.Class("NSArray"), "arrayWithObject:", second));
                Pump();
                Check("selected rows set", files.SelectedIndices.Count == 1 && files.SelectedIndices[0] == 1);
            }
            else
            {
                Check("list view rows", false, fileRows == 0 ? "null" : $"{ObjC.Send(fileRows, "count")}");
            }
        }

        nint bigTable = elements.FirstOrDefault(e => Str(e, "accessibilityIdentifier") == "bigGrid");
        if (bigTable != 0)
        {
            Check("large grid row count", ObjC.Send(bigTable, "accessibilityRowCount") == 1000);
            nint far = ObjC.Send(bigTable, "accessibilityCellForColumn:row:", 0, 800);
            Check("large grid realizes a far cell", far != 0 && Str(far, "accessibilityValue") == "Value 800", far == 0 ? "missing" : Str(far, "accessibilityValue") ?? "null");
        }
        else
        {
            Check("large grid element", false);
        }

        nint table = elements.FirstOrDefault(e => Str(e, "accessibilityIdentifier") == "peopleGrid");
        Check("grid is an AXTable", table != 0 && Str(table, "accessibilityRole") == "AXTable", table == 0 ? "missing" : Str(table, "accessibilityRole") ?? "null");
        if (table != 0)
        {
            Check("row count", ObjC.Send(table, "accessibilityRowCount") == 2);
            Check("column count", ObjC.Send(table, "accessibilityColumnCount") == 2);
            nint rows = ObjC.Send(table, "accessibilityRows");
            Check("rows", rows != 0 && ObjC.Send(rows, "count") == 2);
            nint headers = ObjC.Send(table, "accessibilityColumnHeaderUIElements");
            Check("column headers", headers != 0 && ObjC.Send(headers, "count") == 2);
            nint cell = ObjC.Send(table, "accessibilityCellForColumn:row:", 0, 1);
            Check("cell for column and row", cell != 0 && Str(cell, "accessibilityRole") == "AXCell" && Str(cell, "accessibilityValue") == "Grace",
                cell == 0 ? "missing" : $"{Str(cell, "accessibilityRole")} {Str(cell, "accessibilityValue")}");
            if (cell != 0)
            {
                NSRange row = ((delegate* unmanaged<nint, nint, NSRange>)ObjC.MsgSend)(cell, ObjC.Sel("accessibilityRowIndexRange"));
                Check("cell row index range", row.Location == 1 && row.Length == 1, $"{row.Location},{row.Length}");
                ObjC.Send(cell, "setAccessibilityValue:", ObjC.NSString("Hopper"));
                Pump();
                Check("cell value set", grid.Rows[1].Cells[0].Value as string == "Hopper", $"{grid.Rows[1].Cells[0].Value}");
            }
        }

        CheckAXText(notes.TextLength);

        void Collect(nint array)
        {
            for (nint i = 0, n = array == 0 ? 0 : ObjC.Send(array, "count"); i < n; i++)
            {
                nint e = ObjC.Send(array, "objectAtIndex:", i);
                elements.Add(e);
                Collect(ObjC.Send(e, "accessibilityChildren"));
            }
        }
    }

    private static string? StringForRange(nint element, int start, int length)
    {
        nint value = ((delegate* unmanaged<nint, nint, NSRange, nint>)ObjC.MsgSend)(element, ObjC.Sel("accessibilityStringForRange:"), new NSRange(start, length));
        return value == 0 ? null : ObjC.ToManagedString(value);
    }

    private static CGRect FrameForRange(nint element, int start, int length)
    {
        CGRect rect;
        if (ObjC.RectReturnedInMemory)
        {
            ((delegate* unmanaged<CGRect*, nint, nint, NSRange, void>)ObjC.MsgSendStret)(&rect, element, ObjC.Sel("accessibilityFrameForRange:"), new NSRange(start, length));
        }
        else
        {
            rect = ((delegate* unmanaged<nint, nint, NSRange, CGRect>)ObjC.MsgSend)(element, ObjC.Sel("accessibilityFrameForRange:"), new NSRange(start, length));
        }

        return rect;
    }

    [System.Runtime.InteropServices.DllImport(ApplicationServices)]
    private static extern int AXUIElementCopyParameterizedAttributeValue(nint element, nint attribute, nint parameter, out nint value);

    [System.Runtime.InteropServices.DllImport(ApplicationServices)]
    private static extern nint AXValueCreate(int type, void* value);

    /// <summary>The text attributes through the AX API (an assistive application's reads), when the process is trusted.</summary>
    private static void CheckAXText(int expectedCharacters)
    {
        if (AXIsProcessTrusted() == 0)
        {
            Console.WriteLine("SKIP AX API text: the process is not trusted for accessibility");
            return;
        }

        string? word = null;
        long characters = -1;
        Task task = Task.Run(() =>
        {
            using AutoreleasePool pool = new();
            nint app = AXUIElementCreateApplication(Environment.ProcessId);
            Walk(app, 0);

            void Walk(nint element, int depth)
            {
                if (word is not null)
                {
                    return;
                }

                if (AXUIElementCopyAttributeValue(element, ObjC.NSString("AXIdentifier"), out nint id) == 0 && id != 0)
                {
                    bool match = ObjC.ToManagedString(id) == "notesBox";
                    MacNative.CFRelease(id);
                    if (match)
                    {
                        if (AXUIElementCopyAttributeValue(element, ObjC.NSString("AXNumberOfCharacters"), out nint number) == 0 && number != 0)
                        {
                            characters = ObjC.Send(number, "longLongValue");
                            MacNative.CFRelease(number);
                        }

                        long* range = stackalloc long[2] { 6, 5 }; // CFRange
                        nint parameter = AXValueCreate(4 /* kAXValueCFRangeType */, range);
                        if (AXUIElementCopyParameterizedAttributeValue(element, ObjC.NSString("AXStringForRange"), parameter, out nint value) == 0 && value != 0)
                        {
                            word = ObjC.ToManagedString(value);
                            MacNative.CFRelease(value);
                        }

                        MacNative.CFRelease(parameter);
                        word ??= string.Empty;
                        return;
                    }
                }

                if (depth < 12 && AXUIElementCopyAttributeValue(element, ObjC.NSString("AXChildren"), out nint children) == 0 && children != 0)
                {
                    for (nint i = 0, n = ObjC.Send(children, "count"); i < n; i++)
                    {
                        Walk(ObjC.Send(children, "objectAtIndex:", i), depth + 1);
                    }

                    MacNative.CFRelease(children);
                }
            }
        });

        Stopwatch watch = Stopwatch.StartNew();
        while (!task.IsCompleted && watch.ElapsedMilliseconds < 30000)
        {
            Pump(50);
        }

        Check("AX API AXNumberOfCharacters", characters == expectedCharacters, $"{characters}");
        Check("AX API AXStringForRange", word == "world", word ?? "null");
    }

    private static string? Str(nint obj, string selector)
    {
        nint value = ObjC.Send(obj, selector);
        return value == 0 ? null : ObjC.IsKindOf(value, "NSString") ? ObjC.ToManagedString(value) : ObjC.ToManagedString(ObjC.Send(value, "description"));
    }

    private static nint HitTest(nint view, CGPoint point)
        => ((delegate* unmanaged<nint, nint, CGPoint, nint>)ObjC.MsgSend)(view, ObjC.Sel("accessibilityHitTest:"), point);

    private const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    [System.Runtime.InteropServices.DllImport(ApplicationServices)]
    private static extern byte AXIsProcessTrusted();

    [System.Runtime.InteropServices.DllImport(ApplicationServices)]
    private static extern nint AXUIElementCreateApplication(int pid);

    [System.Runtime.InteropServices.DllImport(ApplicationServices)]
    private static extern int AXUIElementCopyAttributeValue(nint element, nint attribute, out nint value);

    [System.Runtime.InteropServices.DllImport(ApplicationServices)]
    private static extern int AXUIElementPerformAction(nint element, nint action);

    /// <summary>
    ///  The AX API, as an assistive application uses it (it needs the accessibility permission of the process; skipped
    ///  without it): from another thread while the UI thread runs, walk the windows of the application, find the button
    ///  and press it.
    /// </summary>
    private static void CheckAXClient(Func<int> clicks)
    {
        if (AXIsProcessTrusted() == 0)
        {
            Console.WriteLine("SKIP AX API client: the process is not trusted for accessibility");
            return;
        }

        int before = clicks();
        List<string> found = [];
        bool pressed = false;
        Task task = Task.Run(() =>
        {
            using AutoreleasePool pool = new();
            nint app = AXUIElementCreateApplication(Environment.ProcessId);
            Walk(app, 0);

            void Walk(nint element, int depth)
            {
                string? role = Attribute(element, "AXRole");
                string? description = Attribute(element, "AXDescription") ?? Attribute(element, "AXTitle");
                found.Add($"{new string(' ', depth * 2)}{role} \"{description}\"");
                if (role == "AXButton" && description == "Click me" && !pressed)
                {
                    pressed = AXUIElementPerformAction(element, ObjC.NSString("AXPress")) == 0;
                }

                if (depth < 12 && AXUIElementCopyAttributeValue(element, ObjC.NSString("AXChildren"), out nint children) == 0 && children != 0)
                {
                    for (nint i = 0, n = ObjC.Send(children, "count"); i < n; i++)
                    {
                        Walk(ObjC.Send(children, "objectAtIndex:", i), depth + 1);
                    }

                    MacNative.CFRelease(children);
                }
            }

            static string? Attribute(nint element, string name)
            {
                if (AXUIElementCopyAttributeValue(element, ObjC.NSString(name), out nint value) != 0 || value == 0)
                {
                    return null;
                }

                string? text = ObjC.IsKindOf(value, "NSString") ? ObjC.ToManagedString(value) : null;
                MacNative.CFRelease(value);
                return text;
            }
        });

        Stopwatch watch = Stopwatch.StartNew();
        while (!task.IsCompleted && watch.ElapsedMilliseconds < 30000)
        {
            Pump(50);
        }

        Pump();
        foreach (string line in found.Take(60))
        {
            Console.WriteLine($"AXAPI {line}");
        }

        Check("AX API client finds the button", found.Any(l => l.Contains("AXButton \"Click me\"", StringComparison.Ordinal)), task.IsCompleted ? $"{found.Count} elements" : "timed out");
        Check("AX API client presses the button", pressed && clicks() == before + 1, $"clicks {before} -> {clicks()}");
    }


    /// <summary>Posts a left click at the center of <paramref name="control"/>.</summary>
    private static void Click(Form form, nint nsWindow, Control control)
    {
        Point screen = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
        Point inWindow = new(screen.X - form.Left, screen.Y - form.Top);
        double height = ObjC.SendReturnRect(nsWindow, "frame").Height;
        CGPoint location = new(inWindow.X + 0.5, height - inWindow.Y - 0.5);
        PostMouse(nsWindow, 1 /* LeftMouseDown */, location);
        PostMouse(nsWindow, 2 /* LeftMouseUp */, location);
        Pump();
    }

    private static void PostMouse(nint nsWindow, ulong type, CGPoint location)
    {
        nint ev = ((delegate* unmanaged<nint, nint, ulong, CGPoint, ulong, double, nint, nint, nint, nint, float, nint>)ObjC.MsgSend)(
            ObjC.Class("NSEvent"),
            ObjC.Sel("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
            type,
            location,
            0,
            ObjC.SendReturnDouble(ObjC.Send(ObjC.Class("NSProcessInfo"), "processInfo"), "systemUptime"),
            ObjC.Send(nsWindow, "windowNumber"),
            0,
            0,
            1,
            type == 1 ? 1f : 0f);
        Post(ev);
    }

    private static void TypeKey(nint nsWindow, ushort keyCode, string characters)
    {
        foreach (ulong type in new ulong[] { 10 /* KeyDown */, 11 /* KeyUp */ })
        {
            nint ev = ((delegate* unmanaged<nint, nint, ulong, CGPoint, ulong, double, nint, nint, nint, nint, byte, ushort, nint>)ObjC.MsgSend)(
                ObjC.Class("NSEvent"),
                ObjC.Sel("keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:charactersIgnoringModifiers:isARepeat:keyCode:"),
                type,
                default,
                0,
                ObjC.SendReturnDouble(ObjC.Send(ObjC.Class("NSProcessInfo"), "processInfo"), "systemUptime"),
                ObjC.Send(nsWindow, "windowNumber"),
                0,
                ObjC.NSString(characters),
                ObjC.NSString(characters),
                0,
                keyCode);

            // Posted key events go to the key window; when the runner does not activate the application, the window
            // receives them directly.
            if (ObjC.SendReturnBool(nsWindow, "isKeyWindow"))
            {
                Post(ev);
            }
            else
            {
                ObjC.Send(nsWindow, "sendEvent:", ev);
            }
        }
    }

    private static void Post(nint ev)
        => ((delegate* unmanaged<nint, nint, nint, byte, void>)ObjC.MsgSend)(
            ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"),
            ObjC.Sel("postEvent:atStart:"),
            ev,
            0);

    private static void SetMarkedText(nint view, string text)
        => ((delegate* unmanaged<nint, nint, nint, NSRange, NSRange, void>)ObjC.MsgSend)(
            view,
            ObjC.Sel("setMarkedText:selectedRange:replacementRange:"),
            ObjC.NSString(text),
            new NSRange(text.Length, 0),
            new NSRange(NSRange.NotFound, 0));

    private static void InsertText(nint view, string text)
        => ((delegate* unmanaged<nint, nint, nint, NSRange, void>)ObjC.MsgSend)(
            view,
            ObjC.Sel("insertText:replacementRange:"),
            ObjC.NSString(text),
            new NSRange(NSRange.NotFound, 0));

    private static CGRect FirstRect(nint view)
    {
        NSRange actual = default;
        if (ObjC.MsgSendStret != 0)
        {
            CGRect result;
            ((delegate* unmanaged<CGRect*, nint, nint, NSRange, NSRange*, void>)ObjC.MsgSendStret)(
                &result, view, ObjC.Sel("firstRectForCharacterRange:actualRange:"), new NSRange(0, 0), &actual);
            return result;
        }

        return ((delegate* unmanaged<nint, nint, NSRange, NSRange*, CGRect>)ObjC.MsgSend)(
            view, ObjC.Sel("firstRectForCharacterRange:actualRange:"), new NSRange(0, 0), &actual);
    }

    // A minimal NSDraggingInfo: a pasteboard with the content, a location, the operations of a copy.
    private static nint s_dragPasteboard;
    private static CGPoint s_dragLocation;

    private static nuint SimulateDrop(Form form, nint nsWindow, Control target, string text)
    {
        nint cls = ObjC.Class("SmokeDraggingInfo");
        if (cls == 0)
        {
            cls = ObjC.AllocateClassPair(ObjC.Class("NSObject"), "SmokeDraggingInfo", 0);
            ObjC.AddMethod(cls, "draggingPasteboard", (nint)(delegate* unmanaged<nint, nint, nint>)&DraggingPasteboard, "@@:");
            ObjC.AddMethod(cls, "draggingLocation", (nint)(delegate* unmanaged<nint, nint, CGPoint>)&DraggingLocation, "{CGPoint=dd}@:");
            ObjC.AddMethod(cls, "draggingSourceOperationMask", (nint)(delegate* unmanaged<nint, nint, nuint>)&DraggingMask, "Q@:");
            ObjC.RegisterClassPair(cls);
        }

        s_dragPasteboard = ObjC.Send(ObjC.Class("NSPasteboard"), "pasteboardWithUniqueName");
        ObjC.Send(s_dragPasteboard, "clearContents");
        ObjC.SendReturnBool(s_dragPasteboard, "setString:forType:", ObjC.NSString(text), ObjC.NSString("public.utf8-plain-text"));
        Point screen = target.PointToScreen(new Point(target.Width / 2, target.Height / 2));
        double height = ObjC.SendReturnRect(nsWindow, "frame").Height;
        s_dragLocation = new CGPoint(screen.X - form.Left + 0.5, height - (screen.Y - form.Top) - 0.5);

        nint info = ObjC.New("SmokeDraggingInfo");
        nint view = ObjC.Send(nsWindow, "contentView");
        nuint entered = (nuint)ObjC.Send(view, "draggingEntered:", info);
        nuint updated = (nuint)ObjC.Send(view, "draggingUpdated:", info);
        Console.WriteLine($"Drag: entered {entered}, updated {updated}");
        bool performed = ObjC.SendReturnBool(view, "performDragOperation:", info);
        ObjC.Release(info);
        return performed ? updated : 0;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static nint DraggingPasteboard(nint self, nint sel) => s_dragPasteboard;

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static CGPoint DraggingLocation(nint self, nint sel) => s_dragLocation;

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static nuint DraggingMask(nint self, nint sel) => 1 | 16; // copy, move

    private static void CaptureScreen(string path)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo("screencapture", ["-x", path]) { UseShellExecute = false });
            process?.WaitForExit(10000);
            Console.WriteLine(File.Exists(path) ? $"Screenshot: {path}" : "Screenshot: not written");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.WriteLine($"Screenshot: {ex.Message}");
        }
    }
}
