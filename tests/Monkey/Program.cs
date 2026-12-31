// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Suite;
using System.Windows.Forms.Testing;

namespace Monkey;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args) => MonkeyDriver.Run(args, new WinFormsStack());
}

/// <summary>Every public control of System.Windows.Forms and its Suite with a parameterless constructor, on the headless platform.</summary>
internal sealed class WinFormsStack : IMonkeyStack
{
    private static readonly string[] s_texts = ["a", "Hello world", "12", "-3.5", " ", "\u00e9\u00df", "\ud83d\ude00", "\u05e9\u05dc\u05d5\u05dd", "x\u0301", "(", "\"", "0000000000", "line one\nline two"];

    private static readonly Keys[] s_keys =
    [
        Keys.Tab, Keys.Shift | Keys.Tab, Keys.Enter, Keys.Escape, Keys.Space, Keys.Back, Keys.Delete, Keys.Left, Keys.Right, Keys.Up, Keys.Down,
        Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.F2, Keys.F4, Keys.Alt | Keys.Down, Keys.Control | Keys.A, Keys.Control | Keys.C,
        Keys.Control | Keys.V, Keys.Control | Keys.X, Keys.Control | Keys.Z, Keys.Control | Keys.Home, Keys.Control | Keys.End, Keys.Shift | Keys.Left,
        Keys.Shift | Keys.Down, Keys.Control | Keys.Shift | Keys.Right, Keys.Control | Keys.Space, Keys.Add, Keys.Subtract, Keys.Multiply, Keys.Insert,
    ];

    private HeadlessApp? _app;
    private Form? _form;
    private Control? _control;
    private Timer? _modalCloser;
    private System.Diagnostics.Stopwatch? _input;

    public string[] Namespaces => ["System.Windows.Forms.", "Microsoft.Web.", "System.Drawing."];

    public IEnumerable<string> Targets() => Assemblies().SelectMany(a => a.GetExportedTypes())
        .Where(t => typeof(Control).IsAssignableFrom(t) && !t.IsAbstract && !t.ContainsGenericParameters && t.GetConstructor(Type.EmptyTypes) is not null)
        // Not controls of an application: the grid's own editors, containers' parts, menus shown by others, and the types of
        // .NET Framework that only throw PlatformNotSupportedException.
        .Where(t => !t.Name.EndsWith("EditingControl", StringComparison.Ordinal) && !typeof(ToolStripDropDown).IsAssignableFrom(t) && t.GetCustomAttribute<ObsoleteAttribute>() is null
            && t.Name is not ("TabPage" or "SplitterPanel"))
        .Select(t => t.FullName!);

    private static Assembly[] Assemblies() => [typeof(Control).Assembly, typeof(DockWorkspace).Assembly];

    public void Start()
    {
        _app = HeadlessApp.Start();

        // An action may open a dialog, whose loop would wait for a user: close it a moment later. So may a drop-down
        // (PropertyGrid): a timer that ticks while an input is still being handled runs in such a loop, and a user would
        // press Escape. A loop that Escape doesn't end is still reported as a hang.
        _modalCloser = new Timer { Interval = 50 };
        _modalCloser.Tick += (_, _) =>
        {
            if (Application.OpenForms.Cast<Form>().LastOrDefault(f => f.Modal) is { } dialog)
            {
                dialog.DialogResult = DialogResult.Cancel;
            }
            else if (_input is { ElapsedMilliseconds: > 300 } && _app.Platform.Windows.LastOrDefault(w => w.Visible) is { } window)
            {
                window.Sink.OnKeyDown(Keys.Escape, repeat: false);
                window.Sink.OnKeyUp(Keys.Escape);
            }
        };
        _modalCloser.Start();
    }

    public object Open(string target, Random random)
    {
        Control control = (Control)Activator.CreateInstance(Assemblies().Select(a => a.GetType(target)).First(t => t is not null)!)!;
        _control = control;
        if (control is Form form)
        {
            _form = form;
            form.Controls.Add(new TextBox { Name = "inner", Dock = DockStyle.Top });
        }
        else
        {
            _form = new Form { ClientSize = new Size(480, 360) };
            _form.Controls.Add(new Button { Text = "Other", Dock = DockStyle.Bottom });
            Fill(control);
            control.SetBounds(20, 20, 400, 260);
            _form.Controls.Add(control);
        }

        _app!.Show(_form);
        return control;
    }

    public void Act(Random random, Action<string> describe)
    {
        HeadlessWindow[] windows = [.. _app!.Platform.Windows.Where(w => w.Visible)];
        if (windows.Length == 0 || _form!.IsDisposed)
        {
            describe("nothing (the window is closed)");
            return;
        }

        // The last window is a popup when one is open; the control's own rectangle gets most of the input.
        HeadlessWindow window = random.Next(4) == 0 ? windows[random.Next(windows.Length)] : windows[^1];
        Point point = PointIn(window, random);
        int choice = random.Next(100);
        if (choice < 34)
        {
            MouseButtons button = random.Next(5) == 0 ? MouseButtons.Right : MouseButtons.Left;
            int clicks = random.Next(6) == 0 ? 2 : 1;
            describe($"click {button} x{clicks} at {point.X},{point.Y} of {window.Options.Kind}");
            Post(() =>
            {
                _app.Platform.CursorPosition = new Point(window.Bounds.X + point.X, window.Bounds.Y + point.Y);
                window.Sink.OnMouseMove(point);
                for (int i = 1; i <= clicks; i++)
                {
                    Press(window, point, button, i);
                    Release(window, point, button);
                }
            });
        }
        else if (choice < 42)
        {
            Point to = PointIn(window, random);
            describe($"drag {point.X},{point.Y} to {to.X},{to.Y} of {window.Options.Kind}");
            Post(() =>
            {
                window.Sink.OnMouseMove(point);
                Press(window, point, MouseButtons.Left, 1);
                for (int i = 1; i <= 5; i++)
                {
                    Point p = new(point.X + ((to.X - point.X) * i / 5), point.Y + ((to.Y - point.Y) * i / 5));
                    _app.Platform.CursorPosition = new Point(window.Bounds.X + p.X, window.Bounds.Y + p.Y);
                    window.Sink.OnMouseMove(p);
                }

                Release(window, to, MouseButtons.Left);
            });
        }
        else if (choice < 48)
        {
            int delta = random.Next(-3, 4) * 120;
            describe($"wheel {delta} at {point.X},{point.Y}");
            Post(() => window.Sink.OnMouseWheel(point, 0, delta));
        }
        else if (choice < 68)
        {
            Keys keys = s_keys[random.Next(s_keys.Length)];
            describe($"key {keys}");
            Post(() =>
            {
                _app.Platform.ModifierKeys = keys & Keys.Modifiers;
                window.Sink.OnKeyDown(keys, repeat: false);
                window.Sink.OnKeyUp(keys);
                _app.Platform.ModifierKeys = Keys.None;
            });
        }
        else if (choice < 78)
        {
            string text = s_texts[random.Next(s_texts.Length)];
            describe($"type {System.Text.Json.JsonSerializer.Serialize(text)}");
            Post(() => window.Sink.OnTextInput(text));
        }
        else if (choice < 83 && _control is not Form)
        {
            Size size = new(random.Next(0, 460), random.Next(0, 320));
            describe($"resize {size.Width}x{size.Height}");
            _control!.Size = size;
        }
        else if (choice < 96)
        {
            SetProperty(random, describe);
        }
        else if (choice < 98 && _control is not Form)
        {
            describe("reparent (remove from the form and add again)");
            _form.Controls.Remove(_control);
            _app.DoEvents();
            _form.Controls.Add(_control);
        }
        else
        {
            describe("draw to a bitmap");
            using Bitmap bitmap = new(300, 200);
            _control!.DrawToBitmap(bitmap, new Rectangle(0, 0, 300, 200));
        }

        _app.DoEvents();
    }

    public void Idle()
    {
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 200)
        {
            _app!.DoEvents();
            System.Threading.Thread.Sleep(10);
        }
    }

    public void Close()
    {
        _app!.Platform.MouseButtons = MouseButtons.None;
        _app.Platform.ModifierKeys = Keys.None;
        foreach (Form form in Application.OpenForms.Cast<Form>().ToArray())
        {
            form.Dispose();
        }

        _form?.Dispose();
        _app.DoEvents();
        _form = null;
        _control = null;
    }

    // Input arrives from the platform's queue, as in a running application.
    private void Post(Action input)
    {
        _app!.Platform.Post(() =>
        {
            _input = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                input();
            }
            finally
            {
                _input = null;
            }
        });
        _app.DoEvents();
    }

    private void Press(HeadlessWindow window, Point point, MouseButtons button, int clicks)
    {
        _app!.Platform.MouseButtons = button;
        window.Sink.OnMouseDown(point, button, clicks);
    }

    private void Release(HeadlessWindow window, Point point, MouseButtons button)
    {
        _app!.Platform.MouseButtons = MouseButtons.None;
        window.Sink.OnMouseUp(point, button);
    }

    private Point PointIn(HeadlessWindow window, Random random)
    {
        Rectangle area = new(Point.Empty, window.Bounds.Size);
        if (random.Next(5) != 0 && _control is { IsDisposed: false, Visible: true, IsHandleCreated: true } and not Form && _form!.Bounds == window.Bounds)
        {
            Rectangle control = _control.RectangleToScreen(_control.ClientRectangle);
            control.Offset(-window.Bounds.X, -window.Bounds.Y);
            area = Rectangle.Intersect(area, control) is { Width: > 0, Height: > 0 } inside ? inside : area;
        }

        // The caption stays out of it: its close button would end most runs early.
        int top = window.Bounds == _form!.Bounds ? Math.Min(40, area.Height - 1) : 0;
        int y = Math.Max(area.Y, top);
        return new Point(area.X + random.Next(Math.Max(1, area.Width)), y + random.Next(Math.Max(1, area.Bottom - y)));
    }

    // What the property grid of the designer can change: a value an application may set at any time.
    private void SetProperty(Random random, Action<string> describe)
    {
        PropertyDescriptor[] properties = [.. TypeDescriptor.GetProperties(_control!).Cast<PropertyDescriptor>()
            .Where(p => !p.IsReadOnly && p.IsBrowsable && (p.PropertyType == typeof(bool) || p.PropertyType == typeof(int) || p.PropertyType.IsEnum || p.PropertyType == typeof(string) || p.PropertyType == typeof(Font) || p.PropertyType == typeof(Padding))
                && p.Name is not ("Visible" or "TopLevel" or "WindowState" or "Url" or "FileName" or "ImageLocation" or "SelectedPath"
                    // Names of columns: a name that doesn't exist throws later, as documented.
                    or "DataMember" or "DisplayMember" or "ValueMember"))];
        PropertyDescriptor property = properties[random.Next(properties.Length)];
        Type type = property.PropertyType;
        object value = type == typeof(bool) ? random.Next(2) == 0
            : type == typeof(int) ? new[] { 0, 1, 2, 5, 24, 100, -1 }[random.Next(7)]
            : type == typeof(string) ? s_texts[random.Next(s_texts.Length)]
            : type == typeof(Font) ? new Font("Segoe UI", random.Next(6, 30))
            : type == typeof(Padding) ? new Padding(random.Next(0, 20))
            : Enum.GetValues(type).GetValue(random.Next(Enum.GetValues(type).Length))!;
        describe($"set {property.Name} = {value}");
        try
        {
            property.SetValue(_control, value);
        }
        catch (Exception e) when (Unwrap(e) is ArgumentException or InvalidOperationException or NotSupportedException or FormatException)
        {
            // The setter refused the value, as documented for many. What it does later, when painted or clicked, counts.
        }
    }

    private static Exception Unwrap(Exception e) => e is TargetInvocationException { InnerException: { } inner } ? inner : e;

    // Content by convention, so that new controls get some without a change here.
    private static void Fill(Control control)
    {
        try
        {
            control.Text = "Sample text";
        }
        catch (Exception e) when (e is NotSupportedException or FormatException)
        {
            // A date, or a control without a text.
        }

        DataTable table = new();
        table.Columns.Add("Name", typeof(string));
        table.Columns.Add("Count", typeof(int));
        table.Columns.Add("Active", typeof(bool));
        for (int i = 0; i < 40; i++)
        {
            table.Rows.Add($"Row {i}", i, i % 2 == 0);
        }

        switch (control)
        {
            case DataGridView grid:
                grid.DataSource = table;
                return;
            case TreeView tree:
                for (int i = 0; i < 8; i++)
                {
                    tree.Nodes.Add($"Node {i}").Nodes.AddRange([new TreeNode("Child 1"), new TreeNode("Child 2")]);
                }

                return;
            case ListView list:
                list.View = View.Details;
                list.Columns.Add("Name", 120);
                list.Columns.Add("Count", 60);
                list.Items.AddRange([.. Enumerable.Range(0, 30).Select(i => new ListViewItem([$"Item {i}", $"{i}"]))]);
                return;
            case TabControl tabs:
                tabs.TabPages.AddRange([new TabPage("One"), new TabPage("Two"), new TabPage("Three")]);
                return;
            case ToolStrip strip:
                strip.Items.Add("Plain");
                ToolStripMenuItem menu = new("Menu");
                menu.DropDownItems.Add("First");
                menu.DropDownItems.Add("Second");
                strip.Items.AddRange([menu, new ToolStripSeparator(), new ToolStripComboBox(), new ToolStripTextBox()]);
                return;
            case PropertyGrid grid:
                grid.SelectedObject = new Button();
                return;
            case DockWorkspace workspace:
                workspace.Panes.AddTool("files", "Files", new TreeView());
                workspace.Panes.AddTool("search", "Search", new TextBox());
                workspace.Panes.AddTool("log", "Log", new ListBox(), DockEdge.Bottom);
                workspace.Panes.AddDocument("one", "One", new TextBox { Multiline = true });
                workspace.Panes.AddDocument("two", "Two", new Button());
                return;
            case TreeDataGrid tree:
                tree.ItemsSource = new System.Collections.ObjectModel.ObservableCollection<TreeNode>(Enumerable.Range(0, 12)
                    .Select(i => new TreeNode($"Row {i}", [.. Enumerable.Range(0, i % 4).Select(k => new TreeNode($"Child {k}"))])));
                tree.ChildrenMemberPath = "Nodes";
                tree.Columns.AddText("Text", "Text", TreeDataGridLength.Star());
                tree.Columns.AddText("Tip", "ToolTipText", 100);
                tree.Columns.AddCheckBox("Checked", "Checked", 60);
                tree.CanUserReorderRows = true;
                return;
            case LookupBox lookup:
                lookup.ItemsSource = table;
                lookup.DisplayMemberPath = "Name";
                lookup.ValueMemberPath = "Count";
                lookup.SelectionMode = LookupSelectionMode.Multiple;
                lookup.AllowNewItems = lookup.ShowClearButton = lookup.DropDownResizable = true;
                lookup.Columns.AddText("Name", "Name");
                lookup.Columns.AddText("Count", "Count");
                return;
            case SplitContainer split:
                split.Panel1.Controls.Add(new TextBox());
                split.Panel2.Controls.Add(new Button());
                return;
        }

        if (control.GetType().GetProperties().FirstOrDefault(p => p.Name == "Items" && p.GetIndexParameters().Length == 0)?.GetValue(control) is IList { IsReadOnly: false, IsFixedSize: false } items)
        {
            try
            {
                for (int i = 0; i < 12; i++)
                {
                    items.Add($"Item {i}");
                }
            }
            catch (Exception e) when (e is ArgumentException or InvalidCastException)
            {
                // Items of a type of their own: the control stays empty.
            }
        }

        if (control is Panel or GroupBox or UserControl)
        {
            try
            {
                control.Controls.Add(new Button { Text = "Inside", Location = new Point(10, 20) });
                control.Controls.Add(new TextBox { Location = new Point(10, 60) });
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                // A container that accepts only its own children.
            }
        }
    }
}
