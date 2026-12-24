// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing.Design;
using System.Globalization;
using System.Windows.Forms.Design;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.PropertyGridInternal;

namespace System.Windows.Forms.Tests;

public class PropertyGridTests : HeadlessTest
{
    // ---------------------------------------------------------------------------------------------------------------
    // The scenario object
    // ---------------------------------------------------------------------------------------------------------------

    public enum Shape
    {
        Circle,
        Square,
        Triangle,
    }

    [Flags]
    public enum Styles
    {
        None = 0,
        Bold = 1,
        Italic = 2,
        Underline = 4,
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class Address
    {
        [Description("The street and number.")]
        public string Street { get; set; } = "1 Main Street";

        public string City { get; set; } = "Springfield";

        public int Zip { get; set; } = 12345;

        [TypeConverter(typeof(ExpandableObjectConverter))]
        public GeoPoint Location { get; set; } = new();

        public override string ToString() => $"{Street}, {City}";
    }

    public class GeoPoint
    {
        public double Latitude { get; set; } = 39.78;

        public double Longitude { get; set; } = -89.65;

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Latitude}; {Longitude}");
    }

    /// <summary>A string property with a list of standard values (not exclusive: other values can be typed).</summary>
    public class FruitConverter : StringConverter
    {
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false;

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
            => new(new[] { "Apple", "Banana", "Cherry", "Grape", "Orange", "Pear" });
    }

    /// <summary>A custom drop-down editor: a list of percentages hosted with IWindowsFormsEditorService.DropDownControl.</summary>
    public class PercentEditor : UITypeEditor
    {
        public static ListBox? LastList { get; private set; }

        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            if (provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service)
            {
                return value;
            }

            ListBox list = new() { BorderStyle = BorderStyle.None, Height = 120, IntegralHeight = false };
            for (int i = 0; i <= 100; i += 10)
            {
                list.Items.Add(i);
            }

            list.SelectedItem = value;
            list.Click += (s, e) => service.CloseDropDown();
            LastList = list;
            service.DropDownControl(list);
            LastList = null;
            return list.SelectedItem ?? value;
        }

        public override bool GetPaintValueSupported(ITypeDescriptorContext? context) => true;

        public override void PaintValue(PaintValueEventArgs e)
        {
            int percent = e.Value is int i ? i : 0;
            Rectangle bar = e.Bounds;
            bar.Width = bar.Width * percent / 100;
            e.Graphics.FillRectangle(Brushes.SeaGreen, bar);
        }
    }

    /// <summary>A modal editor ("..." button) that appends a star to the text.</summary>
    public class StarEditor : UITypeEditor
    {
        public static int Calls { get; private set; }

        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        {
            Calls++;
            return $"{value}*";
        }
    }

    [DefaultProperty(nameof(Name))]
    public class Scenario
    {
        [Category("Appearance")]
        [Description("The display name of the widget.")]
        public string Name { get; set; } = "Widget";

        [Category("Appearance")]
        [Description("The background color.")]
        public Color BackColor { get; set; } = Color.SteelBlue;

        [Category("Appearance")]
        public Color ForeColor { get; set; } = SystemColors.ControlText;

        [Category("Appearance")]
        public Font Font { get; set; } = new("Segoe UI", 9);

        [Category("Appearance")]
        [DefaultValue(Shape.Square)]
        public Shape Shape { get; set; } = Shape.Square;

        [Category("Appearance")]
        public Styles Styles { get; set; } = Styles.Bold | Styles.Italic;

        [Category("Behavior")]
        [DefaultValue(true)]
        [Description("Whether the widget responds to input.")]
        public bool Enabled { get; set; } = true;

        [Category("Behavior")]
        [Editor(typeof(PercentEditor), typeof(UITypeEditor))]
        [DefaultValue(50)]
        public int Opacity { get; set; } = 50;

        [Category("Behavior")]
        [TypeConverter(typeof(FruitConverter))]
        public string Fruit { get; set; } = "Banana";

        [Category("Behavior")]
        [Editor(typeof(StarEditor), typeof(UITypeEditor))]
        public string Rating { get; set; } = "Good";

        [Category("Layout")]
        public Size Size { get; set; } = new(120, 40);

        [Category("Layout")]
        public Point Location { get; set; } = new(10, 20);

        [Category("Layout")]
        public Padding Padding { get; set; } = new(3);

        [Category("Data")]
        public DateTime Created { get; set; } = new(2024, 5, 17, 9, 30, 0);

        [Category("Data")]
        public List<string> Tags { get; set; } = ["alpha", "beta"];

        [Category("Data")]
        [ReadOnly(true)]
        [Description("The identifier (read-only).")]
        public int Id { get; set; } = 42;

        [Category("Data")]
        [DefaultValue(10)]
        public int Count { get; set; } = 10;

        [Category("Security")]
        [PasswordPropertyText(true)]
        public string Password { get; set; } = "secret";

        [Category("Misc")]
        [Description("The postal address.")]
        public Address Address { get; set; } = new();

        [Browsable(false)]
        public int Hidden { get; set; }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------------------------

    private static Form CreateForm(PropertyGrid grid, int width = 320, int height = 460)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
        };

        grid.Dock = DockStyle.Fill;
        form.Controls.Add(grid);
        form.Show();
        DoEvents();
        return form;
    }

    /// <summary>A point of a control (client coordinates) in the coordinates of its form's window.</summary>
    private static Point ToWindow(Control control, Point client)
    {
        Form form = control.FindForm()!;
        Point screen = control.PointToScreen(client);
        return new Point(screen.X - form.Left, screen.Y - form.Top);
    }

    private static Point Center(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    private static GridItem FindItem(PropertyGrid grid, string label)
    {
        GridItem root = grid.SelectedGridItem!;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        // Breadth first: the shallowest item with that label (Font.Size is deeper than Size).
        Queue<GridItem> queue = new([root]);
        while (queue.Count > 0)
        {
            GridItem item = queue.Dequeue();
            if (item.Label == label && item.GridItemType != GridItemType.Root)
            {
                return item;
            }

            foreach (GridItem child in item.GridItems)
            {
                queue.Enqueue(child);
            }
        }

        throw new InvalidOperationException($"No grid item '{label}'.");
    }

    private static void ClickItem(PropertyGrid grid, string label, bool value = false, int clicks = 1)
    {
        PropertyGridView view = grid.NTGridView;
        GridItem item = FindItem(grid, label);
        Rectangle bounds = view.NTGetItemBounds(item, value);
        if (bounds.IsEmpty || bounds.Bottom > view.ClientSize.Height)
        {
            // Scroll it into view.
            grid.SelectedGridItem = item;
            DoEvents();
            bounds = view.NTGetItemBounds(item, value);
        }

        Assert.False(bounds.IsEmpty, $"'{label}' is not visible.");
        Point p = ToWindow(view, value ? new Point(bounds.X + 8, bounds.Y + bounds.Height / 2) : Center(bounds));
        HeadlessWindow window = WindowOf(grid.FindForm()!);
        if (clicks == 2)
        {
            window.DoubleClick(p.X, p.Y);
        }
        else
        {
            window.Click(p.X, p.Y);
        }

        DoEvents();
    }

    private static void ClickControl(Control control, Point? client = null)
    {
        Point p = ToWindow(control, client ?? Center(control.ClientRectangle));
        WindowOf(control.FindForm()!).Click(p.X, p.Y);
        DoEvents();
    }

    private static void Key(Form form, Keys keys, string? text = null)
    {
        WindowOf(form).KeyPress(keys, text);
        DoEvents();
    }

    /// <summary>
    ///  Runs <paramref name="open"/>, which enters a modal loop (drop-down of a UITypeEditor, error dialog...), and
    ///  runs <paramref name="inside"/> inside that loop. A watchdog closes the popups and dialogs after 5 s.
    /// </summary>
    private static void RunModal(Action open, Action inside)
    {
        bool done = false;
        Exception? failure = null;
        using Timer watchdog = new() { Interval = 5000 };
        watchdog.Tick += (s, e) =>
        {
            watchdog.Stop();
            CloseModalUI();
        };

        watchdog.Start();
        NTDispatcher.Post(() =>
        {
            try
            {
                inside();
            }
            catch (Exception ex)
            {
                failure = ex;
                CloseModalUI();
            }
            finally
            {
                done = true;
            }
        });

        open();
        DoEvents();
        if (failure is not null)
        {
            Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        }

        Assert.True(done, "The action did not run inside the modal loop.");
        Assert.True(watchdog.Enabled, "The modal UI was closed by the watchdog.");
    }

    /// <summary>Closes the open dialogs and popups (a modal loop that the test did not end).</summary>
    private static void CloseModalUI()
    {
        foreach (Form f in Application.OpenForms.Cast<Form>().Where(f => f.Modal).ToArray())
        {
            f.DialogResult = DialogResult.Abort;
        }

        foreach (Control popup in NTPopupManager.OpenPopups.ToArray())
        {
            popup.NTOnPopupCloseRequested(NTPopupCloseReason.CloseCalled);
        }
    }

    /// <summary>Composes the form and its visible popups into one image.</summary>
    private static Bitmap SnapshotWithPopups(Form form, string name)
    {
        DoEvents();
        HeadlessWindow main = WindowOf(form);
        List<HeadlessWindow> popups = [.. Platform.Windows.Where(w => w != main && w.Visible && w.Surface is not null && w.Options.Kind != PlatformWindowKind.Normal)];
        Rectangle area = main.Bounds;
        foreach (HeadlessWindow popup in popups)
        {
            area = Rectangle.Union(area, popup.Bounds);
        }

        Bitmap image = new(area.Width, area.Height);
        using (Graphics g = Graphics.FromImage(image))
        {
            g.Clear(Color.White);
            g.DrawImage(main.Surface!, main.Bounds.X - area.X, main.Bounds.Y - area.Y);
            foreach (HeadlessWindow popup in popups)
            {
                g.DrawImage(popup.Surface!, popup.Bounds.X - area.X, popup.Bounds.Y - area.Y);
            }
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        image.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        return image;
    }

    private static string HelpText(PropertyGrid grid)
        => string.Join("|", grid.NTHelpPane.Controls.Cast<Control>().Select(c => c.Text));

    // ---------------------------------------------------------------------------------------------------------------
    // Tests
    // ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void SelectedObject_ShowsCategorizedBrowsablePropertiesAndHelp()
    {
        PropertyGrid grid = new() { SelectedObject = new Scenario() };
        using Form form = CreateForm(grid);

        Assert.Equal(PropertySort.CategorizedAlphabetical, grid.PropertySort);
        Assert.Equal("Name", grid.SelectedGridItem!.Label);
        GridItem root = grid.SelectedGridItem.Parent!.Parent!;
        Assert.Equal(GridItemType.Root, root.GridItemType);
        string[] categories = [.. root.GridItems.Cast<GridItem>().Select(i => i.Label!)];
        Assert.Equal(["Appearance", "Behavior", "Data", "Layout", "Misc", "Security"], categories);
        Assert.All(root.GridItems.Cast<GridItem>(), i => Assert.Equal(GridItemType.Category, i.GridItemType));
        Assert.DoesNotContain(root.GridItems.Cast<GridItem>().SelectMany(c => c.GridItems.Cast<GridItem>()), i => i.Label == "Hidden");

        // Help pane: the name and description of the selected property.
        Assert.Contains("The display name of the widget.", HelpText(grid));

        Snapshot(form, "PropertyGrid_Categorized");
    }

    [Fact]
    public void ToolbarButtons_SwitchBetweenCategorizedAndAlphabetical()
    {
        PropertyGrid grid = new() { SelectedObject = new Scenario() };
        using Form form = CreateForm(grid);
        int sortChanges = 0;
        grid.PropertySortChanged += (s, e) => sortChanges++;

        ToolStrip toolStrip = grid.NTToolStrip;
        ToolStripItem categorized = toolStrip.Items[0];
        ToolStripItem alphabetical = toolStrip.Items[1];
        Assert.True(((ToolStripButton)categorized).Checked);

        ClickControl(toolStrip, Center(alphabetical.Bounds));
        Assert.Equal(PropertySort.Alphabetical, grid.PropertySort);
        Assert.Equal(1, sortChanges);
        Assert.True(((ToolStripButton)alphabetical).Checked);
        Assert.False(((ToolStripButton)categorized).Checked);

        GridItem root = FindItem(grid, "Count").Parent!;
        Assert.Equal(GridItemType.Root, root.GridItemType);
        string[] labels = [.. root.GridItems.Cast<GridItem>().Select(i => i.Label!)];
        Assert.Equal(labels.OrderBy(l => l, StringComparer.CurrentCulture), labels);
        Assert.Contains("Address", labels);
        Snapshot(form, "PropertyGrid_Alphabetical");

        ClickControl(toolStrip, Center(categorized.Bounds));
        Assert.Equal(PropertySort.CategorizedAlphabetical, grid.PropertySort);
        Assert.Equal(2, sortChanges);
        Assert.Equal(GridItemType.Category, FindItem(grid, "Name").Parent!.GridItemType);
    }

    [Fact]
    public void ExpandableObject_ExpandsWithGlyphKeyboardAndDoubleClick()
    {
        PropertyGrid grid = new() { SelectedObject = new Scenario() };
        using Form form = CreateForm(grid);
        GridItem address = FindItem(grid, "Address");
        Assert.True(address.Expandable);
        Assert.False(address.Expanded);

        // Click on the glyph.
        grid.SelectedGridItem = address;
        DoEvents();
        Rectangle glyph = grid.NTGridView.NTGetOutlineBounds(address);
        Assert.False(glyph.IsEmpty);
        ClickControl(grid.NTGridView, Center(glyph));
        Assert.True(address.Expanded);
        Assert.Equal(["Street", "City", "Zip", "Location"], address.GridItems.Cast<GridItem>().Select(i => i.Label!).OrderBy(l => l == "Location" ? 3 : l == "Zip" ? 2 : l == "City" ? 1 : 0));
        Assert.True(FindItem(grid, "Location").Expandable);

        // Keyboard: Left collapses the selected item, Right expands it.
        ClickItem(grid, "Address");
        Assert.Equal("Address", grid.SelectedGridItem!.Label);
        Key(form, Keys.Left);
        Assert.False(address.Expanded);
        Key(form, Keys.Right);
        Assert.True(address.Expanded);

        // Double-click on the label toggles.
        ClickItem(grid, "Address", clicks: 2);
        Assert.False(address.Expanded);

        // Categories collapse too.
        GridItem layout = FindItem(grid, "Layout");
        Assert.True(layout.Expanded);
        layout.Expanded = false;
        DoEvents();
        Assert.False(layout.Expanded);
        grid.ExpandAllGridItems();
        DoEvents();
        Assert.True(layout.Expanded);
        Assert.True(FindItem(grid, "Location").Expanded);
        Snapshot(form, "PropertyGrid_ExpandAll");
    }

    [Fact]
    public void TextValue_EditedInPlace_CommitsOnEnterAndRaisesPropertyValueChanged()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        List<PropertyValueChangedEventArgs> changes = [];
        grid.PropertyValueChanged += (s, e) => changes.Add(e);

        ClickItem(grid, "Name", value: true);
        Control edit = grid.NTGridView.NTEditTextBox;
        Assert.True(edit.Visible);
        Assert.True(edit.Focused);
        Assert.Equal("Widget", edit.Text);

        Key(form, Keys.Control | Keys.A);
        WindowOf(form).Type("Gadget");
        DoEvents();
        Assert.Equal("Gadget", edit.Text);
        Assert.Equal("Widget", scenario.Name);

        Key(form, Keys.Enter);
        Assert.Equal("Gadget", scenario.Name);
        PropertyValueChangedEventArgs change = Assert.Single(changes);
        Assert.Equal("Name", change.ChangedItem!.Label);
        Assert.Equal("Widget", change.OldValue);

        // Typing on the grid (row selected, edit not focused) starts editing.
        ClickItem(grid, "Count");
        Assert.Equal("Count", grid.SelectedGridItem!.Label);
        WindowOf(form).Type("25");
        DoEvents();
        Key(form, Keys.Enter);
        Assert.Equal(25, scenario.Count);
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void TextValue_Invalid_ShowsTheErrorDialogAndCancelRevertsTheValue()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);

        ClickItem(grid, "Count", value: true);
        Key(form, Keys.Control | Keys.A);
        WindowOf(form).Type("abc");
        DoEvents();

        Form? dialog = null;
        string? message = null;
        RunModal(
            () => Key(form, Keys.Enter),
            () =>
            {
                dialog = Application.OpenForms.Cast<Form>().Single(f => f.Modal);
                message = string.Join("|", AllControls(dialog).Select(c => c.Text));
                SnapshotWithPopups(dialog, "PropertyGrid_ErrorDialog");
                dialog.DialogResult = DialogResult.Cancel;
            });

        Assert.NotNull(dialog);
        Assert.Contains("Property value is not valid.", message);
        Assert.Equal(10, scenario.Count);
        DoEvents();
        Assert.Equal("10", grid.NTGridView.NTEditTextBox.Text);
    }

    private static IEnumerable<Control> AllControls(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            yield return c;
            foreach (Control child in AllControls(c))
            {
                yield return child;
            }
        }
    }

    [Fact]
    public void Enum_DropDownList_SelectsWithTheMouse()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);

        ClickItem(grid, "Shape", value: true);
        Control button = grid.NTGridView.NTDropDownButton;
        Assert.True(button.Visible);

        RunModal(
            () => ClickControl(button),
            () =>
            {
                ListBox list = grid.NTGridView.NTDropDownListBox;
                Assert.True(grid.NTGridView.NTDropDownHolder!.Visible);
                Assert.Equal(["Circle", "Square", "Triangle"], list.Items.Cast<string>());
                Assert.Equal(1, list.SelectedIndex);
                SnapshotWithPopups(form, "PropertyGrid_EnumDropDown");

                Rectangle triangle = list.GetItemRectangle(2);
                Point p = list.PointToScreen(Center(triangle));
                Control holder = grid.NTGridView.NTDropDownHolder!;
                Point local = holder.PointToClient(p);
                HeadlessWindow popup = (HeadlessWindow)holder.NTOwnWindow!.Window;
                Point inWindow = new(p.X - popup.Bounds.X, p.Y - popup.Bounds.Y);
                popup.Click(inWindow.X, inWindow.Y);
                _ = local;
            });

        Assert.Equal(Shape.Triangle, scenario.Shape);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);
    }

    [Fact]
    public void Enum_DropDownList_SelectsWithTheKeyboard()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Shape", value: true);

        // F4 opens the list; as on Windows, the arrows commit the value they select; Enter closes the list.
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                Assert.True(grid.NTGridView.NTDropDownHolder!.Visible);
                Assert.True(grid.NTGridView.NTDropDownListBox.Focused);
                Key(form, Keys.Down);
                Assert.Equal(Shape.Triangle, scenario.Shape);
                Key(form, Keys.Enter);
            });

        Assert.Equal(Shape.Triangle, scenario.Shape);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);

        // Alt+Down opens it, Up + Enter.
        RunModal(
            () => Key(form, Keys.Alt | Keys.Down),
            () =>
            {
                Assert.True(grid.NTGridView.NTDropDownHolder!.Visible);
                Key(form, Keys.Up);
                Key(form, Keys.Up);
                Key(form, Keys.Enter);
            });

        Assert.Equal(Shape.Circle, scenario.Shape);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);

        // Escape closes the list.
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                Assert.True(grid.NTGridView.NTDropDownHolder!.Visible);
                Key(form, Keys.Escape);
            });

        Assert.Equal(Shape.Circle, scenario.Shape);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);
    }

    [Fact]
    public void Value_DoubleClickCyclesStandardValues_AndTypeAheadSelects()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);

        // A double click on the value of a row that is not selected: the first click selects the row (and moves
        // the edit box there), the second one goes to the edit box within the double click time.
        ClickItem(grid, "Enabled", value: true, clicks: 2);
        Assert.False(scenario.Enabled);

        // A double click in the edit box of the selected row.
        Thread.Sleep(SystemInformation.DoubleClickTime + 50);
        ClickItem(grid, "Enabled", value: true, clicks: 2);
        Assert.True(scenario.Enabled);

        // Type-ahead on an enum: the first value starting with the letter.
        ClickItem(grid, "Shape");
        WindowOf(form).Type("t");
        DoEvents();
        Assert.Equal(Shape.Triangle, scenario.Shape);
        WindowOf(form).Type("c");
        DoEvents();
        Assert.Equal(Shape.Circle, scenario.Shape);
    }

    [Fact]
    public void CustomDropDownEditor_HostsTheEditorControlInAPopup()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Opacity", value: true);

        RunModal(
            () => ClickControl(grid.NTGridView.NTDropDownButton),
            () =>
            {
                ListBox list = PercentEditor.LastList!;
                Assert.NotNull(list);
                Assert.True(list.Visible);
                Assert.Equal(50, list.SelectedItem);
                SnapshotWithPopups(form, "PropertyGrid_CustomDropDown");
                list.SelectedItem = 80;
                ClickControlInPopup(list, Center(list.GetItemRectangle(list.SelectedIndex)));
            });

        Assert.Equal(80, scenario.Opacity);
    }

    private static void ClickControlInPopup(Control control, Point client)
    {
        Control top = control.TopLevelControlInternal ?? control;
        while (top.ParentInternal is not null)
        {
            top = top.ParentInternal;
        }

        HeadlessWindow window = (HeadlessWindow)top.NTOwnWindow!.Window;
        Point screen = control.PointToScreen(client);
        window.Click(screen.X - window.Bounds.X, screen.Y - window.Bounds.Y);
        DoEvents();
    }

    [Fact]
    public void ModalEditor_DialogButtonEditsTheValue()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Rating", value: true);
        Control dialogButton = grid.NTGridView.NTDialogButton;
        Assert.True(dialogButton.Visible);
        int calls = StarEditor.Calls;

        ClickControl(dialogButton);
        Assert.Equal(calls + 1, StarEditor.Calls);
        Assert.Equal("Good*", scenario.Rating);
    }

    /// <summary>
    ///  The "..." of the dialog button: three separate dark dots in the middle of the button at every scale (the 16x16
    ///  icon shrunk to 7x8 with a filter, then scaled to the device, was a blurred gray dash).
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.75f)]
    [InlineData(2f)]
    public void ModalEditor_DialogButton_ShowsThreeDots(float scale)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Rating", value: true);
        Control dialogButton = grid.NTGridView.NTDialogButton;
        Assert.True(dialogButton.Visible);
        Bitmap surface = Snapshot(form, $"propertygrid-dialogbutton-{scale}");

        Point origin = ToWindow(dialogButton, Point.Empty);
        Rectangle device = Rectangle.FromLTRB(
            (int)Math.Ceiling((origin.X + 2) * scale),
            (int)Math.Ceiling((origin.Y + 2) * scale),
            (int)Math.Floor((origin.X + dialogButton.Width - 2) * scale),
            (int)Math.Floor((origin.Y + dialogButton.Height - 2) * scale));
        bool IsDot(int x, int y)
        {
            Color c = surface.GetPixel(x, y);
            return c.R + c.G + c.B < 200;
        }

        // The darkest row crosses three dots: three runs of dark pixels, as wide as their gaps.
        int bestRow = -1, bestCount = 0;
        for (int y = device.Top; y < device.Bottom; y++)
        {
            int count = Enumerable.Range(device.Left, device.Width).Count(x => IsDot(x, y));
            if (count > bestCount)
            {
                (bestRow, bestCount) = (y, count);
            }
        }

        Assert.True(bestRow >= 0, "no dark dots in the dialog button");
        List<(int Start, int Length)> runs = [];
        for (int x = device.Left; x < device.Right; x++)
        {
            if (IsDot(x, bestRow) && (runs.Count == 0 || runs[^1].Start + runs[^1].Length != x))
            {
                runs.Add((x, 1));
            }
            else if (IsDot(x, bestRow))
            {
                runs[^1] = (runs[^1].Start, runs[^1].Length + 1);
            }
        }

        Assert.Equal(3, runs.Count);
        Assert.All(runs, r => Assert.Equal(runs[0].Length, r.Length));
        Assert.True(runs[0].Length >= 2, $"dots of {runs[0].Length} device pixel(s)");

        // Centered in the button.
        int center = (runs[0].Start + runs[2].Start + runs[2].Length) / 2;
        Assert.InRange(center, ((device.Left + device.Right) / 2) - (int)Math.Ceiling(2 * scale), ((device.Left + device.Right) / 2) + (int)Math.Ceiling(2 * scale));

        // The theme's face, uniform: no square of the back color inside it (the button never shows one on Windows).
        // Above the dots, the face 2.5 logical pixels inside the border (outside the 4 pixel margin the back color
        // filled) and 5.5 inside (within it) have the same color.
        Color margin = surface.GetPixel((int)((origin.X + 2.5f) * scale), (int)((origin.Y + 4.5f) * scale));
        Color inside = surface.GetPixel((int)((origin.X + 5.5f) * scale), (int)((origin.Y + 4.5f) * scale));
        Assert.Equal(margin.ToArgb(), inside.ToArgb());

        // The same border on the right as on the left: no line of the window color down the right edge (upstream drew
        // one over the right border, a white line between the button and the scroll bar).
        static int Edge(float v) => (int)MathF.Ceiling(v - 0.5f - 1e-4f);
        int middle = (int)((origin.Y + (dialogButton.Height / 2f)) * scale);
        Color left = surface.GetPixel(Edge(origin.X * scale), middle);
        Color right = surface.GetPixel(Edge((origin.X + dialogButton.Width) * scale) - 1, middle);
        Assert.Equal(left.ToArgb(), right.ToArgb());
        Assert.NotEqual(NTTheme.Get(KnownColor.Window).ToArgb(), right.ToArgb());
    }

    /// <summary>
    ///  The text of the edit box starts exactly where the grid painted the value: it does not move when editing starts
    ///  (with the 1 pixel margins of TextBoxBase it moved one logical pixel right and one down), with and without a
    ///  painted value (the color swatch), at every scale.
    /// </summary>
    [Theory]
    [InlineData("Name", 1f)]
    [InlineData("Name", 1.5f)]
    [InlineData("Name", 1.75f)]
    [InlineData("BackColor", 1f)]
    [InlineData("BackColor", 1.5f)]
    [InlineData("BackColor", 1.75f)]
    public void EditBox_TextDoesNotMoveWhenEditingStarts(string property, float scale)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario, PropertySort = PropertySort.NoSort };
        using Form form = CreateForm(grid);
        Button other = new() { Dock = DockStyle.Bottom };
        form.Controls.Add(other);
        other.Focus();
        GridItem item = FindItem(grid, property);
        grid.SelectedGridItem = item;
        DoEvents();
        Assert.False(grid.NTGridView.NTEditTextBox.Visible);
        Bitmap painted = new(Snapshot(form, $"propertygrid-value-painted-{property}-{scale}"));

        ClickItem(grid, property, value: true);
        Key(form, Keys.End);
        Assert.True(grid.NTGridView.NTEditTextBox.Visible);
        Bitmap edited = Snapshot(form, $"propertygrid-value-edited-{property}-{scale}");

        // The value's text, left of the caret (at its end after End): the left of its ink and its top and bottom.
        PropertyGridView view = grid.NTGridView;
        Rectangle value = view.NTGetItemBounds(item, value: true);
        Point origin = ToWindow(view, value.Location);
        int textLeft = origin.X + (property == "BackColor" ? view.ValuePaintIndent : 0) + 1;
        Rectangle area = Rectangle.FromLTRB(
            (int)Math.Ceiling(textLeft * scale),
            (int)Math.Ceiling(origin.Y * scale),
            (int)Math.Floor((textLeft + 16) * scale),
            (int)Math.Floor((origin.Y + value.Height) * scale));
        static (int Left, int Top, int Bottom) Ink(Bitmap b, Rectangle r)
        {
            int left = int.MaxValue, top = int.MaxValue, bottom = -1;
            for (int y = r.Top; y < r.Bottom; y++)
            {
                for (int x = r.Left; x < r.Right; x++)
                {
                    Color c = b.GetPixel(x, y);
                    if (c.R + c.G + c.B < 380)
                    {
                        (left, top, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(bottom, y));
                    }
                }
            }

            return (left, top, bottom);
        }

        var before = Ink(painted, area);
        var after = Ink(edited, area);
        Assert.True(before.Bottom >= 0, "no painted value text");
        if (scale == 1f)
        {
            Assert.Equal(before, after);
        }
        else
        {
            // At fractional scales the box (a child control) and the row round their fractional device positions
            // separately: within a device pixel (the shift was a logical pixel: 1.25 to 1.75 device pixels).
            Assert.InRange(after.Left - before.Left, -1, 1);
            Assert.InRange(after.Top - before.Top, -1, 1);
            Assert.InRange(after.Bottom - before.Bottom, -1, 1);
        }
    }

    /// <summary>
    ///  At fractional scales the lines between the rows (and the splitter) fill the band between the rows: a 1 pixel
    ///  pen centered on it covered half a device pixel less, and a pixel row of the background showed under some lines.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    [InlineData(1.75f)]
    public void GridLines_LeaveNoGapBetweenTheRows(float scale)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        PropertyGrid grid = new() { SelectedObject = new Scenario(), PropertySort = PropertySort.NoSort, ToolbarVisible = false, HelpVisible = false };
        using Form form = CreateForm(grid);
        Bitmap surface = Snapshot(form, $"propertygrid-lines-{scale}");

        PropertyGridView view = grid.NTGridView;
        Rectangle first = view.NTGetItemBounds(grid.SelectedGridItem!.Parent!.GridItems[0], value: false);
        Rectangle last = view.NTGetItemBounds(grid.SelectedGridItem!.Parent!.GridItems[^1], value: false);
        Point top = ToWindow(view, first.Location);
        Point bottom = ToWindow(view, new Point(first.X, last.Bottom));
        Color background = NTTheme.Resolve(grid.BackColor);
        Color line = NTTheme.Resolve(grid.LineColor);
        Rectangle firstValue = view.NTGetItemBounds(grid.SelectedGridItem!.Parent!.GridItems[0], value: true);
        int[] columns = [(int)((top.X + first.Width - 3) * scale), (int)((ToWindow(view, firstValue.Location).X + firstValue.Width - 6) * scale)];
        int lines = 0;
        foreach (int x in columns)
        {
            for (int y = (int)Math.Ceiling(top.Y * scale); y < (int)(bottom.Y * scale); y++)
            {
                Color c = surface.GetPixel(x, y);
                Assert.False(c.ToArgb() == background.ToArgb() && background.ToArgb() != line.ToArgb(), $"the background shows at ({x}, {y})");
                lines += c.ToArgb() == line.ToArgb() ? 1 : 0;
            }
        }

        Assert.True(lines >= grid.SelectedGridItem.Parent.GridItems.Count, $"{lines} line pixels");
    }

    [Fact]
    public void ReadOnlyAndPassword_Properties()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);

        ClickItem(grid, "Id", value: true);
        TextBox edit = (TextBox)grid.NTGridView.NTEditTextBox;
        Assert.True(edit.ReadOnly);
        WindowOf(form).Type("7");
        DoEvents();
        Assert.Equal(42, scenario.Id);

        ClickItem(grid, "Password", value: true);
        Assert.True(edit.UseSystemPasswordChar || edit.PasswordChar != '\0');
        Snapshot(form, "PropertyGrid_Password");
    }

    [Fact]
    public void ResetSelectedProperty_RestoresTheDefaultValue_FromAContextMenu()
    {
        Scenario scenario = new() { Count = 99 };
        PropertyGrid grid = new() { SelectedObject = scenario };
        ContextMenuStrip menu = new();
        ToolStripMenuItem reset = new("Reset");
        menu.Opening += (s, e) => reset.Enabled = grid.SelectedGridItem is { } item && item.PropertyDescriptor?.CanResetValue(scenario) == true;
        reset.Click += (s, e) => grid.ResetSelectedProperty();
        menu.Items.Add(reset);
        grid.ContextMenuStrip = menu;
        using Form form = CreateForm(grid);
        List<PropertyValueChangedEventArgs> changes = [];
        grid.PropertyValueChanged += (s, e) => changes.Add(e);

        // A right click selects the row and opens the grid's context menu.
        PropertyGridView view = grid.NTGridView;
        Point p = ToWindow(view, Center(view.NTGetItemBounds(FindItem(grid, "Count"), value: false)));
        WindowOf(form).Click(p.X, p.Y, MouseButtons.Right);
        DoEvents();
        Assert.Equal("Count", grid.SelectedGridItem!.Label);
        Assert.True(menu.Visible);
        Assert.True(reset.Enabled);
        SnapshotWithPopups(form, "PropertyGrid_ContextMenu");

        reset.PerformClick();
        DoEvents();
        Assert.Equal(10, scenario.Count);

        // As on Windows, a reset does not raise PropertyValueChanged.
        Assert.Empty(changes);
    }

    [Fact]
    public void HelpPane_FollowsTheSelectionAndResizesWithTheSplitter()
    {
        PropertyGrid grid = new() { SelectedObject = new Scenario() };
        using Form form = CreateForm(grid);
        List<string?> selections = [];
        grid.SelectedGridItemChanged += (s, e) => selections.Add(e.NewSelection?.Label);

        ClickItem(grid, "Enabled");
        Assert.Equal(["Enabled"], selections);
        Assert.Contains("Whether the widget responds to input.", HelpText(grid));
        Key(form, Keys.Down);
        Assert.Equal("Fruit", grid.SelectedGridItem!.Label);
        Assert.Contains("Fruit", HelpText(grid));

        // Drag the splitter above the help pane up by 40 pixels.
        Control help = grid.NTHelpPane;
        int height = help.Height;
        Point start = ToWindow(grid, new Point(grid.Width / 2, help.Top - 2));
        HeadlessWindow window = WindowOf(form);
        window.MouseMove(start.X, start.Y);
        window.MouseDown(start.X, start.Y);
        window.MouseMove(start.X, start.Y - 20);
        window.MouseMove(start.X, start.Y - 40);
        window.MouseUp(start.X, start.Y - 40);
        DoEvents();
        Assert.InRange(help.Height, height + 35, height + 45);
        Assert.InRange(grid.NTGridView.Bounds.Bottom, help.Top - 6, help.Top);

        grid.HelpVisible = false;
        DoEvents();
        Assert.False(help.Visible);
    }

    [Fact]
    public void Keyboard_TabMovesBetweenTheGridAndTheToolbar()
    {
        PropertyGrid grid = new() { SelectedObject = new Scenario() };
        TextBox other = new() { Dock = DockStyle.Bottom };
        Form form = CreateForm(grid);
        form.Controls.Add(other);
        DoEvents();
        using (form)
        {
            ClickItem(grid, "Shape");
            Assert.True(grid.NTGridView.Focused);

            // Shift+Tab from the grid goes to the toolbar.
            Key(form, Keys.Shift | Keys.Tab);
            Assert.True(grid.NTToolStrip.Focused);

            // Tab from the toolbar back to the grid.
            Key(form, Keys.Tab);
            Assert.True(grid.NTGridView.ContainsFocus);
        }
    }

    [Fact]
    public void MultiSelect_TwoButtons_MergesCommonPropertiesAndSetsBoth()
    {
        Button first = new() { Text = "First", BackColor = Color.LightGreen };
        Button second = new() { Text = "Second", BackColor = Color.LightGreen };
        PropertyGrid grid = new() { SelectedObjects = [first, second] };
        using Form form = CreateForm(grid);

        // Common values are shown; different ones are empty.
        Assert.Equal(Color.LightGreen, FindItem(grid, "BackColor").Value);
        Assert.Null(FindItem(grid, "Text").Value);

        // Name is not shown for multi-selection (it is a design-time property); Text is shared.
        ClickItem(grid, "Text", value: true);
        WindowOf(form).Type("Both");
        DoEvents();
        Key(form, Keys.Enter);
        Assert.Equal("Both", first.Text);
        Assert.Equal("Both", second.Text);
        Snapshot(form, "PropertyGrid_MultiSelect");
    }

    [Theory]
    [InlineData("windows11-light")]
    [InlineData("windows11-dark")]
    [InlineData("classic")]
    [InlineData("macos-light")]
    public void Snapshots_InTheBuiltInThemes(string theme)
    {
        // The dark theme as .NET applications select it (Application.IsDarkModeEnabled is then true).
        if (theme == "windows11-dark")
        {
            Application.SetColorMode(SystemColorMode.Dark);
        }
        else
        {
            Application.SetTheme(theme);
        }

        try
        {
            Scenario scenario = new();
            PropertyGrid grid = new() { SelectedObject = scenario };
            using Form form = CreateForm(grid, 340, 520);
            FindItem(grid, "Address").Expanded = true;
            DoEvents();

            // The grid with the focus on a row, then with the drop-down list of an enum open.
            ClickItem(grid, "Enabled");
            Snapshot(form, $"PropertyGrid_{theme}");
            ClickItem(grid, "Shape", value: true);
            RunModal(
                () => ClickControl(grid.NTGridView.NTDropDownButton),
                () =>
                {
                    SnapshotWithPopups(form, $"PropertyGrid_{theme}_DropDown");
                    Key(form, Keys.Escape);
                });

            // The color editor.
            ClickItem(grid, "BackColor", value: true);
            RunModal(
                () => ClickControl(grid.NTGridView.NTDropDownButton),
                () =>
                {
                    SnapshotWithPopups(form, $"PropertyGrid_{theme}_ColorEditor");
                    Key(form, Keys.Escape);
                });

            // The theme colors are used unless the application sets its own.
            Assert.Equal(SystemColors.Window, grid.ViewBackColor);
            Assert.Equal(SystemColors.InactiveBorder, grid.LineColor);
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
            Application.ResetTheme();
        }
    }

    /// <summary>The gray levels of the disabled toolbar button (Property Pages), relative to the toolbar background.</summary>
    private static int[] ToolbarIconPixels(string name)
    {
        PropertyGrid grid = new() { SelectedObject = new Scenario() };
        using Form form = CreateForm(grid);
        Bitmap shot = Snapshot(form, name);
        ToolStrip toolStrip = grid.NTToolStrip;
        Rectangle button = toolStrip.Items.OfType<ToolStripButton>().First(b => !b.Enabled).Bounds;
        Point origin = toolStrip.PointToScreen(button.Location);
        int background = Gray(shot.GetPixel(origin.X - form.Left, origin.Y - form.Top));
        List<int> pixels = [];
        for (int y = 0; y < button.Height; y++)
        {
            for (int x = 0; x < button.Width; x++)
            {
                pixels.Add(Gray(shot.GetPixel(origin.X - form.Left + x, origin.Y - form.Top + y)) - background);
            }
        }

        static int Gray(Color c) => (c.R * 30 + c.G * 59 + c.B * 11) / 100;

        return [.. pixels];
    }

    [Fact]
    public void ToolbarIcons_FollowTheDarkTheme_NotOnlyTheColorMode()
    {
        int[] light = ToolbarIconPixels("PropertyGrid_Toolbar_Light");
        try
        {
            Application.SetColorMode(SystemColorMode.Dark);
            int[] colorMode = ToolbarIconPixels("PropertyGrid_Toolbar_ColorModeDark");
            Application.SetColorMode(SystemColorMode.Classic);
            Application.SetTheme("windows11-dark");
            int[] theme = ToolbarIconPixels("PropertyGrid_Toolbar_ThemeDark");

            // The disabled icon gets the dark-mode treatment whichever way the dark look was chosen.
            Assert.Contains(light.Zip(colorMode), p => Math.Abs(p.First - p.Second) > 30);
            Assert.All(colorMode.Zip(theme), p => Assert.InRange(p.Second - p.First, -16, 16));
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
            Application.ResetTheme();
        }
    }

    [Theory]
    [InlineData("windows11-light", false)]
    [InlineData("windows11-dark", false)]
    [InlineData("classic", true)]
    public void ColorBox_IsRoundedInTheFlatThemes(string theme, bool square)
    {
        Application.SetTheme(theme);
        try
        {
            PropertyGrid grid = new() { SelectedObject = new Scenario() };
            using Form form = CreateForm(grid);
            ClickItem(grid, "BackColor");
            Bitmap shot = Snapshot(form, $"PropertyGrid_ColorBox_{theme}");

            // The box is the steel blue area and the pixel of border around it.
            List<Point> blue = [];
            for (int y = 0; y < shot.Height; y++)
            {
                for (int x = 0; x < shot.Width; x++)
                {
                    if (shot.GetPixel(x, y).ToArgb() == Color.SteelBlue.ToArgb())
                    {
                        blue.Add(new Point(x, y));
                    }
                }
            }

            Assert.NotEmpty(blue);
            Point corner = new(blue.Min(p => p.X) - 1, blue.Min(p => p.Y) - 1);
            Point edge = new(corner.X + 8, corner.Y);
            Assert.Equal(square, shot.GetPixel(corner.X, corner.Y) == shot.GetPixel(edge.X, edge.Y));
            Assert.Equal(square, shot.GetPixel(edge.X, edge.Y).ToArgb() == Color.Black.ToArgb());
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Theory]
    [InlineData("windows11-light")]
    [InlineData("windows11-dark")]
    public void DropDownButton_HasNoFaceUnderTheMouseInTheFlatThemes(string theme)
    {
        Application.SetTheme(theme);
        try
        {
            PropertyGrid grid = new() { SelectedObject = new Scenario() };
            using Form form = CreateForm(grid);
            ClickItem(grid, "BackColor", value: true);
            Control button = grid.NTGridView.NTDropDownButton;
            int[] normal = Pixels("Normal");
            Point center = ToWindow(button, Center(button.ClientRectangle));
            WindowOf(form).MouseMove(center.X, center.Y);
            DoEvents();
            Assert.Equal(normal, Pixels("Hot"));

            int[] Pixels(string state)
            {
                Bitmap shot = Snapshot(form, $"PropertyGrid_DropDownButton_{theme}_{state}");
                Point origin = button.PointToScreen(Point.Empty);
                return [.. Enumerable.Range(0, button.Width * button.Height).Select(i => shot.GetPixel(
                    origin.X - form.Left + (i % button.Width), origin.Y - form.Top + (i / button.Width)).ToArgb())];
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }

    [Fact]
    public void ColorEditor_PicksAWebColor()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "BackColor", value: true);
        Assert.True(grid.NTGridView.NTDropDownButton.Visible);

        RunModal(
            () => ClickControl(grid.NTGridView.NTDropDownButton),
            () =>
            {
                // The current color is a web color: the Web tab is selected with the color.
                Control holder = grid.NTGridView.NTDropDownHolder!;
                ListBox web = AllControls(holder).OfType<ListBox>().Single(l => l.Visible);
                Assert.Equal(Color.SteelBlue, web.SelectedItem);
                int tomato = web.Items.IndexOf(Color.Tomato);
                web.TopIndex = Math.Max(0, tomato - 2);
                DoEvents();
                ClickControlInPopup(web, Center(web.GetItemRectangle(tomato)));
            });

        Assert.Equal(Color.Tomato, scenario.BackColor);
    }

    [Fact]
    public void ColorEditor_PicksACustomColorFromThePalette()
    {
        Scenario scenario = new() { BackColor = Color.FromArgb(1, 2, 3) };
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "BackColor", value: true);

        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                Control holder = grid.NTGridView.NTDropDownHolder!;
                Control palette = AllControls(holder).Single(c => c.GetType().Name == "ColorPalette");
                Assert.True(palette.Visible);
                SnapshotWithPopups(form, "PropertyGrid_ColorPalette");

                // The first cell is white.
                ClickControlInPopup(palette, new Point(8, 8));
            });

        Assert.Equal(Color.White.ToArgb(), scenario.BackColor.ToArgb());
    }

    [Fact]
    public void Scrolling_WheelAndScrollBar_AndTheColumnSplitter()
    {
        PropertyGrid grid = new() { SelectedObject = new Scenario() };
        using Form form = CreateForm(grid);
        PropertyGridView view = grid.NTGridView;
        GridItem appearance = FindItem(grid, "Appearance");
        Assert.False(view.NTGetItemBounds(appearance, value: false).IsEmpty);

        // The wheel scrolls three rows per notch.
        Point center = ToWindow(view, new Point(view.Width / 2, view.Height / 2));
        WindowOf(form).Wheel(center.X, center.Y, -120);
        DoEvents();
        Assert.True(view.NTGetItemBounds(appearance, value: false).IsEmpty);
        GridItem name = FindItem(grid, "Name");
        Rectangle nameBounds = view.NTGetItemBounds(name, value: false);
        Assert.False(nameBounds.IsEmpty);
        WindowOf(form).Wheel(center.X, center.Y, 120);
        DoEvents();
        Assert.False(view.NTGetItemBounds(appearance, value: false).IsEmpty);

        // The scroll bar: a click below the thumb pages down.
        VScrollBar scrollBar = view.Controls.OfType<VScrollBar>().Single();
        Assert.True(scrollBar.Visible);
        ClickControl(scrollBar, new Point(scrollBar.Width / 2, scrollBar.Height - 30));
        Assert.True(scrollBar.Value > 0);
        Assert.True(view.NTGetItemBounds(appearance, value: false).IsEmpty);

        // Drag the splitter between the label and value columns 40 pixels to the right.
        scrollBar.Value = 0;
        DoEvents();
        Rectangle value = view.NTGetItemBounds(FindItem(grid, "Name"), value: true);
        Point start = ToWindow(view, new Point(value.X - 1, value.Y + 5));
        HeadlessWindow window = WindowOf(form);
        window.MouseMove(start.X, start.Y);
        DoEvents();
        Assert.Equal(Cursors.VSplit, view.Cursor);
        window.MouseDown(start.X, start.Y);
        window.MouseMove(start.X + 20, start.Y);
        window.MouseMove(start.X + 40, start.Y);
        window.MouseUp(start.X + 40, start.Y);
        DoEvents();
        Rectangle moved = view.NTGetItemBounds(FindItem(grid, "Name"), value: true);
        Assert.InRange(moved.X - value.X, 35, 45);
    }

    [Fact]
    public void CustomColors_AreUsedInsteadOfTheThemeColors()
    {
        PropertyGrid grid = new()
        {
            SelectedObject = new Scenario(),
            ViewBackColor = Color.Ivory,
            ViewForeColor = Color.Navy,
            LineColor = Color.Wheat,
            CategoryForeColor = Color.DarkRed,
            CategorySplitterColor = Color.Peru,
            HelpBackColor = Color.LightYellow,
            HelpForeColor = Color.DarkGreen,
            SelectedItemWithFocusBackColor = Color.DarkOrange,
            SelectedItemWithFocusForeColor = Color.Black,
        };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Count");
        Bitmap image = Snapshot(form, "PropertyGrid_CustomColors");

        PropertyGridView view = grid.NTGridView;
        Point Pixel(Control c, int x, int y) => ToWindow(c, new Point(x, y));

        // A category row has the line color, a value cell the view color, the selected label the focus color.
        Rectangle category = view.NTGetItemBounds(FindItem(grid, "Appearance"), value: false);
        Point p = Pixel(view, category.Right - 4, category.Y + 3);
        Assert.Equal(Color.Wheat.ToArgb(), image.GetPixel(p.X, p.Y).ToArgb());
        Rectangle value = view.NTGetItemBounds(FindItem(grid, "Name"), value: true);
        p = Pixel(view, value.Right - 4, value.Y + 3);
        Assert.Equal(Color.Ivory.ToArgb(), image.GetPixel(p.X, p.Y).ToArgb());
        Rectangle selected = view.NTGetItemBounds(FindItem(grid, "Count"), value: false);
        p = Pixel(view, selected.Right - 4, selected.Y + 3);
        Assert.Equal(Color.DarkOrange.ToArgb(), image.GetPixel(p.X, p.Y).ToArgb());
        p = Pixel(grid.NTHelpPane, grid.NTHelpPane.Width - 6, grid.NTHelpPane.Height - 6);
        Assert.Equal(Color.LightYellow.ToArgb(), image.GetPixel(p.X, p.Y).ToArgb());
    }

    [Fact]
    public void DateTimeEditor_PicksADateInTheMonthCalendar()
    {
        Scenario scenario = new();
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Created", value: true);
        Assert.True(grid.NTGridView.NTDropDownButton.Visible);

        RunModal(
            () => ClickControl(grid.NTGridView.NTDropDownButton),
            () =>
            {
                MonthCalendar calendar = AllControls(grid.NTGridView.NTDropDownHolder!).OfType<MonthCalendar>().Single();
                Assert.Equal(new DateTime(2024, 5, 17), calendar.SelectionStart.Date);
                SnapshotWithPopups(form, "PropertyGrid_DateTimeEditor");

                // Keyboard: the next day, Enter.
                Key(form, Keys.Right);
                Key(form, Keys.Enter);
            });

        Assert.Equal(new DateTime(2024, 5, 18), scenario.Created.Date);
    }

    [Fact]
    public void FontEditor_ShowsTheFontDialog()
    {
        Scenario scenario = new() { Font = new Font("Selawik", 9) };
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Font", value: true);
        Assert.True(grid.NTGridView.NTDialogButton.Visible);

        RunModal(
            () => ClickControl(grid.NTGridView.NTDialogButton),
            () =>
            {
                NTFontDialogForm dialog = Application.OpenForms.OfType<NTFontDialogForm>().Single();
                Assert.Equal("9", dialog.NTSizeBox.Text);
                SnapshotWithPopups(dialog, "PropertyGrid_FontEditor");
                dialog.NTSizeBox.Text = "14";
                DoEvents();
                dialog.NTOkButton.PerformClick();
            });

        Assert.Equal(14, scenario.Font.SizeInPoints);
    }

    public class FailingEditor : UITypeEditor
    {
        public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.Modal;

        public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
            => throw new InvalidOperationException("The editor failed.");
    }

    public class Document
    {
        [Editor(typeof(FailingEditor), typeof(UITypeEditor))]
        public string Title { get; set; } = "Untitled";

        [Editor(typeof(FileNameEditor), typeof(UITypeEditor))]
        public string Path { get; set; } = "readme.txt";
    }

    [Fact]
    public void ModalEditor_Exception_IsReportedInAMessageBox()
    {
        Document document = new();
        PropertyGrid grid = new() { SelectedObject = document };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Title", value: true);

        string? text = null;
        RunModal(
            () => ClickControl(grid.NTGridView.NTDialogButton),
            () =>
            {
                NTMessageBoxForm box = Application.OpenForms.OfType<NTMessageBoxForm>().Single();
                text = box.NTText;
                SnapshotWithPopups(box, "PropertyGrid_EditorError");
                box.DialogResult = DialogResult.OK;
            });

        Assert.Equal("The editor failed.", text);
        Assert.Equal("Untitled", document.Title);
    }

    [Fact]
    public void FileNameEditor_ShowsTheOpenFileDialog()
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"wfnt-pg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string file = System.IO.Path.Combine(directory, "notes.txt");
        File.WriteAllText(file, "x");
        try
        {
            Document document = new();
            PropertyGrid grid = new() { SelectedObject = document };
            using Form form = CreateForm(grid);
            ClickItem(grid, "Path", value: true);
            Assert.True(grid.NTGridView.NTDialogButton.Visible);

            RunModal(
                () => ClickControl(grid.NTGridView.NTDialogButton),
                () =>
                {
                    NTFileDialogForm dialog = Application.OpenForms.OfType<NTFileDialogForm>().Single();
                    Assert.Equal("Open File", dialog.Text);
                    dialog.NTNameBox.Text = file;
                    DoEvents();
                    dialog.NTOkButton.PerformClick();
                });

            Assert.Equal(file, document.Path);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void OverlayScrollBars_TakeNoSpace()
    {
        Application.ScrollBarMode = ScrollBarMode.Overlay;
        try
        {
            PropertyGrid grid = new() { SelectedObject = new Scenario() };
            using Form form = CreateForm(grid);
            Rectangle value = grid.NTGridView.NTGetItemBounds(FindItem(grid, "Name"), value: true);
            Assert.True(value.Right >= grid.NTGridView.ClientSize.Width - 2);
            Snapshot(form, "PropertyGrid_Overlay");
        }
        finally
        {
            Application.ScrollBarMode = ScrollBarMode.Auto;
        }
    }

    [Fact]
    public void ToolTip_ShowsTruncatedValuesInPlace()
    {
        Scenario scenario = new() { Name = "A very long name that does not fit in the value column of the grid" };
        PropertyGrid grid = new() { SelectedObject = scenario };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Enabled");

        PropertyGridView view = grid.NTGridView;
        Rectangle value = view.NTGetItemBounds(FindItem(grid, "Name"), value: true);
        Point p = ToWindow(view, new Point(value.X + 20, value.Y + value.Height / 2));
        WindowOf(form).MouseMove(p.X, p.Y);
        DoEvents();
        WindowOf(form).MouseMove(p.X + 1, p.Y);
        DoEvents();
        Thread.Sleep(600);
        DoEvents();

        HeadlessWindow? tip = Platform.Windows.FirstOrDefault(w => w.Visible && w.Options.Kind == PlatformWindowKind.Tooltip);
        Assert.NotNull(tip);
        SnapshotWithPopups(form, "PropertyGrid_ToolTip");

        // In place: over the value text.
        Point valueScreen = view.PointToScreen(value.Location);
        Assert.InRange(tip.Bounds.Y, valueScreen.Y - 6, valueScreen.Y + 2);
    }

    public class WidgetComponent : Component
    {
        [Category("Appearance")]
        public string Caption { get; set; } = "Widget";

        [Category("Appearance")]
        public Color Color { get; set; } = Color.Gold;

        [Category("Behavior")]
        public bool AutoRefresh { get; set; }
    }

    /// <summary>A site whose menu command service offers designer verbs (as a designer would).</summary>
    private sealed class VerbSite(IComponent component, DesignerVerbCollection verbs) : ISite, IMenuCommandService
    {
        public IComponent Component => component;

        public IContainer? Container => null;

        public bool DesignMode => false;

        public string? Name { get; set; } = "widget1";

        public DesignerVerbCollection Verbs => verbs;

        public object? GetService(Type serviceType) => serviceType == typeof(IMenuCommandService) ? this : null;

        public void AddCommand(MenuCommand command)
        {
        }

        public void AddVerb(DesignerVerb verb) => verbs.Add(verb);

        public MenuCommand? FindCommand(CommandID commandID) => null;

        public bool GlobalInvoke(CommandID commandID) => false;

        public void RemoveCommand(MenuCommand command)
        {
        }

        public void RemoveVerb(DesignerVerb verb) => verbs.Remove(verb);

        public void ShowContextMenu(CommandID menuID, int x, int y)
        {
        }
    }

    [Fact]
    public void CommandsPane_ShowsTheDesignerVerbsAsLinks()
    {
        int invoked = 0;
        WidgetComponent component = new();
        DesignerVerbCollection verbs =
        [
            new DesignerVerb("Edit Items...", (s, e) => invoked++),
            new DesignerVerb("Dock in Parent Container", (s, e) => { }),
        ];
        component.Site = new VerbSite(component, verbs);
        PropertyGrid grid = new() { SelectedObject = component };
        using Form form = CreateForm(grid);

        Assert.True(grid.CommandsVisibleIfAvailable);
        Assert.True(grid.CanShowCommands);
        Assert.True(grid.CommandsVisible);
        Control commands = grid.NTCommandsPane;
        Assert.True(commands.Visible);
        LinkLabel links = commands.Controls.OfType<LinkLabel>().Single();
        Assert.Equal("Edit Items..., Dock in Parent Container", links.Text);
        Snapshot(form, "PropertyGrid_CommandsPane");

        // Click the first link.
        Point linkPoint = new(links.Left + 20, links.Top + 8);
        Point p = ToWindow(commands, linkPoint);
        WindowOf(form).MouseMove(p.X, p.Y);
        DoEvents();
        WindowOf(form).Click(p.X, p.Y);
        DoEvents();
        Assert.Equal(1, invoked);

        grid.CommandsVisibleIfAvailable = false;
        DoEvents();
        Assert.False(commands.Visible);
    }

    [Fact]
    public void Button_AsSelectedObject_ShowsItsProperties()
    {
        using Button button = new() { Text = "Click me", Size = new Size(90, 30) };
        PropertyGrid grid = new() { SelectedObject = button };
        using Form form = CreateForm(grid, 340, 520);

        Assert.Equal("Click me", FindItem(grid, "Text").Value);
        Assert.Equal(new Size(90, 30), FindItem(grid, "Size").Value);
        GridItem size = FindItem(grid, "Size");
        size.Expanded = true;
        DoEvents();
        Assert.Equal(90, size.GridItems["Width"]!.Value);

        // FlatAppearance is an expandable object; Dock/Anchor have drop-down editors when the designer is present.
        Assert.True(FindItem(grid, "FlatAppearance").Expandable);
        grid.SelectedGridItem = FindItem(grid, "Text");
        DoEvents();
        Snapshot(form, "PropertyGrid_Button");
    }

    // ---------------------------------------------------------------------------------------------------------------
    // The editors the [Editor] attributes name (docs/design-editors.md), in the grid's own drop-down
    // ---------------------------------------------------------------------------------------------------------------

    private static T DropDownControl<T>(PropertyGrid grid)
        where T : Control
    {
        Queue<Control> queue = new([grid.NTGridView.NTDropDownHolder!]);
        while (queue.Count > 0)
        {
            Control control = queue.Dequeue();
            if (control is T found)
            {
                return found;
            }

            foreach (Control child in control.Controls)
            {
                queue.Enqueue(child);
            }
        }

        throw new InvalidOperationException($"The drop-down holds no {typeof(T).Name}.");
    }

    [Fact]
    public void ContentAlignment_DropDown_PicksWithTheKeyboard()
    {
        using Label label = new() { TextAlign = ContentAlignment.TopLeft };
        PropertyGrid grid = new() { SelectedObject = label };
        using Form form = CreateForm(grid);
        ClickItem(grid, "TextAlign", value: true);

        // F4 opens the nine cells; Right and Down move the focus, Enter picks.
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                Assert.True(grid.NTGridView.NTDropDownHolder!.Visible);
                ContentAlignmentEditor.AlignmentUI ui = DropDownControl<ContentAlignmentEditor.AlignmentUI>(grid);
                Assert.True(ui.Focused);
                SnapshotWithPopups(form, "PropertyGrid_ContentAlignmentDropDown");
                Key(form, Keys.Right);
                Key(form, Keys.Down);
                Key(form, Keys.Enter);
            });
        Assert.Equal(ContentAlignment.MiddleCenter, label.TextAlign);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);

        // Escape closes without a pick.
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                Key(form, Keys.Right);
                Key(form, Keys.Escape);
            });
        Assert.Equal(ContentAlignment.MiddleCenter, label.TextAlign);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);
    }

    [Fact]
    public void Cursor_DropDown_PicksTheRowReachedWithTheKeyboard()
    {
        using Button button = new() { Cursor = Cursors.Arrow };
        PropertyGrid grid = new() { SelectedObject = button };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Cursor", value: true);
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                NTPickerList list = DropDownControl<NTPickerList>(grid);
                Assert.True(list.Focused);
                Assert.Equal(nameof(Cursors.Arrow), list.Text);
                SnapshotWithPopups(form, "PropertyGrid_CursorDropDown");
                Key(form, Keys.Down);
                Key(form, Keys.Enter);
            });
        Assert.Same(Cursors.Cross, button.Cursor);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);
    }

    [Fact]
    public void MultilineText_DropDown_CtrlEnterAccepts_EscapeCancels()
    {
        using Button button = new() { Text = "" };
        PropertyGrid grid = new() { SelectedObject = button };
        using Form form = CreateForm(grid);
        ClickItem(grid, "Text", value: true);
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                MultilineStringEditor.MultilineUI ui = DropDownControl<MultilineStringEditor.MultilineUI>(grid);
                WindowOf(form).Type("one");
                Key(form, Keys.Enter);
                WindowOf(form).Type("two");
                DoEvents();
                // A multiline TextBox breaks lines with "\r\n" on every system, as Windows Forms: not Environment.NewLine.
                Assert.Equal("one\r\ntwo", ui.Value);
                SnapshotWithPopups(form, "PropertyGrid_MultilineStringDropDown");
                Key(form, Keys.Control | Keys.Enter);
            });
        Assert.Equal("one\r\ntwo", button.Text);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);

        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                WindowOf(form).Type("zzz");
                Key(form, Keys.Escape);
            });
        Assert.Equal("one\r\ntwo", button.Text);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);
    }

    [Fact]
    public void BorderSides_DropDown_EnterAccepts_EscapeCancels()
    {
        using ToolStripStatusLabel status = new() { BorderSides = ToolStripStatusLabelBorderSides.Left };
        PropertyGrid grid = new() { SelectedObject = status };
        using Form form = CreateForm(grid);
        ClickItem(grid, "BorderSides", value: true);
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                PressAll(grid);
                SnapshotWithPopups(form, "PropertyGrid_BorderSidesDropDown");
                Key(form, Keys.Escape);
            });
        Assert.Equal(ToolStripStatusLabelBorderSides.Left, status.BorderSides);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);

        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                // The focus is on a bar of the picture: Enter takes the sides shown.
                PressAll(grid);
                Key(form, Keys.Enter);
            });
        Assert.Equal(ToolStripStatusLabelBorderSides.All, status.BorderSides);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);

        // The keyboard alone: the focus starts on the top bar; Space turns it off, Left goes to the left bar.
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                BorderSidesEditor.BorderSidesUI ui = DropDownControl<BorderSidesEditor.BorderSidesUI>(grid);
                Assert.Equal(NTSidePicker.Side.Top, ui.FocusedSide);

                // The grid makes the drop-down as wide as its value column: the picture follows.
                Assert.True(ui.Width > ui.MinimumSize.Width);
                Assert.True(ui.Bar(ToolStripStatusLabelBorderSides.Right).Right > ui.MinimumSize.Width - 20);
                Key(form, Keys.Space);
                Key(form, Keys.Left);
                Assert.Equal(NTSidePicker.Side.Left, ui.FocusedSide);
                Key(form, Keys.Space);
                Key(form, Keys.Enter);
            });
        Assert.Equal(ToolStripStatusLabelBorderSides.Right | ToolStripStatusLabelBorderSides.Bottom, status.BorderSides);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);

        static void PressAll(PropertyGrid grid)
            => ((Button)DropDownControl<BorderSidesEditor.BorderSidesUI>(grid).Controls.Find("all", searchAllChildren: true)[0]).PerformClick();
    }

    [Fact]
    public void ShortcutKeys_DropDown_TheKeyListHasTheFocus_AndEnterAccepts()
    {
        using ToolStripMenuItem item = new() { ShortcutKeys = Keys.Control | Keys.A };
        PropertyGrid grid = new() { SelectedObject = item };
        using Form form = CreateForm(grid);
        ClickItem(grid, "ShortcutKeys", value: true);
        RunModal(
            () => Key(form, Keys.F4),
            () =>
            {
                ShortcutKeysEditor.ShortcutDropDown ui = DropDownControl<ShortcutKeysEditor.ShortcutDropDown>(grid);
                ComboBox keys = (ComboBox)ui.Controls.Find("keys", searchAllChildren: true)[0];
                Assert.True(keys.Focused);
                Assert.Equal("A", keys.SelectedItem);
                Key(form, Keys.Down);
                Assert.Equal("B", keys.SelectedItem);
                SnapshotWithPopups(form, "PropertyGrid_ShortcutKeysDropDown");

                // The list of keys opens over the drop-down, which stays; Escape closes the list alone.
                keys.DroppedDown = true;
                DoEvents();
                Assert.True(keys.DroppedDown);
                Assert.True(grid.NTGridView.NTDropDownHolder!.Visible);
                Key(form, Keys.Escape);
                Assert.False(keys.DroppedDown);
                Assert.True(grid.NTGridView.NTDropDownHolder!.Visible);
                Assert.Equal("B", keys.SelectedItem);
                Key(form, Keys.Enter);
            });
        Assert.Equal(Keys.Control | Keys.B, item.ShortcutKeys);
        Assert.False(grid.NTGridView.NTDropDownHolder!.Visible);
    }

    /// <summary>The image editor: the dialog button opens the Open dialog on image files, and the file chosen becomes the image.</summary>
    [Fact]
    public void ImageEditor_LoadsTheFileChosen_AndFolderEditorTakesTheFolder()
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"wfnt-pg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string file = System.IO.Path.Combine(directory, "swatch.png");
        using (Bitmap swatch = new(12, 8))
        {
            swatch.Save(file, Drawing.Imaging.ImageFormat.Png);
        }

        try
        {
            using PictureBox picture = new();
            PropertyGrid grid = new() { SelectedObject = picture };
            using Form form = CreateForm(grid);
            ClickItem(grid, "Image", value: true);
            Assert.True(grid.NTGridView.NTDialogButton.Visible);
            RunModal(
                () => ClickControl(grid.NTGridView.NTDialogButton),
                () =>
                {
                    NTFileDialogForm dialog = Application.OpenForms.OfType<NTFileDialogForm>().Single();
                    Assert.Equal("Open Image", dialog.Text);
                    dialog.NTNameBox.Text = file;
                    DoEvents();
                    dialog.NTOkButton.PerformClick();
                });
            Assert.Equal(new Size(12, 8), Assert.IsAssignableFrom<Image>(picture.Image).Size);

            // Cancel keeps the image.
            Image image = picture.Image!;
            RunModal(
                () => ClickControl(grid.NTGridView.NTDialogButton),
                () => Application.OpenForms.OfType<NTFileDialogForm>().Single().DialogResult = DialogResult.Cancel);
            Assert.Same(image, picture.Image);

            // A file that is no image: it is reported, over the form the grid is in, and the image stays.
            string bad = System.IO.Path.Combine(directory, "bad.png");
            File.WriteAllText(bad, "not an image");
            int reported = 0;
            void OnMessage(object? sender, NTMessageBoxForm box) => box.Shown += (_, _) => box.BeginInvoke(() =>
            {
                reported++;
                Assert.Same(form, box.Owner);
                box.DialogResult = DialogResult.OK;
            });
            MessageBox.NTShowing += OnMessage;
            try
            {
                RunModal(
                    () => ClickControl(grid.NTGridView.NTDialogButton),
                    () =>
                    {
                        NTFileDialogForm dialog = Application.OpenForms.OfType<NTFileDialogForm>().Single();
                        Assert.Same(form, dialog.Owner);
                        dialog.NTNameBox.Text = bad;
                        DoEvents();
                        dialog.NTOkButton.PerformClick();
                    });
            }
            finally
            {
                MessageBox.NTShowing -= OnMessage;
            }

            Assert.Equal(1, reported);
            Assert.Same(image, picture.Image);

            // A folder: the folder dialog starts with the value and returns the folder chosen.
            using FolderBrowserDialog folder = new();
            grid.SelectedObject = folder;
            DoEvents();
            ClickItem(grid, "SelectedPath", value: true);
            RunModal(
                () => ClickControl(grid.NTGridView.NTDialogButton),
                () =>
                {
                    NTFileDialogForm dialog = Application.OpenForms.OfType<NTFileDialogForm>().Single();
                    dialog.NTNameBox.Text = directory;
                    DoEvents();
                    dialog.NTOkButton.PerformClick();
                });
            Assert.Equal(directory, folder.SelectedPath);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SystemColorsChanged_KeepsTheToolbarItemsOfTheApplication()
    {
        using Form form = new();
        ColorsGrid grid = new() { Dock = DockStyle.Fill, SelectedObject = new Button() };
        form.Controls.Add(grid);
        form.Show();
        ToolStrip toolbar = grid.Controls.OfType<ToolStrip>().Single();
        ToolStripButton first = new("First");
        ToolStripButton last = new("Last");
        toolbar.Items.Insert(0, first);
        toolbar.Items.Add(last);
        string[] before = Texts();

        grid.ChangeSystemColors();
        grid.ChangeSystemColors();

        Assert.Equal(before, Texts());
        Assert.Same(first, toolbar.Items[0]);
        Assert.Same(last, toolbar.Items[^1]);

        // The tabs of the grid are its own: they do not stay when they are removed.
        int count = toolbar.Items.Count;
        grid.PropertyTabs.AddTabType(typeof(ExtraTab));
        Assert.True(toolbar.Items.Count > count);
        grid.PropertyTabs.RemoveTabType(typeof(ExtraTab));
        Assert.Equal(before, Texts());
        Assert.Same(first, toolbar.Items[0]);

        string[] Texts() => [.. toolbar.Items.Cast<ToolStripItem>().Where(item => item.Available).Select(item => $"{item.GetType().Name} {item.Text}")];
    }

    private sealed class ColorsGrid : PropertyGrid
    {
        public void ChangeSystemColors() => OnSystemColorsChanged(EventArgs.Empty);
    }

    public sealed class ExtraTab : Windows.Forms.Design.PropertyTab
    {
        public override Bitmap Bitmap { get; } = new(16, 16);

        public override string TabName => "Extra";

        public override System.ComponentModel.PropertyDescriptorCollection GetProperties(object component, Attribute[]? attributes)
            => System.ComponentModel.TypeDescriptor.GetProperties(component, attributes);
    }
}
