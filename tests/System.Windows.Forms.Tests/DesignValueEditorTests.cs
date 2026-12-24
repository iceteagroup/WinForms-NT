// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing.Design;
using System.Reflection;
using System.Windows.Forms.Design;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The property editors the [Editor] attributes of the controls name (docs/design-editors.md): each is found by a
///  property grid or a designer through the property, has the edit style it should, and round-trips a value through
///  EditValue with an editor service that runs a step in place of the user. The pictures of the editors are saved
///  under screenshots/editor-*.png for a look.
/// </summary>
public class DesignValueEditorTests : HeadlessTest
{
    private static UITypeEditor? EditorOf(object component, string property)
        => TypeDescriptor.GetProperties(component)[property]!.GetEditor(typeof(UITypeEditor)) as UITypeEditor;

    private static T Find<T>(Control parent, string name)
        where T : Control
        => (T)parent.Controls.Find(name, searchAllChildren: true)[0];

    // The audit ------------------------------------------------------------------------------------------------

    /// <summary>The editor names the attributes use that have no type in the library, with why (docs/design-editors.md).</summary>
    private static readonly string[] s_notInTheLibrary =
    [
        // The designer's: they need the design (the table layout's tracks; a component editor is a designer verb).
        "System.Windows.Forms.Design.StyleCollectionEditor",
        "System.Windows.Forms.Design.DataGridViewComponentEditor",
        // Of the DataGrid, which WinForms-NT does not support.
        "System.Windows.Forms.Design.DataGridColumnCollectionEditor",
        "System.Windows.Forms.Design.DataGridColumnStyleFormatEditor",
        "System.Windows.Forms.Design.DataGridColumnStyleMappingNameEditor",
        "System.Windows.Forms.Design.DataGridTableStyleMappingNameEditor",
    ];

    [Fact]
    public void EveryEditorTheAttributesName_IsATypeOfTheDesignAssembly_ExceptTheListed()
    {
        // The attributes are on the types of System.Windows.Forms and name the editors by their assembly qualified
        // names of Windows Forms (System.Design, System.Drawing.Design), which resolve to the design assembly. As
        // TypeDescriptor does, a name that does not resolve is looked up in the assembly of the component:
        // ControlBindingsCollection names UITypeEditor itself ("no editor") in System.Drawing.
        Assembly assembly = typeof(Control).Assembly;
        Assembly design = typeof(AnchorEditor).Assembly;
        Assert.Equal("System.Windows.Forms.Design", design.GetName().Name);
        SortedSet<string> missing = new(StringComparer.Ordinal);
        int found = 0;
        foreach (Type type in assembly.GetTypes())
        {
            IEnumerable<EditorAttribute> attributes = type.GetCustomAttributes<EditorAttribute>(inherit: false)
                .Concat(type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .SelectMany(property => property.GetCustomAttributes<EditorAttribute>(inherit: false)));
            foreach (EditorAttribute attribute in attributes)
            {
                string name = attribute.EditorTypeName.Split(',')[0].Trim();
                Type? editor = Type.GetType(attribute.EditorTypeName) ?? assembly.GetType(name);
                if (editor is null)
                {
                    missing.Add(name);
                }
                else
                {
                    found++;
                    Assert.Same(editor == typeof(UITypeEditor) ? assembly : design, editor.Assembly);
                    Assert.True(
                        typeof(UITypeEditor).IsAssignableFrom(editor) || typeof(ComponentEditor).IsAssignableFrom(editor),
                        $"{name} is not an editor.");
                }
            }
        }

        Assert.True(found >= 70, $"Only {found} editor attributes were found.");
        Assert.Equal(s_notInTheLibrary.Order(StringComparer.Ordinal), missing);
    }

    public static TheoryData<Type, Type> EditorsByValueType => new()
    {
        { typeof(DateTime), typeof(DateTimeEditor) },
        { typeof(int[]), typeof(ArrayEditor) },
        { typeof(byte[]), typeof(BinaryEditor) },
        { typeof(Collections.ArrayList), typeof(CollectionEditor) },
        { typeof(string[]), typeof(StringCollectionEditor) },
        { typeof(AnchorStyles), typeof(AnchorEditor) },
        { typeof(DockStyle), typeof(DockEditor) },
        { typeof(Keys), typeof(ShortcutKeysEditor) },
        { typeof(Cursor), typeof(CursorEditor) },
        { typeof(Drawing.Color), typeof(ColorEditor) },
        { typeof(Drawing.Font), typeof(FontEditor) },
        { typeof(Drawing.ContentAlignment), typeof(ContentAlignmentEditor) },
        { typeof(Drawing.Image), typeof(ImageEditor) },
        { typeof(Drawing.Bitmap), typeof(BitmapEditor) },
        { typeof(Drawing.Icon), typeof(IconEditor) },
    };

    [Theory]
    [MemberData(nameof(EditorsByValueType))]
    public void TheTableOfUITypeEditor_FindsTheEditorsInTheDesignAssembly(Type valueType, Type editorType)
    {
        object? editor = TypeDescriptor.GetEditor(valueType, typeof(UITypeEditor));
        Assert.IsType(editorType, editor);
        Assert.Equal("System.Windows.Forms.Design", editorType.Assembly.GetName().Name);
    }

    [Fact]
    public void EveryEditorTheAttributesName_IsKeptInATrimmedApplication()
    {
        // Only names refer to the editors: the DynamicDependency attributes of UITypeEditor keep them when trimming.
        MethodInfo keep = typeof(UITypeEditor).GetMethod("NTKeepEditorsFoundByName", BindingFlags.NonPublic | BindingFlags.Static)!;
        HashSet<string> kept = keep.GetCustomAttributes<Diagnostics.CodeAnalysis.DynamicDependencyAttribute>()
            .Where(a => a.AssemblyName == "System.Windows.Forms.Design")
            .Select(a => a.TypeName!)
            .ToHashSet(StringComparer.Ordinal);
        Assembly design = typeof(AnchorEditor).Assembly;
        foreach (string name in kept)
        {
            Assert.True(design.GetType(name) is not null, $"{name} is kept but is not a type of the design assembly.");
        }

        SortedSet<string> notKept = new(StringComparer.Ordinal);
        foreach (Type type in typeof(Control).Assembly.GetTypes())
        {
            IEnumerable<EditorAttribute> attributes = type.GetCustomAttributes<EditorAttribute>(inherit: false)
                .Concat(type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .SelectMany(property => property.GetCustomAttributes<EditorAttribute>(inherit: false)));
            foreach (EditorAttribute attribute in attributes)
            {
                string name = attribute.EditorTypeName.Split(',')[0].Trim();
                if (design.GetType(name)?.Assembly == design && !kept.Contains(name))
                {
                    notKept.Add(name);
                }
            }
        }

        Assert.Empty(notKept);
    }

    public static TheoryData<Type, UITypeEditorEditStyle> EditStyles => new()
    {
        { typeof(MultilineStringEditor), UITypeEditorEditStyle.DropDown },
        { typeof(ContentAlignmentEditor), UITypeEditorEditStyle.DropDown },
        { typeof(CursorEditor), UITypeEditorEditStyle.DropDown },
        { typeof(BorderSidesEditor), UITypeEditorEditStyle.DropDown },
        { typeof(ShortcutKeysEditor), UITypeEditorEditStyle.DropDown },
        { typeof(MaskedTextBoxTextEditor), UITypeEditorEditStyle.DropDown },
        { typeof(ImageIndexEditor), UITypeEditorEditStyle.DropDown },
        { typeof(ToolStripImageIndexEditor), UITypeEditorEditStyle.DropDown },
        { typeof(DataMemberFieldEditor), UITypeEditorEditStyle.DropDown },
        { typeof(DataMemberListEditor), UITypeEditorEditStyle.DropDown },
        { typeof(DataGridViewColumnDataPropertyNameEditor), UITypeEditorEditStyle.DropDown },
        { typeof(LinkAreaEditor), UITypeEditorEditStyle.Modal },
        { typeof(MaskPropertyEditor), UITypeEditorEditStyle.Modal },
        { typeof(DataGridViewCellStyleEditor), UITypeEditorEditStyle.Modal },
        { typeof(TreeNodeCollectionEditor), UITypeEditorEditStyle.Modal },
        { typeof(ImageCollectionEditor), UITypeEditorEditStyle.Modal },
        { typeof(BinaryEditor), UITypeEditorEditStyle.Modal },
        { typeof(ImageEditor), UITypeEditorEditStyle.Modal },
        { typeof(BitmapEditor), UITypeEditorEditStyle.Modal },
        { typeof(IconEditor), UITypeEditorEditStyle.Modal },
        { typeof(FolderNameEditor), UITypeEditorEditStyle.Modal },
        { typeof(InitialDirectoryEditor), UITypeEditorEditStyle.Modal },
        { typeof(SelectedPathEditor), UITypeEditorEditStyle.Modal },
        { typeof(HelpNamespaceEditor), UITypeEditorEditStyle.Modal },
        { typeof(StringArrayEditor), UITypeEditorEditStyle.Modal },
        { typeof(ListControlStringCollectionEditor), UITypeEditorEditStyle.Modal },
    };

    [Theory]
    [MemberData(nameof(EditStyles))]
    public void TheEditors_HaveTheirEditStyle(Type editorType, UITypeEditorEditStyle style)
    {
        UITypeEditor editor = (UITypeEditor)Activator.CreateInstance(editorType)!;
        Assert.Equal(style, editor.GetEditStyle());
        Assert.Equal(style, editor.GetEditStyle(null));
    }

    [Theory]
    [InlineData(typeof(ArrayEditor), typeof(int[]))]
    [InlineData(typeof(ColumnHeaderCollectionEditor), typeof(ListView.ColumnHeaderCollection))]
    [InlineData(typeof(ListViewItemCollectionEditor), typeof(ListView.ListViewItemCollection))]
    [InlineData(typeof(ListViewSubItemCollectionEditor), typeof(ListViewItem.ListViewSubItemCollection))]
    [InlineData(typeof(ListViewGroupCollectionEditor), typeof(ListViewGroupCollection))]
    [InlineData(typeof(TabPageCollectionEditor), typeof(TabControl.TabPageCollection))]
    [InlineData(typeof(RichTextBoxToolbarButtonCollectionEditor), typeof(RichTextBoxToolbarButtonCollection))]
    [InlineData(typeof(ToolStripCollectionEditor), typeof(ToolStripItemCollection))]
    public void TheCollectionEditors_AreModal(Type editorType, Type collectionType)
        => Assert.Equal(UITypeEditorEditStyle.Modal, ((UITypeEditor)Activator.CreateInstance(editorType, collectionType)!).GetEditStyle());

    [Fact]
    public void TheEditors_AreFoundThroughTheProperties()
    {
        using Button button = new();
        using Label label = new();
        using LinkLabel link = new();
        using MaskedTextBox masked = new();
        using TextBox text = new();
        using ComboBox combo = new();
        using ListBox list = new();
        using ListView view = new();
        using TabControl tabs = new();
        using TreeView tree = new();
        using DataGridView grid = new();
        using ImageList images = new();
        using PictureBox picture = new();
        using Form form = new();
        using ToolStripMenuItem menuItem = new();
        using ToolStripStatusLabel status = new();
        using FolderBrowserDialog folder = new();
        using OpenFileDialog open = new();
        using HelpProvider help = new();
        using BindingSource binding = new();

        Assert.IsType<MultilineStringEditor>(EditorOf(button, nameof(Button.Text)));
        Assert.IsType<MultilineStringEditor>(EditorOf(label, nameof(Label.Text)));
        Assert.IsType<MultilineStringEditor>(EditorOf(text, nameof(TextBox.Text)));
        Assert.IsType<MultilineStringEditor>(EditorOf(menuItem, nameof(ToolStripItem.ToolTipText)));
        Assert.IsType<ContentAlignmentEditor>(EditorOf(label, nameof(Label.TextAlign)));
        Assert.IsType<CursorEditor>(EditorOf(button, nameof(Control.Cursor)));
        Assert.IsType<ShortcutKeysEditor>(EditorOf(menuItem, nameof(ToolStripMenuItem.ShortcutKeys)));
        Assert.IsType<BorderSidesEditor>(EditorOf(status, nameof(ToolStripStatusLabel.BorderSides)));
        Assert.IsType<LinkAreaEditor>(EditorOf(link, nameof(LinkLabel.LinkArea)));
        Assert.IsType<MaskPropertyEditor>(EditorOf(masked, nameof(MaskedTextBox.Mask)));
        Assert.IsType<MaskedTextBoxTextEditor>(EditorOf(masked, nameof(MaskedTextBox.Text)));
        Assert.IsType<StringArrayEditor>(EditorOf(text, nameof(TextBox.Lines)));
        Assert.IsType<ListControlStringCollectionEditor>(EditorOf(combo, nameof(ComboBox.AutoCompleteCustomSource)));
        Assert.IsType<ListControlStringCollectionEditor>(EditorOf(list, nameof(ListBox.Items)));
        Assert.IsType<DataGridViewCellStyleEditor>(EditorOf(grid, nameof(DataGridView.DefaultCellStyle)));
        Assert.IsType<ColumnHeaderCollectionEditor>(EditorOf(view, nameof(ListView.Columns)));
        Assert.IsType<ListViewItemCollectionEditor>(EditorOf(view, nameof(ListView.Items)));
        Assert.IsType<ListViewGroupCollectionEditor>(EditorOf(view, nameof(ListView.Groups)));
        Assert.IsType<ListViewSubItemCollectionEditor>(EditorOf(new ListViewItem(), nameof(ListViewItem.SubItems)));
        Assert.IsType<TabPageCollectionEditor>(EditorOf(tabs, nameof(TabControl.TabPages)));
        using RichTextBox rich = new();
        Assert.IsType<RichTextBoxToolbarButtonCollectionEditor>(EditorOf(rich, nameof(RichTextBox.ToolbarButtons)));
        Assert.IsType<TreeNodeCollectionEditor>(EditorOf(tree, nameof(TreeView.Nodes)));
        Assert.IsType<ImageCollectionEditor>(EditorOf(images, nameof(ImageList.Images)));
        Assert.IsType<ImageIndexEditor>(EditorOf(button, nameof(Button.ImageIndex)));
        Assert.IsType<ImageIndexEditor>(EditorOf(button, nameof(Button.ImageKey)));
        Assert.IsType<ImageIndexEditor>(EditorOf(new TreeNode(), nameof(TreeNode.ImageIndex)));
        Assert.IsType<ToolStripImageIndexEditor>(EditorOf(menuItem, nameof(ToolStripItem.ImageKey)));
        Assert.IsType<DataMemberFieldEditor>(EditorOf(list, nameof(ListBox.DisplayMember)));
        Assert.IsType<DataMemberFieldEditor>(EditorOf(combo, nameof(ComboBox.ValueMember)));
        Assert.IsType<DataMemberListEditor>(EditorOf(grid, nameof(DataGridView.DataMember)));
        Assert.IsType<DataMemberListEditor>(EditorOf(binding, nameof(BindingSource.DataMember)));
        Assert.IsType<DataGridViewColumnDataPropertyNameEditor>(EditorOf(new DataGridViewTextBoxColumn(), nameof(DataGridViewColumn.DataPropertyName)));
        Assert.IsType<SelectedPathEditor>(EditorOf(folder, nameof(FolderBrowserDialog.SelectedPath)));
        Assert.IsType<InitialDirectoryEditor>(EditorOf(open, nameof(FileDialog.InitialDirectory)));
        Assert.IsType<HelpNamespaceEditor>(EditorOf(help, nameof(HelpProvider.HelpNamespace)));
        Assert.IsType<ImageEditor>(EditorOf(picture, nameof(PictureBox.Image)));
        Assert.IsType<IconEditor>(EditorOf(form, nameof(Form.Icon)));

        // By the type of the value alone.
        Assert.IsType<BitmapEditor>(TypeDescriptor.GetEditor(typeof(Bitmap), typeof(UITypeEditor)));
        Assert.IsType<BinaryEditor>(TypeDescriptor.GetEditor(typeof(byte[]), typeof(UITypeEditor)));
        Assert.IsType<ArrayEditor>(TypeDescriptor.GetEditor(typeof(int[]), typeof(UITypeEditor)));
        Assert.IsType<ToolStripCollectionEditor>(TypeDescriptor.GetEditor(typeof(ToolStripItemCollection), typeof(UITypeEditor)));
        Assert.IsType<DataGridViewCellStyleEditor>(TypeDescriptor.GetEditor(typeof(DataGridViewCellStyle), typeof(UITypeEditor)));
    }

    // Drop-downs -----------------------------------------------------------------------------------------------

    [Fact]
    public void TheMultilineStringEditor_ReturnsTheTextTyped_AndEscapeKeepsTheValue()
    {
        MultilineStringEditor editor = new();
        Assert.True(editor.IsDropDownResizable);
        FakeService service = new(dropDown: control =>
        {
            MultilineStringEditor.MultilineUI ui = Assert.IsType<MultilineStringEditor.MultilineUI>(control);
            // The text box shows the lines: a lone line feed becomes Environment.NewLine there ("\r\n" on Windows); the
            // value returned is still the one given when nothing is typed (below).
            Assert.Equal("one" + Environment.NewLine + "two", ui.Value);
            ui.Value = "first\r\nsecond\r\nthird";
        }, shot: "editor-multiline-string");
        Assert.Equal("first\r\nsecond\r\nthird", editor.EditValue(null, service, "one\ntwo"));

        // Nothing typed: the value itself comes back (a lone line feed is not rewritten).
        Assert.Equal("one\ntwo", editor.EditValue(null, new FakeService(dropDown: _ => { }), "one\ntwo"));
        Assert.Null(editor.EditValue(null, new FakeService(dropDown: _ => { }), null));

        // Typing with the keyboard: Enter is a new line, Ctrl+Enter accepts.
        service = new(dropDown: _ =>
        {
            service!.Window.Type("ab");
            service.Window.KeyPress(Keys.Enter);
            service.Window.Type("c");
            service.Window.KeyPress(Keys.Control | Keys.Enter);
        });
        // Enter in a multiline TextBox breaks the line with "\r\n" on every system, as Windows Forms.
        Assert.Equal("ab\r\nc", editor.EditValue(null, service, ""));
        Assert.True(service.Closed);

        // Escape cancels what was typed.
        service = new(dropDown: _ =>
        {
            service!.Window.Type("zzz");
            service.Window.KeyPress(Keys.Escape);
        });
        Assert.Equal("keep", editor.EditValue(null, service, "keep"));
        Assert.True(service.Closed);

        // Not a string: untouched.
        Assert.Equal(5, editor.EditValue(null, service, 5));
    }

    [Fact]
    public void TheContentAlignmentEditor_PicksTheCellClicked_OrTheOneReachedWithTheKeyboard()
    {
        ContentAlignmentEditor editor = new();
        FakeService service = new(dropDown: control =>
        {
            ContentAlignmentEditor.AlignmentUI ui = Assert.IsType<ContentAlignmentEditor.AlignmentUI>(control);
            Rectangle cell = ui.Cell(ContentAlignment.BottomRight);
            ui.ClickAt(new Point(cell.X + cell.Width / 2, cell.Y + cell.Height / 2));
        }, shot: "editor-content-alignment");
        Assert.Equal(ContentAlignment.BottomRight, editor.EditValue(null, service, ContentAlignment.MiddleCenter));
        Assert.True(service.Closed);

        // From TopLeft: right, down, Enter is MiddleCenter.
        service = new(dropDown: control =>
        {
            service!.Window.KeyPress(Keys.Right);
            service.Window.KeyPress(Keys.Down);
            Assert.Equal(ContentAlignment.MiddleCenter, ((ContentAlignmentEditor.AlignmentUI)control).FocusedCell);
            service.Window.KeyPress(Keys.Enter);
        });
        Assert.Equal(ContentAlignment.MiddleCenter, editor.EditValue(null, service, ContentAlignment.TopLeft));
        Assert.True(service.Closed);

        // Closed without a pick: the value stays.
        Assert.Equal(ContentAlignment.TopRight, editor.EditValue(null, new FakeService(dropDown: _ => { }), ContentAlignment.TopRight));
    }

    [Fact]
    public void TheCursorEditor_ListsTheStandardCursors_AndPicksOne()
    {
        CursorEditor editor = new();
        FakeService service = new(dropDown: control =>
        {
            NTPickerList list = Assert.IsType<NTPickerList>(control);
            Assert.Equal(nameof(Cursors.Hand), ((NTPickerList.Item)list.SelectedItem!).Text);
            Assert.Contains(list.Items.Cast<NTPickerList.Item>(), item => item.Text == nameof(Cursors.WaitCursor));
            list.PickAt(list.FindStringExact(nameof(Cursors.Cross)));
        }, shot: "editor-cursor");
        Assert.Same(Cursors.Cross, editor.EditValue(null, service, Cursors.Hand));
        Assert.True(service.Closed);

        // The keyboard: Down from the selected row, then Enter.
        service = new(dropDown: control =>
        {
            NTPickerList list = (NTPickerList)control;
            int index = list.SelectedIndex;
            service!.Window.KeyPress(Keys.Down);
            Assert.Equal(index + 1, list.SelectedIndex);
            service.Window.KeyPress(Keys.Enter);
        });
        Cursor picked = Assert.IsType<Cursor>(editor.EditValue(null, service, Cursors.Arrow));
        Assert.NotSame(Cursors.Arrow, picked);
        Assert.True(service.Closed);

        // No pick: the value stays.
        Assert.Same(Cursors.Help, editor.EditValue(null, new FakeService(dropDown: _ => { }), Cursors.Help));
    }

    [Fact]
    public void TheBorderSidesEditor_TogglesSides_AndEscapeKeepsTheValue()
    {
        BorderSidesEditor editor = new();
        FakeService? service = null;
        service = new(dropDown: control =>
        {
            BorderSidesEditor.BorderSidesUI ui = Assert.IsType<BorderSidesEditor.BorderSidesUI>(control);

            // A picker: four bars and two buttons, no check boxes.
            Assert.DoesNotContain(ui.Controls.Cast<Control>(), child => child is CheckBox);
            Assert.Equal(ToolStripStatusLabelBorderSides.Top, ui.Value);

            // A click on a bar turns its side on, and the drop-down stays open. A near miss counts.
            Rectangle left = ui.Bar(ToolStripStatusLabelBorderSides.Left);
            service!.Window.Click(left.X + left.Width / 2, left.Y + left.Height / 2);
            Rectangle bottom = ui.Bar(ToolStripStatusLabelBorderSides.Bottom);
            service.Window.Click(bottom.X + bottom.Width / 2, bottom.Bottom + 2);
            DoEvents();
            Assert.False(service.Closed);
            Assert.Equal(NTSidePicker.Side.Bottom, ui.FocusedSide);
            Snapshot(control.FindForm()!, "editor-border-sides");
        });
        Assert.Equal(
            ToolStripStatusLabelBorderSides.Top | ToolStripStatusLabelBorderSides.Left | ToolStripStatusLabelBorderSides.Bottom,
            editor.EditValue(null, service, ToolStripStatusLabelBorderSides.Top));

        // All: every side; None: no side. A click on a bar after All turns that one off.
        service = new(dropDown: control => Find<Button>(control, "all").PerformClick());
        Assert.Equal(ToolStripStatusLabelBorderSides.All, editor.EditValue(null, service, ToolStripStatusLabelBorderSides.Left));
        service = new(dropDown: control => Find<Button>(control, "none").PerformClick());
        Assert.Equal(ToolStripStatusLabelBorderSides.None, editor.EditValue(null, service, ToolStripStatusLabelBorderSides.All));
        service = new(dropDown: control =>
        {
            BorderSidesEditor.BorderSidesUI ui = (BorderSidesEditor.BorderSidesUI)control;
            Find<Button>(ui, "all").PerformClick();
            Rectangle top = ui.Bar(ToolStripStatusLabelBorderSides.Top);
            ui.PressAt(new Point(top.X + 1, top.Y + 1));
        });
        Assert.Equal(
            ToolStripStatusLabelBorderSides.Left | ToolStripStatusLabelBorderSides.Right | ToolStripStatusLabelBorderSides.Bottom,
            editor.EditValue(null, service, ToolStripStatusLabelBorderSides.None));

        // Escape drops the change, Enter keeps it.
        service = new(dropDown: control =>
        {
            Find<Button>(control, "all").PerformClick();
            service!.Window.KeyPress(Keys.Escape);
        });
        Assert.Equal(ToolStripStatusLabelBorderSides.Right, editor.EditValue(null, service, ToolStripStatusLabelBorderSides.Right));
        Assert.True(service.Closed);
        service = new(dropDown: control =>
        {
            Find<Button>(control, "all").PerformClick();
            service!.Window.KeyPress(Keys.Enter);
        });
        Assert.Equal(ToolStripStatusLabelBorderSides.All, editor.EditValue(null, service, ToolStripStatusLabelBorderSides.Right));
        Assert.True(service.Closed);
    }

    /// <summary>
    ///  The color picker is flat, one surface without frames around its lists and tabs; in the classic theme it keeps
    ///  its sunken boxes (pictures: screenshots/editor-color-*.png).
    /// </summary>
    [Theory]
    [InlineData("windows11-light", true)]
    [InlineData("windows11-dark", true)]
    [InlineData("classic", false)]
    public void TheColorPicker_IsFlat_ExceptInTheClassicTheme(string theme, bool flat)
    {
        if (theme == "windows11-dark")
        {
            Application.SetColorMode(SystemColorMode.Dark);
        }
        else
        {
            Application.SetTheme(theme);
        }

        ColorEditor editor = new();
        foreach ((string tab, Color color) in new[] { ("custom", Color.FromArgb(0x80, 0xFF, 0x80)), ("web", Color.Teal), ("system", SystemColors.Highlight) })
        {
            FakeService service = new(dropDown: control =>
            {
                TabControl tabs = control.Controls.OfType<TabControl>().Single();
                Assert.All(tabs.TabPages.Cast<TabPage>().Select(p => p.Controls[0]).OfType<ListBox>(), list => Assert.Equal(flat ? BorderStyle.None : BorderStyle.FixedSingle, list.BorderStyle));
                using Bitmap shot = Snapshot(control.FindForm()!, $"editor-color-{tab}-{theme}");

                // The strip beside the last tab and the page's edge are the lists' color.
                int window = NTTheme.Get(KnownColor.Window).ToArgb();
                Assert.Equal(flat, shot.GetPixel(control.Width - 2, 4).ToArgb() == window && shot.GetPixel(0, control.Height - 4).ToArgb() == window);
                if (tab == "system")
                {
                    // The system colors are the theme's.
                    ListBox list = (ListBox)tabs.SelectedTab!.Controls[0];
                    Rectangle item = list.GetItemRectangle(list.SelectedIndex);
                    Point swatch = control.PointToClient(list.PointToScreen(new Point(item.X + 14, item.Y + (item.Height / 2))));
                    Assert.Equal(NTTheme.Get(KnownColor.Highlight).ToArgb(), shot.GetPixel(swatch.X, swatch.Y).ToArgb());
                }
            });
            Assert.Equal(color, editor.EditValue(null, service, color));
        }
    }

    /// <summary>
    ///  The drop-downs side by side, each in a frame as the grid shows it, in the themes and at the scales: the
    ///  pictures are saved as screenshots/editor-drop-downs-*.png for a look. The filled bars of the pickers are
    ///  whole device pixels at every scale: their frame and their fill have the exact colors, with nothing blended
    ///  between them and the background.
    /// </summary>
    [Theory]
    [InlineData("windows11-light", 1f)]
    [InlineData("windows11-light", 1.25f)]
    [InlineData("windows11-light", 1.5f)]
    [InlineData("windows11-light", 2f)]
    [InlineData("windows11-dark", 1f)]
    [InlineData("windows11-dark", 1.5f)]
    [InlineData("windows11-dark", 2f)]
    [InlineData("classic", 1f)]
    [InlineData("macos-light", 1f)]
    public void TheDropDowns_InTheThemes_AndAtTheScales(string theme, float scale)
    {
        if (theme == "windows11-dark")
        {
            Application.SetColorMode(SystemColorMode.Dark);
        }
        else
        {
            Application.SetTheme(theme);
        }

        Platform.WindowScale = scale;
        try
        {
            AnchorEditor.AnchorUI anchor = new(AnchorStyles.Top | AnchorStyles.Left, null);
            BorderSidesEditor.BorderSidesUI sides = new(ToolStripStatusLabelBorderSides.Top | ToolStripStatusLabelBorderSides.Right, null);
            Control[] dropDowns =
            [
                anchor,
                sides,
                new DockEditor.DockUI(DockStyle.Fill, null),
                new ContentAlignmentEditor.AlignmentUI(ContentAlignment.MiddleLeft, null),
                new ShortcutKeysEditor.ShortcutDropDown(Keys.Control | Keys.S, null),
                new NTPickerList(null, CursorEditor.Items(), 1, new Size(32, 32), framed: true, maxRows: 8),
            ];
            using Form host = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
            int x = 8;
            foreach (Control dropDown in dropDowns)
            {
                // The frame of the grid's drop-down: one unit around the control.
                Panel frame = new() { BackColor = SystemColors.WindowFrame, Bounds = new Rectangle(x, 8, dropDown.Width + 2, dropDown.Height + 2) };
                dropDown.Location = new Point(1, 1);
                frame.Controls.Add(dropDown);
                host.Controls.Add(frame);
                x = frame.Right + 8;
            }

            host.ClientSize = new Size(x, dropDowns.Max(dropDown => dropDown.Height) + 18);
            host.Show();
            anchor.Focus();
            DoEvents();
            Bitmap shot = Snapshot(host, $"editor-drop-downs-{theme}-{(int)(scale * 100)}");
            Assert.Equal((int)MathF.Round(host.ClientSize.Width * scale), shot.Width);

            // The bars that are on, in both pickers: their frame around their fill, the background right outside;
            // the bars that are off keep the background inside. In a light theme the colors are Classic's.
            if (theme == "windows11-light")
            {
                Assert.Equal(Color.FromArgb(0xA0, 0xA0, 0xA0).ToArgb(), NTSidePicker.OnColor.ToArgb());
                Assert.Equal(Color.FromArgb(0x64, 0x64, 0x64).ToArgb(), NTSidePicker.OnFrameColor.ToArgb());
            }

            // Classic's edges in every theme: the box sunken (its shadow outside its dark shadow, top and left), the
            // block a raised button (its light edges top and left, its face, its dark ones bottom and right).
            if (scale == 1f)
            {
                Point at = anchor.Parent!.Location + new Size(anchor.Location);
                Rectangle block = anchor.BlockBounds;
                int row = at.Y + block.Y + block.Height / 2;
                int Across(int x) => shot.GetPixel(at.X + x, row).ToArgb();
                static int Theme(KnownColor color) => NTTheme.Get(color).ToArgb();
                Assert.Equal(
                    [Theme(KnownColor.ControlDark), Theme(KnownColor.ControlDarkDark)],
                    new[] { Across(0), Across(1) });
                Assert.Equal(
                    [Theme(KnownColor.ControlLightLight), Theme(KnownColor.ControlLight), Theme(KnownColor.Control)],
                    new[] { Across(block.X), Across(block.X + 1), Across(block.X + 2) });
                Assert.Equal(
                    [Theme(KnownColor.ControlDark), Theme(KnownColor.ControlDarkDark)],
                    new[] { Across(block.Right - 2), Across(block.Right - 1) });
            }

            (Control Picker, Rectangle Bar, bool On)[] bars =
            [
                (anchor, anchor.Bar(AnchorStyles.Top), true),
                (anchor, anchor.Bar(AnchorStyles.Left), true),
                (anchor, anchor.Bar(AnchorStyles.Right), false),
                (sides, sides.Bar(ToolStripStatusLabelBorderSides.Top), true),
                (sides, sides.Bar(ToolStripStatusLabelBorderSides.Right), true),
                (sides, sides.Bar(ToolStripStatusLabelBorderSides.Bottom), false),
            ];
            foreach ((Control picker, Rectangle bar, bool on) in bars)
            {
                Point origin = picker.Parent!.Location + new Size(picker.Location);
                bool wide = bar.Width > bar.Height;

                // Across the bar, through its middle: from outside, over its edge, to its middle.
                int along = (int)(((wide ? origin.X + bar.X + bar.Width / 2f : origin.Y + bar.Y + bar.Height / 2f) + 0.5f) * scale);
                // The edge as NTPixelGrid.ToDeviceByCenters has it: an edge at a half pixel starts at the pixel before.
                int edge = (int)MathF.Ceiling((wide ? origin.Y + bar.Y : origin.X + bar.X) * scale - 0.5f);
                int middle = (int)((wide ? origin.Y + bar.Y + bar.Height / 2f : origin.X + bar.X + bar.Width / 2f) * scale);
                Color At(int across) => wide ? shot.GetPixel(along, across) : shot.GetPixel(across, along);
                Assert.Equal(SystemColors.Window.ToArgb(), At(edge - 1).ToArgb());
                if (on)
                {
                    Assert.Equal(NTSidePicker.OnFrameColor.ToArgb(), At(edge).ToArgb());
                    Assert.Equal(NTSidePicker.OnColor.ToArgb(), At(middle).ToArgb());
                }
                else if (picker != anchor || bar != anchor.Bar(AnchorStyles.Top))
                {
                    Assert.Equal(SystemColors.Window.ToArgb(), At(middle).ToArgb());
                }
            }
        }
        finally
        {
            Platform.WindowScale = 1f;
            Application.SetColorMode(SystemColorMode.Classic);
            Application.ResetTheme();
        }
    }

    /// <summary>
    ///  The keys of the picker are those of Classic's anchor editor: the focus starts on the top bar, the arrow keys
    ///  go to the bar of their direction (and down to None and All), Tab goes round, Space turns the focused side
    ///  over or presses the focused button, Enter takes the sides and Escape keeps the value.
    /// </summary>
    [Fact]
    public void TheBorderSidesEditor_IsDrivenWithTheKeyboard()
    {
        BorderSidesEditor editor = new();
        FakeService? service = null;
        service = new(dropDown: control =>
        {
            BorderSidesEditor.BorderSidesUI ui = (BorderSidesEditor.BorderSidesUI)control;
            Platform.Headless.HeadlessWindow window = service!.Window;
            Assert.Equal(NTSidePicker.Side.Top, ui.FocusedSide);
            window.KeyPress(Keys.Space);
            Assert.Equal(ToolStripStatusLabelBorderSides.None, ui.Value);
            window.KeyPress(Keys.Right);
            Assert.Equal(NTSidePicker.Side.Right, ui.FocusedSide);
            window.KeyPress(Keys.Space);
            window.KeyPress(Keys.Down);
            Assert.Equal(NTSidePicker.Side.Bottom, ui.FocusedSide);
            window.KeyPress(Keys.Left);
            Assert.Equal(NTSidePicker.Side.Left, ui.FocusedSide);
            window.KeyPress(Keys.Space);
            Assert.Equal(ToolStripStatusLabelBorderSides.Left | ToolStripStatusLabelBorderSides.Right, ui.Value);

            // Tab goes round: left, top, right, bottom, None, All, left.
            window.KeyPress(Keys.Tab);
            Assert.Equal(NTSidePicker.Side.Top, ui.FocusedSide);
            window.KeyPress(Keys.Tab);
            window.KeyPress(Keys.Tab);
            Assert.Equal(NTSidePicker.Side.Bottom, ui.FocusedSide);
            window.KeyPress(Keys.Tab);
            Assert.True(Find<Button>(ui, "none").Focused);
            window.KeyPress(Keys.Tab);
            Assert.True(Find<Button>(ui, "all").Focused);
            window.KeyPress(Keys.Tab);
            Assert.Equal(NTSidePicker.Side.Left, ui.FocusedSide);
            window.KeyPress(Keys.Tab | Keys.Shift);
            Assert.True(Find<Button>(ui, "all").Focused);

            // Between the buttons with Left and Right, back to the picture with Up; down from the bottom bar again.
            window.KeyPress(Keys.Left);
            Assert.True(Find<Button>(ui, "none").Focused);
            window.KeyPress(Keys.Up);
            Assert.Equal(NTSidePicker.Side.Bottom, ui.FocusedSide);
            window.KeyPress(Keys.Down);
            Assert.True(Find<Button>(ui, "none").Focused);
            Assert.False(service.Closed);
            Assert.Equal(ToolStripStatusLabelBorderSides.Left | ToolStripStatusLabelBorderSides.Right, ui.Value);
            window.KeyPress(Keys.Up);
            window.KeyPress(Keys.Enter);
            Assert.True(service.Closed);
        });
        Assert.Equal(
            ToolStripStatusLabelBorderSides.Left | ToolStripStatusLabelBorderSides.Right,
            editor.EditValue(null, service, ToolStripStatusLabelBorderSides.Top));

        // Enter on a focused button presses it (the rule of the drop-downs) and the drop-down stays open.
        service = new(dropDown: control =>
        {
            Find<Button>(control, "all").Focus();
            DoEvents();
            service!.Window.KeyPress(Keys.Enter);
            Assert.False(service.Closed);
            Assert.Equal(ToolStripStatusLabelBorderSides.All, ((BorderSidesEditor.BorderSidesUI)control).Value);
        });
        Assert.Equal(ToolStripStatusLabelBorderSides.All, editor.EditValue(null, service, ToolStripStatusLabelBorderSides.None));

        // Escape after the keys: the value stays.
        service = new(dropDown: control =>
        {
            service!.Window.KeyPress(Keys.Space);
            service.Window.KeyPress(Keys.Escape);
            Assert.True(service.Closed);
        });
        Assert.Equal(ToolStripStatusLabelBorderSides.Bottom, editor.EditValue(null, service, ToolStripStatusLabelBorderSides.Bottom));
    }

    /// <summary>The anchor editor as Classic's: the bars are toggled and the drop-down stays open; Enter takes, Escape keeps.</summary>
    [Fact]
    public void TheAnchorEditor_TogglesWithMouseAndKeys_EnterTakes_EscapeKeeps()
    {
        AnchorEditor editor = new();
        FakeService? service = null;
        service = new(dropDown: control =>
        {
            AnchorEditor.AnchorUI ui = Assert.IsType<AnchorEditor.AnchorUI>(control);
            Assert.Equal(new Size(90, 90), ui.Size);
            Assert.Equal(NTSidePicker.Side.Top, ui.FocusedSide);
            Rectangle right = ui.Bar(AnchorStyles.Right);
            service!.Window.Click(right.X + right.Width / 2, right.Y + right.Height / 2);
            DoEvents();
            Assert.False(service.Closed);
            Assert.Equal(AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ui.Value);
            Assert.Equal(NTSidePicker.Side.Right, ui.FocusedSide);
            Snapshot(control.FindForm()!, "editor-anchor");

            // Up goes to the top bar, Space releases it; Tab goes on to the right bar.
            service.Window.KeyPress(Keys.Up);
            Assert.Equal(NTSidePicker.Side.Top, ui.FocusedSide);
            service.Window.KeyPress(Keys.Space);
            service.Window.KeyPress(Keys.Tab);
            Assert.Equal(NTSidePicker.Side.Right, ui.FocusedSide);
            service.Window.KeyPress(Keys.Enter);
            Assert.True(service.Closed);
        });
        Assert.Equal(AnchorStyles.Left | AnchorStyles.Right, editor.EditValue(null, service, AnchorStyles.Top | AnchorStyles.Left));

        service = new(dropDown: control =>
        {
            service!.Window.KeyPress(Keys.Space);
            Assert.Equal(AnchorStyles.Left, ((AnchorEditor.AnchorUI)control).Value);
            service.Window.KeyPress(Keys.Escape);
            Assert.True(service.Closed);
        });
        Assert.Equal(AnchorStyles.Top | AnchorStyles.Left, editor.EditValue(null, service, AnchorStyles.Top | AnchorStyles.Left));

        // A click outside closes the drop-down without Enter: the anchors shown are taken.
        service = new(dropDown: control => service!.Window.KeyPress(Keys.Space));
        Assert.Equal(AnchorStyles.Left, editor.EditValue(null, service, AnchorStyles.Top | AnchorStyles.Left));

        // A wider drop-down (the grid makes it as wide as the value column): the block and the bars follow.
        using AnchorEditor.AnchorUI wide = new(AnchorStyles.None, null) { Size = new Size(200, 120) };
        wide.PerformLayout();
        Assert.Equal(new Rectangle(2, 55, 28, 10), wide.Bar(AnchorStyles.Left));
        Assert.Equal(new Rectangle(170, 55, 28, 10), wide.Bar(AnchorStyles.Right));
        Assert.Equal(new Rectangle(95, 2, 10, 28), wide.Bar(AnchorStyles.Top));
        Assert.Equal(new Rectangle(95, 90, 10, 28), wide.Bar(AnchorStyles.Bottom));
    }

    /// <summary>The dock editor as Classic's: the arrow keys and Tab move between the buttons, Enter or Space picks, Escape keeps.</summary>
    [Fact]
    public void TheDockEditor_IsDrivenWithTheKeyboard()
    {
        DockEditor editor = new();
        FakeService? service = null;
        service = new(dropDown: control =>
        {
            DockEditor.DockUI ui = Assert.IsType<DockEditor.DockUI>(control);
            Assert.Equal(new Size(94, 116), ui.Size);
            Assert.Equal(new Rectangle(0, 0, 94, 20), ui.Cell(DockStyle.Top));
            Assert.Equal(new Rectangle(20, 20, 54, 52), ui.Cell(DockStyle.Fill));
            Assert.Equal(new Rectangle(0, 92, 94, 24), ui.Cell(DockStyle.None));
            Snapshot(control.FindForm()!, "editor-dock");

            // From None: up to Bottom and Fill, left to Left; up from Left is as from Fill.
            Assert.Equal(DockStyle.None, ui.FocusedCell);
            service!.Window.KeyPress(Keys.Up);
            Assert.Equal(DockStyle.Bottom, ui.FocusedCell);
            service.Window.KeyPress(Keys.Up);
            Assert.Equal(DockStyle.Fill, ui.FocusedCell);
            service.Window.KeyPress(Keys.Left);
            service.Window.KeyPress(Keys.Left);
            Assert.Equal(DockStyle.Left, ui.FocusedCell);
            service.Window.KeyPress(Keys.Up);
            Assert.Equal(DockStyle.Top, ui.FocusedCell);

            // Tab: top, left, fill, right, bottom, none, and around.
            service.Window.KeyPress(Keys.Tab);
            Assert.Equal(DockStyle.Left, ui.FocusedCell);
            service.Window.KeyPress(Keys.Tab | Keys.Shift);
            service.Window.KeyPress(Keys.Tab | Keys.Shift);
            Assert.Equal(DockStyle.None, ui.FocusedCell);
            service.Window.KeyPress(Keys.Tab);
            service.Window.KeyPress(Keys.Tab);
            Assert.False(service.Closed);
            service.Window.KeyPress(Keys.Space);
            Assert.True(service.Closed);
        });
        Assert.Equal(DockStyle.Left, editor.EditValue(null, service, DockStyle.None));

        // Moving the focus picks nothing: closed without Enter, the value stays.
        service = new(dropDown: control => service!.Window.KeyPress(Keys.Up));
        Assert.Equal(DockStyle.Fill, editor.EditValue(null, service, DockStyle.Fill));

        // A click with the mouse.
        service = new(dropDown: control =>
        {
            Rectangle right = ((DockEditor.DockUI)control).Cell(DockStyle.Right);
            service!.Window.Click(right.X + right.Width / 2, right.Y + right.Height / 2);
        });
        Assert.Equal(DockStyle.Right, editor.EditValue(null, service, DockStyle.Top));
        Assert.True(service.Closed);
    }

    [Fact]
    public void TheShortcutKeysEditor_CombinesModifiersAndKey_AndResetIsNone()
    {
        ShortcutKeysEditor editor = new();
        FakeService service = new(dropDown: control =>
        {
            ShortcutKeysEditor.ShortcutDropDown ui = Assert.IsType<ShortcutKeysEditor.ShortcutDropDown>(control);
            Assert.True(Find<CheckBox>(ui, "Control").Checked);
            Assert.False(Find<CheckBox>(ui, "Shift").Checked);
            ComboBox keys = Find<ComboBox>(ui, "keys");
            Assert.Equal("S", keys.SelectedItem);
            Assert.Equal(Keys.Control | Keys.S, ui.Value);
            Find<CheckBox>(ui, "Shift").Checked = true;
            keys.SelectedIndex = keys.FindStringExact("F5");
            Assert.Equal(Keys.Control | Keys.Shift | Keys.F5, ui.Value);

            // Classic's layout: the three modifiers in a row, the list of keys with Reset beside it.
            Assert.Equal(Find<CheckBox>(ui, "Control").Top, Find<CheckBox>(ui, "Alt").Top);
            Assert.Equal(keys.Top, Find<Button>(ui, "reset").Top);
            Assert.True(keys.Right < Find<Button>(ui, "reset").Left);
        }, shot: "editor-shortcut-keys");
        Assert.Equal(Keys.Control | Keys.Shift | Keys.F5, editor.EditValue(null, service, Keys.Control | Keys.S));

        service = new(dropDown: control => Find<Button>(control, "reset").PerformClick());
        Assert.Equal(Keys.None, editor.EditValue(null, service, Keys.Alt | Keys.F4));

        // Modifiers without a key are no shortcut; a key the list does not offer is kept.
        service = new(dropDown: control => Find<ComboBox>(control, "keys").SelectedIndex = 0);
        Assert.Equal(Keys.None, editor.EditValue(null, service, Keys.Control | Keys.A));
        Assert.Equal(Keys.Control | Keys.Pause, editor.EditValue(null, new FakeService(dropDown: _ => { }), Keys.Control | Keys.Pause));

        // Escape keeps the value.
        service = new(dropDown: control =>
        {
            Find<Button>(control, "reset").PerformClick();
            service!.Window.KeyPress(Keys.Escape);
        });
        Assert.Equal(Keys.Control | Keys.N, editor.EditValue(null, service, Keys.Control | Keys.N));

        // Enter in the list of keys (where the focus starts) takes the combination and closes the drop-down.
        service = new(dropDown: control =>
        {
            ComboBox keys = Find<ComboBox>(control, "keys");
            Assert.True(keys.Focused);
            keys.SelectedIndex = keys.FindStringExact("F6");
            service!.Window.KeyPress(Keys.Enter);
            Assert.True(service.Closed);
        });
        Assert.Equal(Keys.Control | Keys.F6, editor.EditValue(null, service, Keys.Control | Keys.N));

        // With the list open, Enter picks the key and closes the drop-down with it.
        service = new(dropDown: control =>
        {
            ComboBox keys = Find<ComboBox>(control, "keys");
            keys.DroppedDown = true;
            keys.SelectedIndex = keys.FindStringExact("F7");
            service!.Window.KeyPress(Keys.Enter);
            Assert.True(service.Closed);
        });
        Assert.Equal(Keys.Control | Keys.F7, editor.EditValue(null, service, Keys.Control | Keys.N));
    }

    [Fact]
    public void TheMaskedTextEditor_TypesWithTheMaskOfTheBoxEdited()
    {
        using MaskedTextBox masked = new() { Mask = "00-00", PromptChar = '#', ResetOnSpace = false, SkipLiterals = false, InsertKeyMode = InsertKeyMode.Overwrite };
        FakeContext context = new(masked, nameof(MaskedTextBox.Text));
        UITypeEditor editor = EditorOf(masked, nameof(MaskedTextBox.Text))!;
        FakeService service = new(dropDown: control =>
        {
            MaskedTextBox box = Find<MaskedTextBox>(control, "text");
            Assert.Equal("00-00", box.Mask);
            Assert.Equal('#', box.PromptChar);
            Assert.False(box.ResetOnSpace);
            Assert.False(box.SkipLiterals);
            Assert.Equal(InsertKeyMode.Overwrite, box.InsertKeyMode);
            box.Text = "1234";
        }, shot: "editor-masked-text");
        Assert.Equal("12-34", editor.EditValue(context, service, ""));

        service = new(dropDown: control =>
        {
            Find<MaskedTextBox>(control, "text").Text = "99";
            service!.Window.KeyPress(Keys.Escape);
        });
        Assert.Equal("12-34", editor.EditValue(context, service, "12-34"));
    }

    [Fact]
    public void TheImageIndexEditor_ListsTheImagesOfTheRelatedList_ByIndexAndByKey()
    {
        using ImageList images = new();
        images.Images.Add("red", Swatch(Color.Red));
        images.Images.Add(Swatch(Color.Green));
        images.Images.Add("blue", Swatch(Color.Blue));
        using Button button = new() { ImageList = images };

        // By index: (none) and the three images.
        FakeContext context = new(button, nameof(Button.ImageIndex));
        UITypeEditor editor = EditorOf(button, nameof(Button.ImageIndex))!;
        Assert.True(editor.GetPaintValueSupported(context));
        FakeService service = new(dropDown: control =>
        {
            NTPickerList list = Assert.IsType<NTPickerList>(control);
            Assert.Equal(4, list.Items.Count);
            Assert.Equal(1, list.SelectedIndex);
            list.PickAt(3);
        }, shot: "editor-image-index");
        Assert.Equal(2, editor.EditValue(context, service, 0));
        service = new(dropDown: control => ((NTPickerList)control).PickAt(0));
        Assert.Equal(-1, editor.EditValue(context, service, 2));

        // By key: (none) and the images that have a name.
        context = new(button, nameof(Button.ImageKey));
        service = new(dropDown: control =>
        {
            NTPickerList list = (NTPickerList)control;
            Assert.Equal(["(none)", "red", "blue"], list.Items.Cast<NTPickerList.Item>().Select(item => item.Text));
            list.PickAt(2);
        });
        Assert.Equal("blue", editor.EditValue(context, service, ""));

        // The list of a tree node is its tree's; of a tab page its tab control's.
        using TreeView tree = new() { ImageList = images };
        TreeNode node = tree.Nodes.Add("node");
        Assert.Same(images, ImageIndexEditor.NTFindImageList(new FakeContext(node, nameof(TreeNode.ImageIndex))));
        using TabControl tabs = new() { ImageList = images };
        TabPage page = new();
        tabs.TabPages.Add(page);
        Assert.Same(images, ImageIndexEditor.NTFindImageList(new FakeContext(page, nameof(TabPage.ImageIndex))));

        // No image list: a hint that cannot be picked, and the value stays.
        using Button plain = new();
        context = new(plain, nameof(Button.ImageIndex));
        Assert.False(editor.GetPaintValueSupported(context));
        service = new(dropDown: control =>
        {
            NTPickerList list = (NTPickerList)control;
            Assert.Equal(2, list.Items.Count);
            Assert.False(((NTPickerList.Item)list.Items[1]).Enabled);
            list.PickAt(1);
        }, shot: "editor-image-index-none");
        Assert.Equal(-1, editor.EditValue(context, service, -1));
        Assert.False(service.Closed);
    }

    [Fact]
    public void TheDataMemberEditors_ListTheFieldsAndTheListsOfTheDataSource()
    {
        Customer[] customers = [new Customer { Name = "Ada" }];
        using ListBox list = new() { DataSource = customers };
        FakeContext context = new(list, nameof(ListBox.DisplayMember));
        UITypeEditor editor = EditorOf(list, nameof(ListBox.DisplayMember))!;
        FakeService service = new(dropDown: control =>
        {
            NTPickerList picker = Assert.IsType<NTPickerList>(control);
            Assert.Equal(["(none)", nameof(Customer.Name), nameof(Customer.City), nameof(Customer.Orders)], picker.Items.Cast<NTPickerList.Item>().Select(item => item.Text));
            Assert.Equal(1, picker.SelectedIndex);
            picker.PickAt(2);
        }, shot: "editor-data-member");
        Assert.Equal(nameof(Customer.City), editor.EditValue(context, service, nameof(Customer.Name)));
        service = new(dropDown: control => ((NTPickerList)control).PickAt(0));
        Assert.Equal("", editor.EditValue(context, service, nameof(Customer.Name)));

        // The lists of a data source: the members that are lists.
        using BindingSource binding = new() { DataSource = customers };
        context = new(binding, nameof(BindingSource.DataMember));
        editor = EditorOf(binding, nameof(BindingSource.DataMember))!;
        service = new(dropDown: control =>
        {
            NTPickerList picker = (NTPickerList)control;
            Assert.Equal(["(none)", nameof(Customer.Orders)], picker.Items.Cast<NTPickerList.Item>().Select(item => item.Text));
            picker.PickAt(1);
        });
        Assert.Equal(nameof(Customer.Orders), editor.EditValue(context, service, ""));

        // A column of a bound grid: the fields of the grid's list.
        using DataGridView grid = new() { AutoGenerateColumns = false, DataSource = customers };
        DataGridViewTextBoxColumn column = new();
        grid.Columns.Add(column);
        context = new(column, nameof(DataGridViewColumn.DataPropertyName));
        editor = EditorOf(column, nameof(DataGridViewColumn.DataPropertyName))!;
        service = new(dropDown: control => ((NTPickerList)control).PickAt(((NTPickerList)control).FindStringExact(nameof(Customer.City))));
        Assert.Equal(nameof(Customer.City), editor.EditValue(context, service, ""));

        // No data source: a hint that cannot be picked.
        using ListBox unbound = new();
        service = new(dropDown: control =>
        {
            NTPickerList picker = (NTPickerList)control;
            Assert.False(((NTPickerList.Item)picker.Items[1]).Enabled);
            picker.PickAt(1);
        });
        Assert.Equal("x", new DataMemberFieldEditor().EditValue(new FakeContext(unbound, nameof(ListBox.DisplayMember)), service, "x"));
        Assert.False(service.Closed);
    }

    // Dialogs --------------------------------------------------------------------------------------------------

    [Fact]
    public void TheLinkAreaEditor_TakesTheSelectionOfTheText_OrTheNumbers()
    {
        using LinkLabel link = new() { Text = "Visit the web site for more." };
        FakeContext context = new(link, nameof(LinkLabel.LinkArea));
        UITypeEditor editor = EditorOf(link, nameof(LinkLabel.LinkArea))!;
        FakeService service = new(dialog: form =>
        {
            LinkAreaDialog dialog = Assert.IsType<LinkAreaDialog>(form);
            TextBox text = Find<TextBox>(dialog, "text");
            Assert.Equal(link.Text, text.Text);
            Assert.Equal(0, text.SelectionStart);
            Assert.Equal(5, text.SelectionLength);
            dialog.SelectText(10, 8);
            Assert.Equal(10, Find<NumericUpDown>(dialog, "start").Value);
            Assert.Equal(8, Find<NumericUpDown>(dialog, "length").Value);
            return DialogResult.OK;
        }, shot: "editor-link-area");
        Assert.Equal(new LinkArea(10, 8), editor.EditValue(context, service, new LinkArea(0, 5)));

        // The numbers set the selection; the length stays inside the text.
        service = new(dialog: form =>
        {
            Find<NumericUpDown>(form, "start").Value = 20;
            Find<NumericUpDown>(form, "length").Value = 8;
            Assert.Equal(20, Find<TextBox>(form, "text").SelectionStart);
            Assert.Equal(8, Find<TextBox>(form, "text").SelectionLength);
            return DialogResult.OK;
        });
        Assert.Equal(new LinkArea(20, 8), editor.EditValue(context, service, new LinkArea(0, 5)));
        Assert.Equal(new LinkArea(0, 5), editor.EditValue(context, new FakeService(dialog: _ => DialogResult.Cancel), new LinkArea(0, 5)));

        // Without the label (no context): the numbers alone.
        service = new(dialog: form =>
        {
            Assert.False(Find<TextBox>(form, "text").Enabled);
            Find<NumericUpDown>(form, "start").Value = 3;
            Find<NumericUpDown>(form, "length").Value = 4;
            return DialogResult.OK;
        });
        Assert.Equal(new LinkArea(3, 4), new LinkAreaEditor().EditValue(null, service, new LinkArea(0, 0)));
    }

    [Fact]
    public void TheMaskEditor_OffersMasks_TakesACustomOne_AndRefusesAnInvalidOne()
    {
        MaskPropertyEditor editor = new();
        FakeService service = new(dialog: form =>
        {
            ListView masks = Find<ListView>(form, "masks");
            Assert.Equal(MaskDialog.Masks.Count + 1, masks.Items.Count);

            // The current mask is one of the list: its row is selected.
            Assert.Equal("00/00/0000", masks.SelectedItems[0].SubItems[1].Text);
            ((MaskDialog)form).SelectRow(1);
            Assert.Equal(1, Assert.Single(masks.SelectedItems.Cast<ListViewItem>()).Index);
            Assert.Equal("(999) 000-0000", Find<TextBox>(form, "mask").Text);
            Assert.Equal("(999) 000-0000", Find<MaskedTextBox>(form, "preview").Mask);
            return DialogResult.OK;
        }, shot: "editor-mask");
        Assert.Equal("(999) 000-0000", editor.EditValue(null, service, "00/00/0000"));

        // A mask typed: the Custom row is selected, the preview follows.
        service = new(dialog: form =>
        {
            ListView masks = Find<ListView>(form, "masks");
            Find<TextBox>(form, "mask").Text = "LL-000";
            Assert.Equal(masks.Items.Count - 1, Assert.Single(masks.SelectedItems.Cast<ListViewItem>()).Index);
            Assert.Equal("LL-000", Find<MaskedTextBox>(form, "preview").Mask);
            Assert.True(Find<Button>(form, "ok").Enabled);
            return DialogResult.OK;
        });
        Assert.Equal("LL-000", editor.EditValue(null, service, ""));
        Assert.Equal("keep", editor.EditValue(null, new FakeService(dialog: _ => DialogResult.Cancel), "keep"));
    }

    [Fact]
    public void TheCellStyleEditor_ReturnsAnEditedCopy_AndCancelKeepsTheStyle()
    {
        DataGridViewCellStyle style = new() { BackColor = Color.LightYellow, Format = "N2", Alignment = DataGridViewContentAlignment.MiddleRight };
        DataGridViewCellStyleEditor editor = new();
        FakeService service = new(dialog: form =>
        {
            CellStyleDialog dialog = Assert.IsType<CellStyleDialog>(form);
            Assert.NotSame(style, dialog.Style);
            Assert.Equal(style, dialog.Style);
            Assert.Same(dialog.Style, Find<PropertyGrid>(dialog, "properties").SelectedObject);
            dialog.Style.ForeColor = Color.Navy;
            dialog.RefreshPreview();
            return DialogResult.OK;
        }, shot: "editor-cell-style");
        DataGridViewCellStyle edited = Assert.IsType<DataGridViewCellStyle>(editor.EditValue(null, service, style));
        Assert.NotSame(style, edited);
        Assert.Equal(Color.Navy, edited.ForeColor);
        Assert.Equal(Color.LightYellow, edited.BackColor);
        Assert.True(style.ForeColor.IsEmpty);

        Assert.Same(style, editor.EditValue(null, new FakeService(dialog: _ => DialogResult.Cancel), style));
    }

    /// <summary>The format dialog is a list dialog: it grows from its first size, and a one-line option has its label on the left.</summary>
    [Fact]
    public void TheFormatStringDialog_Resizes_AndPutsOneLineLabelsBesideTheirFields()
    {
        using FormatStringDialog dialog = new("N2");
        dialog.Show();
        DoEvents();
        Assert.Equal(FormBorderStyle.Sizable, dialog.FormBorderStyle);
        Assert.False(dialog.MinimumSize.IsEmpty);
        Snapshot(dialog, "editor-format-numeric");

        NumericUpDown decimals = Find<NumericUpDown>(dialog, "decimals");
        Label detail = Find<Label>(dialog, "detail");
        Assert.Equal("Decimal places:", detail.Text);
        Assert.Equal(decimals.Top, detail.Top);
        Assert.Equal(decimals.Height, detail.Height);
        Assert.True(detail.Right <= decimals.Left);
        Assert.True(detail.Left >= Find<ListBox>(dialog, "formatType").Right);

        Button cancel = Find<Button>(dialog, "cancel");
        ListBox types = Find<ListBox>(dialog, "formatType");
        Label sample = Find<Label>(dialog, "sample");
        int cancelRight = cancel.Right;
        int typesBottom = types.Bottom;
        int sampleRight = sample.Right;
        int decimalsLeft = decimals.Left;
        dialog.ClientSize = new Size(dialog.ClientSize.Width + 80, dialog.ClientSize.Height + 50);
        DoEvents();
        Assert.Equal(cancelRight + 80, cancel.Right);
        Assert.Equal(typesBottom + 50, types.Bottom);
        Assert.Equal(sampleRight + 80, sample.Right);
        Assert.Equal(decimalsLeft, decimals.Left);
        Snapshot(dialog, "editor-format-numeric-wide");

        types.SelectedItem = "Custom";
        DoEvents();
        TextBox custom = Find<TextBox>(dialog, "custom");
        Assert.Equal("Format:", detail.Text);
        Assert.Equal(custom.Top, detail.Top);
        Assert.Equal(detail.Height, custom.Height);
        Assert.True(detail.Right <= custom.Left);
        int customRight = custom.Right;
        dialog.ClientSize = new Size(dialog.ClientSize.Width + 40, dialog.ClientSize.Height);
        DoEvents();
        Assert.Equal(customRight + 40, custom.Right);
        Snapshot(dialog, "editor-format-custom-wide");

        types.SelectedItem = "Date Time";
        DoEvents();
        ListBox dates = Find<ListBox>(dialog, "dateFormats");
        Assert.Equal("Type:", detail.Text);
        Assert.True(detail.Bottom <= dates.Top);
        Assert.Equal(dates.Left, detail.Left);
        int datesBottom = dates.Bottom;
        int datesRight = dates.Right;
        dialog.ClientSize = new Size(dialog.ClientSize.Width + 20, dialog.ClientSize.Height + 30);
        DoEvents();
        Assert.Equal(datesBottom + 30, dates.Bottom);
        Assert.Equal(datesRight + 20, dates.Right);
        Snapshot(dialog, "editor-format-datetime");
    }

    /// <summary>Widening the Cell Style dialog widens both preview samples; the spare width is not left empty.</summary>
    [Fact]
    public void TheCellStylePreview_SplitsTheExtraWidth()
    {
        using CellStyleDialog dialog = new(new DataGridViewCellStyle());
        dialog.Show();
        DoEvents();
        Control normal = Find<Control>(dialog, "normal");
        Control selected = Find<Control>(dialog, "selected");
        int normalWidth = normal.Width;
        int selectedWidth = selected.Width;
        int normalLeft = normal.Left;
        Assert.True(normalWidth > 40);
        Assert.InRange(Math.Abs(normalWidth - selectedWidth), 0, 1);
        Assert.True(selected.Left > normal.Right);
        Snapshot(dialog, "editor-cell-style-initial");

        dialog.ClientSize = new Size(dialog.ClientSize.Width + 100, dialog.ClientSize.Height);
        DoEvents();
        Assert.Equal(normalLeft, normal.Left);
        Assert.True(normal.Width >= normalWidth + 40, $"normal grew from {normalWidth} to {normal.Width}");
        Assert.True(selected.Width >= selectedWidth + 40, $"selected grew from {selectedWidth} to {selected.Width}");
        Assert.InRange(Math.Abs(normal.Width - selected.Width), 0, 1);
        Assert.True(selected.Left > normal.Right);
        Snapshot(dialog, "editor-cell-style-wide");
    }

    /// <summary>The multiline drop-down is as wide as its instruction line, and cannot be made narrower than that line.</summary>
    [Fact]
    public void TheMultilineStringDropDown_IsAtLeastAsWideAsItsHint()
    {
        using MultilineStringEditor.MultilineUI ui = new("text", null);
        Label hint = Assert.Single(ui.Controls.OfType<Label>());
        int needed = TextRenderer.MeasureText(hint.Text, hint.Font).Width + hint.Padding.Horizontal;
        Assert.False(hint.AutoEllipsis);
        Assert.True(ui.Width >= needed, $"drop-down is {ui.Width}, the hint needs {needed}");
        Assert.True(ui.MinimumSize.Width >= needed, $"minimum is {ui.MinimumSize.Width}, the hint needs {needed}");
        Assert.True(ui.MinimumSize.Width > 160);
        using Form host = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = ui.Size,
        };
        host.Controls.Add(ui);
        host.Show();
        Snapshot(host, "editor-multiline-hint");

        // A longer translation, at the width the drop-down gives that line.
        Globalization.CultureInfo.CurrentUICulture = Globalization.CultureInfo.GetCultureInfo("de");
        using MultilineStringEditor.MultilineUI german = new("text", null);
        using Form germanHost = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = german.Size,
        };
        germanHost.Controls.Add(german);
        germanHost.Show();
        Snapshot(germanHost, "editor-multiline-hint-de");
    }

    [Fact]
    public void TheTreeNodeEditor_AddsMovesAndDeletesNodes_OnCopies()
    {
        using TreeView tree = new();
        TreeNode fruit = tree.Nodes.Add("Fruit");
        fruit.Nodes.Add("Apple");
        tree.Nodes.Add("Vegetables");
        UITypeEditor editor = EditorOf(tree, nameof(TreeView.Nodes))!;
        FakeService service = new(dialog: form =>
        {
            TreeNodeDialog dialog = Assert.IsType<TreeNodeDialog>(form);
            TreeView nodes = dialog.Tree;
            Assert.Equal(["Fruit", "Vegetables"], nodes.Nodes.Cast<TreeNode>().Select(node => node.Text));
            Assert.NotSame(fruit, nodes.Nodes[0]);
            Assert.Same(nodes.Nodes[0], Find<PropertyGrid>(dialog, "properties").SelectedObject);
            Assert.False(Find<Button>(dialog, "up").Enabled);

            // A child under Fruit, named after the count of nodes; then Fruit below Vegetables; then a root.
            Find<Button>(dialog, "addChild").PerformClick();
            Assert.Equal("Node3", nodes.SelectedNode!.Text);
            Assert.Same(nodes.Nodes[0], nodes.SelectedNode.Parent);
            nodes.SelectedNode = nodes.Nodes[0];
            Find<Button>(dialog, "down").PerformClick();
            Assert.Equal(["Vegetables", "Fruit"], nodes.Nodes.Cast<TreeNode>().Select(node => node.Text));
            Find<Button>(dialog, "addRoot").PerformClick();
            Assert.Equal(3, nodes.Nodes.Count);

            // Delete Vegetables.
            nodes.SelectedNode = nodes.Nodes[0];
            Find<Button>(dialog, "delete").PerformClick();
            Assert.Equal("Fruit", nodes.SelectedNode!.Text);
            return DialogResult.OK;
        }, shot: "editor-tree-nodes");

        Assert.Same(tree.Nodes, editor.EditValue(new FakeContext(tree, nameof(TreeView.Nodes)), service, tree.Nodes));
        Assert.Equal(["Fruit", "Node4"], tree.Nodes.Cast<TreeNode>().Select(node => node.Text));
        Assert.Equal(["Apple", "Node3"], tree.Nodes[0].Nodes.Cast<TreeNode>().Select(node => node.Text));
        Assert.Same(tree, tree.Nodes[0].TreeView);

        // Promote and demote: a level up, after the parent; a level down, the last child of the sibling above.
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            TreeNodeDialog dialog = (TreeNodeDialog)form;
            TreeView nodes = dialog.Tree;
            nodes.SelectedNode = nodes.Nodes[0];
            Assert.False(Find<Button>(dialog, "promote").Enabled);
            Assert.False(Find<Button>(dialog, "demote").Enabled);
            nodes.SelectedNode = nodes.Nodes[0].Nodes[0];
            Assert.True(Find<Button>(dialog, "promote").Enabled);
            Assert.False(Find<Button>(dialog, "demote").Enabled);
            Find<Button>(dialog, "promote").PerformClick();
            Assert.Equal(["Fruit", "Apple", "Node4"], nodes.Nodes.Cast<TreeNode>().Select(node => node.Text));
            Assert.Equal("Apple", nodes.SelectedNode!.Text);
            Assert.False(Find<Button>(dialog, "promote").Enabled);
            Assert.True(Find<Button>(dialog, "demote").Enabled);
            nodes.SelectedNode = nodes.Nodes[2];
            Find<Button>(dialog, "demote").PerformClick();
            Assert.Equal("Node4", nodes.SelectedNode!.Text);
            Assert.Equal("Apple", nodes.SelectedNode.Parent!.Text);
            return DialogResult.OK;
        }), tree.Nodes);
        Assert.Equal(["Fruit", "Apple"], tree.Nodes.Cast<TreeNode>().Select(node => node.Text));
        Assert.Equal(["Node3"], tree.Nodes[0].Nodes.Cast<TreeNode>().Select(node => node.Text));
        Assert.Equal(["Node4"], tree.Nodes[1].Nodes.Cast<TreeNode>().Select(node => node.Text));

        // Cancel: the nodes are the ones that were there.
        TreeNode first = tree.Nodes[0];
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "delete").PerformClick();
            return DialogResult.Cancel;
        }), tree.Nodes);
        Assert.Same(first, tree.Nodes[0]);
        Assert.Equal(2, tree.Nodes.Count);
    }

    [Fact]
    public void TheImageCollectionEditor_AddsNamesOrdersAndRemovesImages()
    {
        using ImageList images = new();
        images.Images.Add("red", Swatch(Color.Red));
        images.Images.Add("green", Swatch(Color.Green));
        UITypeEditor editor = EditorOf(images, nameof(ImageList.Images))!;
        FakeService service = new(dialog: form =>
        {
            ImageCollectionDialog dialog = Assert.IsType<ImageCollectionDialog>(form);
            ListBox list = Find<ListBox>(dialog, "images");
            Assert.Equal(2, list.Items.Count);
            Assert.Equal("red", Find<TextBox>(dialog, "name").Text);

            dialog.AddImage(Swatch(Color.Blue), "blue.png");
            Assert.Equal(2, list.SelectedIndex);
            Find<TextBox>(dialog, "name").Text = "blue";
            Find<Button>(dialog, "up").PerformClick();
            Assert.Equal(1, list.SelectedIndex);
            list.SelectedIndex = 0;
            Find<Button>(dialog, "remove").PerformClick();
            return DialogResult.OK;
        }, shot: "editor-image-collection");
        Assert.Same(images.Images, editor.EditValue(null, service, images.Images));
        Assert.Equal(2, images.Images.Count);
        Assert.Equal(["blue", "green"], images.Images.Keys.Cast<string>());
        using Bitmap first = (Bitmap)images.Images[0];
        Assert.Equal(Color.Blue.ToArgb(), first.GetPixel(8, 8).ToArgb());

        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "remove").PerformClick();
            return DialogResult.Cancel;
        }), images.Images);
        Assert.Equal(2, images.Images.Count);
    }

    [Fact]
    public void TheBinaryEditor_ShowsADump_AndClearReturnsAnEmptyArray()
    {
        byte[] bytes = [.. Enumerable.Range(0, 40).Select(i => (byte)(i + 0x30))];
        BinaryEditor editor = new();
        FakeService service = new(dialog: form =>
        {
            string dump = Find<TextBox>(form, "dump").Text;
            string[] lines = dump.Split(Environment.NewLine);
            Assert.Equal(3, lines.Length);
            Assert.Equal("00000000  30 31 32 33 34 35 36 37  38 39 3A 3B 3C 3D 3E 3F  0123456789:;<=>?", lines[0]);
            Assert.StartsWith("00000020  50 51 52 53 54 55 56 57 ", lines[2]);
            Assert.EndsWith(" PQRSTUVW", lines[2]);
            Assert.Equal("40 bytes", Find<Label>(form, "size").Text);
            return DialogResult.OK;
        }, shot: "editor-binary");

        // Nothing changed: the array itself.
        Assert.Same(bytes, editor.EditValue(null, service, bytes));

        service = new(dialog: form =>
        {
            Find<Button>(form, "clear").PerformClick();
            Assert.Equal("", Find<TextBox>(form, "dump").Text);
            Assert.False(Find<Button>(form, "export").Enabled);
            return DialogResult.OK;
        });
        Assert.Empty(Assert.IsType<byte[]>(editor.EditValue(null, service, bytes)));
        Assert.Same(bytes, editor.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "clear").PerformClick();
            return DialogResult.Cancel;
        }), bytes));

        // A stream comes back as a stream.
        using MemoryStream stream = new(bytes);
        Assert.Empty(Assert.IsType<MemoryStream>(editor.EditValue(null, service, stream)).ToArray());
    }

    [Fact]
    public void TheBinaryDump_PadsTheLastLine_AndShowsNonPrintableBytesAsDots()
    {
        // The offset, 16 columns of bytes (a wider gap in the middle), then the characters.
        string line = BinaryDialog.Dump([0x00, 0x41, 0xFF]);
        Assert.StartsWith("00000000  00 41 FF  ", line);
        Assert.EndsWith("  .A.", line);
        Assert.Equal(10 + 16 * 3 + 1 + 1 + 3, line.Length);
        Assert.Equal("", BinaryDialog.Dump([]));
    }

    [Fact]
    public void TheToolbarButtonsEditor_NamesNewButtons_SoTheToolbarShowsThem()
    {
        // A new button gets a name no other button has, also among the buttons added before OK; a button without a
        // name would not be shown.
        using RichTextBox box = new() { ShowToolbar = true, ToolbarItems = RichTextBoxToolbarItems.None };
        box.ToolbarButtons.Add(new RichTextBoxToolbarButton("toolbarButton1"));
        UITypeEditor editor = EditorOf(box, nameof(RichTextBox.ToolbarButtons))!;
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "add").PerformClick();
            Find<Button>(form, "add").PerformClick();
            return DialogResult.OK;
        }), box.ToolbarButtons);
        Assert.Equal(["toolbarButton1", "toolbarButton2", "toolbarButton3"], box.ToolbarButtons.Select(b => b.Name));
        Assert.NotNull(box.NTToolbar!.Items["Custom.toolbarButton3"]);

        // Opened again, the names start over from the buttons the collection has.
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "add").PerformClick();
            return DialogResult.OK;
        }), box.ToolbarButtons);
        Assert.Equal("toolbarButton4", box.ToolbarButtons[3].Name);
    }

    [Fact]
    public void TheCollectionEditors_CreateTheirItems_AndPlainValuesAreEditedAsValue()
    {
        // The columns of a list view: Add creates a column header with a text.
        using ListView view = new();
        view.Columns.Add("Name");
        UITypeEditor editor = EditorOf(view, nameof(ListView.Columns))!;
        FakeService service = new(dialog: form =>
        {
            ListBox items = Find<ListBox>(form, "items");
            Assert.Equal(["Name"], items.Items.Cast<string>());
            Find<Button>(form, "add").PerformClick();
            Assert.Equal(["Name", nameof(ColumnHeader)], items.Items.Cast<string>());
            return DialogResult.OK;
        });
        editor.EditValue(null, service, view.Columns);
        Assert.Equal(["Name", nameof(ColumnHeader)], view.Columns.Cast<ColumnHeader>().Select(column => column.Text));

        // The pages of a tab control.
        using TabControl tabs = new();
        EditorOf(tabs, nameof(TabControl.TabPages))!.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "add").PerformClick();
            Find<Button>(form, "add").PerformClick();
            return DialogResult.OK;
        }), tabs.TabPages);
        Assert.Equal(2, tabs.TabPages.Count);
        Assert.Equal(nameof(TabPage), tabs.TabPages[0].Text);

        // The groups and the items of a list view, and the sub-items of an item.
        EditorOf(view, nameof(ListView.Groups))!.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "add").PerformClick();
            return DialogResult.OK;
        }), view.Groups);
        Assert.Equal(nameof(ListViewGroup), Assert.Single(view.Groups.Cast<ListViewGroup>()).Header);
        EditorOf(view, nameof(ListView.Items))!.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "add").PerformClick();
            return DialogResult.OK;
        }), view.Items);
        ListViewItem item = Assert.Single(view.Items.Cast<ListViewItem>());
        Assert.Equal(nameof(ListViewItem), item.Text);
        EditorOf(item, nameof(ListViewItem.SubItems))!.EditValue(null, new FakeService(dialog: form =>
        {
            Assert.Equal([nameof(ListViewItem)], Find<ListBox>(form, "items").Items.Cast<string>());
            Find<Button>(form, "add").PerformClick();
            return DialogResult.OK;
        }), item.SubItems);
        Assert.Equal(2, item.SubItems.Count);
        Assert.Equal(nameof(ListViewItem), item.SubItems[0].Text);

        // An array of numbers: the element is edited as Value in the grid, and OK returns a new array.
        int[] numbers = [1, 2];
        service = new(dialog: form =>
        {
            ListBox items = Find<ListBox>(form, "items");
            PropertyGrid grid = Find<PropertyGrid>(form, "properties");
            Find<Button>(form, "add").PerformClick();
            Assert.Equal(["1", "2", "0"], items.Items.Cast<string>());
            PropertyDescriptor value = TypeDescriptor.GetProperties(grid.SelectedObject!)["Value"]!;
            Assert.Equal(typeof(int), value.PropertyType);
            value.SetValue(grid.SelectedObject, 7);
            return DialogResult.OK;
        }, shot: "editor-array");
        int[] edited = Assert.IsType<int[]>(new ArrayEditor(typeof(int[])).EditValue(null, service, numbers));
        Assert.Equal([1, 2, 7], edited);
        Assert.Equal([1, 2], numbers);
    }

    [Fact]
    public void TheStringEditors_UnderTheNamesOfTheAttributes_EditLines()
    {
        using TextBox text = new() { Multiline = true, Lines = ["a", "b"] };
        string[] lines = Assert.IsType<string[]>(EditorOf(text, nameof(TextBox.Lines))!.EditValue(null, new FakeService(dialog: form =>
        {
            Find<TextBox>(form, "strings").Lines = ["x", "y", "z"];
            return DialogResult.OK;
        }), text.Lines));
        Assert.Equal(["x", "y", "z"], lines);

        using ComboBox combo = new();
        EditorOf(combo, nameof(ComboBox.AutoCompleteCustomSource))!.EditValue(null, new FakeService(dialog: form =>
        {
            Find<TextBox>(form, "strings").Lines = ["alpha", "beta"];
            return DialogResult.OK;
        }), combo.AutoCompleteCustomSource);
        Assert.Equal(["alpha", "beta"], combo.AutoCompleteCustomSource.Cast<string>());
    }

    [Fact]
    public void TheFileEditors_NameTheirFileTypes_AndPaintTheValue()
    {
        Assert.StartsWith("Image Files (*.png;*.bmp;", new ImageEditor().NTFilter());
        Assert.Contains("|*.png;*.bmp;*.gif;*.jpg;*.jpeg;*.ico|", new BitmapEditor().NTFilter());
        Assert.StartsWith("Icon Files (*.ico)|*.ico|", new IconEditor().NTFilter());

        // What a file's content becomes.
        using Bitmap source = Swatch(Color.Purple);
        using MemoryStream png = new();
        source.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        png.Position = 0;
        using Bitmap loaded = Assert.IsType<Bitmap>(new BitmapEditor().NTLoad(png));
        Assert.Equal(Color.Purple.ToArgb(), loaded.GetPixel(4, 4).ToArgb());

        // An icon holds its data: it draws after the stream it was read from is gone.
        using MemoryStream ico = new();
        SystemIcons.Application.Save(ico);
        ico.Position = 0;
        using Icon icon = new IconEditor().NTLoad(ico);
        ico.Dispose();
        using Bitmap drawn = icon.ToBitmap();
        Assert.Equal(icon.Size, drawn.Size);
        Assert.True(new IconEditor().GetPaintValueSupported());

        // The picture of the value: the image fitted into the rectangle.
        ImageEditor editor = new();
        Assert.True(editor.GetPaintValueSupported());
        using Bitmap canvas = new(20, 14);
        using (Graphics graphics = Graphics.FromImage(canvas))
        {
            graphics.Clear(Color.White);
            editor.PaintValue(source, graphics, new Rectangle(0, 0, 20, 14));
        }

        Assert.Equal(Color.Purple.ToArgb(), canvas.GetPixel(10, 7).ToArgb());
        Assert.Equal(Color.White.ToArgb(), canvas.GetPixel(2, 7).ToArgb());
    }

    public static TheoryData<string> Cultures => new() { "cs", "de", "es", "fr", "it", "ja", "ko", "pl", "pt-BR", "ru", "tr", "zh-Hans", "zh-Hant" };

    /// <summary>
    ///  Translations are longer than the English texts: in every language of the library each button and label of
    ///  the dialogs and the drop-downs shows its whole text, the buttons under a list stay under it, and no two
    ///  controls of a dialog have the same access key.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cultures))]
    public void TheDialogsAndDropDowns_FitTheirTexts_AndTheirAccessKeysDiffer(string culture)
    {
        Globalization.CultureInfo.CurrentUICulture = Globalization.CultureInfo.GetCultureInfo(culture);
        using TreeView tree = new();
        tree.Nodes.Add("Obst").Nodes.Add("Apfel");
        Form[] dialogs =
        [
            new TreeNodeDialog(tree.Nodes, tree),
            new ImageCollectionDialog([new ImageCollectionDialog.Entry(Swatch(Color.Teal), "teal", owned: true)]),
            new BinaryDialog([1, 2, 3]),
            new LinkAreaDialog("Mehr erfahren", new LinkArea(0, 4)),
            new MaskDialog("\u0001"),
            new CellStyleDialog(new DataGridViewCellStyle()),
            new CollectionEditor.CollectionForm(new DataGridViewColumnCollectionEditor(typeof(DataGridViewColumnCollection)), [new DataGridViewTextBoxColumn()], "Columns"),
        ];
        foreach (Form dialog in dialogs)
        {
            using (dialog)
            {
                dialog.Show();
                DoEvents();
                if (culture is "de" or "ja")
                {
                    Snapshot(dialog, $"editor-{culture}-{dialog.GetType().Name}");
                }

                AssertTextsFit(dialog);
                AssertAccessKeysDiffer(dialog);
                dialog.Close();
            }
        }

        using TreeNodeDialog nodes = new(tree.Nodes, tree);
        // Add Root and Add Child share the width of the tree; up, down, promote, demote and delete are in a column beside it.
        Assert.True(Find<Button>(nodes, "addChild").Right <= Find<TreeView>(nodes, "nodes").Right);
        Assert.True(Find<Button>(nodes, "addChild").Left > Find<Button>(nodes, "addRoot").Right);
        Assert.True(Find<Button>(nodes, "delete").Left >= Find<TreeView>(nodes, "nodes").Right);
        Assert.Equal(Find<Button>(nodes, "up").Left, Find<Button>(nodes, "delete").Left);
        Assert.Equal(Find<Button>(nodes, "up").Left, Find<Button>(nodes, "promote").Left);
        Assert.True(Find<Button>(nodes, "promote").Top > Find<Button>(nodes, "down").Bottom);
        Assert.True(Find<Button>(nodes, "demote").Top > Find<Button>(nodes, "promote").Bottom);
        Assert.True(Find<Button>(nodes, "delete").Top > Find<Button>(nodes, "demote").Bottom);
        if (culture == "de")
        {
            Assert.Equal("&Stamm hinzufügen", Find<Button>(nodes, "addRoot").Text);
        }

        Control[] dropDowns =
        [
            new ShortcutKeysEditor.ShortcutDropDown(Keys.Shift | Keys.F5, null, menuShortcut: true) { Value = Keys.A },
            new BorderSidesEditor.BorderSidesUI(ToolStripStatusLabelBorderSides.Top, null),
            new MultilineStringEditor.MultilineUI("text", null),
        ];
        foreach (Control dropDown in dropDowns)
        {
            using Form host = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = dropDown.Size };
            host.Controls.Add(dropDown);
            host.Show();
            DoEvents();
            if (culture is "de" or "ja")
            {
                Snapshot(host, $"editor-{culture}-{dropDown.GetType().Name}");
            }

            AssertTextsFit(dropDown);
            AssertAccessKeysDiffer(dropDown);
            foreach (Label label in dropDown.Controls.OfType<Label>().Where(label => label.AutoEllipsis && label.Text.Length > 0))
            {
                // The hints (the keys of the multi-line text, what a shortcut lacks) are not cut either.
                Assert.True(TextRenderer.MeasureText(label.Text, label.Font).Width + label.Padding.Horizontal + 12 <= label.Width, $"\"{label.Text}\" is cut ({culture}).");
            }

            if (dropDown is ShortcutKeysEditor.ShortcutDropDown shortcut)
            {
                Assert.True(Find<ComboBox>(shortcut, "keys").Right <= Find<Button>(shortcut, "reset").Left);
            }
        }
    }

    /// <summary>The access keys (the letter after an ampersand) of the buttons, check boxes and labels under <paramref name="parent"/> are all different.</summary>
    private static void AssertAccessKeysDiffer(Control parent)
    {
        Dictionary<char, string> keys = [];
        void Collect(Control control)
        {
            foreach (Control child in control.Controls)
            {
                if (child is PropertyGrid)
                {
                    continue;
                }

                if (child is ButtonBase { UseMnemonic: true } or Label { UseMnemonic: true })
                {
                    string text = child.Text.Replace("&&", "");
                    int at = text.IndexOf('&');
                    if (at >= 0 && at + 1 < text.Length)
                    {
                        char key = char.ToUpperInvariant(text[at + 1]);
                        Assert.False(keys.TryGetValue(key, out string? other), $"\"{child.Text}\" and \"{other}\" share the access key {key}.");
                        keys[key] = child.Text;
                    }
                }

                Collect(child);
            }
        }

        Collect(parent);
    }

    /// <summary>Every button, check box and one-line label under <paramref name="parent"/> is wide enough for its text.</summary>
    private static void AssertTextsFit(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            if (control is PropertyGrid)
            {
                continue;
            }

            if (control is ButtonBase or Label { AutoEllipsis: false } && control.Text.Length > 0)
            {
                int needed = TextRenderer.MeasureText(control.Text, control.Font).Width + (control is CheckBox ? 18 : control is Button ? 8 : 0);
                Assert.True(needed <= control.Width, $"\"{control.Text}\" needs {needed}, {control.Name} is {control.Width} wide.");
            }

            AssertTextsFit(control);
        }
    }

    // Review round ---------------------------------------------------------------------------------------------

    /// <summary>The message boxes shown while <paramref name="action"/> runs, each closed as soon as it is up; their owners.</summary>
    private static List<Form?> MessagesDuring(Action action)
    {
        List<Form?> owners = [];
        void OnShowing(object? sender, NTMessageBoxForm box) => box.Shown += (_, _) => box.BeginInvoke(() =>
        {
            owners.Add(box.Owner);
            box.DialogResult = DialogResult.OK;
        });
        MessageBox.NTShowing += OnShowing;
        try
        {
            action();
        }
        finally
        {
            MessageBox.NTShowing -= OnShowing;
        }

        return owners;
    }

    [Theory]
    [InlineData(Keys.A)]
    [InlineData(Keys.Shift | Keys.A)]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Tab)]
    [InlineData(Keys.Escape)]
    [InlineData(Keys.Space)]
    public void TheShortcutKeysEditor_KeepsTheValue_WhenTheCombinationIsNoShortcut(Keys chosen)
    {
        Assert.False(ToolStripManager.IsValidShortcut(chosen));
        FakeService service = new(dropDown: control =>
        {
            ShortcutKeysEditor.ShortcutDropDown ui = (ShortcutKeysEditor.ShortcutDropDown)control;
            Assert.True(ui.IsValid);
            Assert.Equal("", Find<Label>(ui, "hint").Text);
            ui.Value = chosen;
            Assert.Equal(chosen, ui.Value);
            Assert.False(ui.IsValid);
            Assert.Equal("This key needs Ctrl or Alt", Find<Label>(ui, "hint").Text);
            Assert.Equal(SystemColors.GrayText, Find<Label>(ui, "hint").ForeColor);
            DoEvents();
            if (chosen == Keys.A)
            {
                Snapshot(control.FindForm()!, "editor-shortcut-keys-invalid");
            }
        });

        // The shortcut of a menu item (one, or several selected): the value stays, and the item takes it.
        using ToolStripMenuItem item = new() { ShortcutKeys = Keys.Control | Keys.S };
        using ToolStripMenuItem other = new();
        FakeContext context = new(item, nameof(ToolStripMenuItem.ShortcutKeys));
        UITypeEditor editor = EditorOf(item, nameof(ToolStripMenuItem.ShortcutKeys))!;
        Assert.IsType<ShortcutKeysEditor>(editor);
        Assert.True(ShortcutKeysEditor.NTIsMenuShortcut(context));
        Assert.True(ShortcutKeysEditor.NTIsMenuShortcut(new FakeContext(new object[] { item, other }, context.PropertyDescriptor)));
        item.ShortcutKeys = (Keys)editor.EditValue(context, service, item.ShortcutKeys)!;
        Assert.Equal(Keys.Control | Keys.S, item.ShortcutKeys);
    }

    /// <summary>The editor is the Keys type's: a Keys property that is no menu shortcut takes every key, alone or with modifiers.</summary>
    [Theory]
    [InlineData(Keys.A)]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Shift | Keys.A)]
    [InlineData(Keys.Space)]
    [InlineData(Keys.Control | Keys.F5)]
    public void TheShortcutKeysEditor_TakesEveryKey_ForAKeysPropertyThatIsNoMenuShortcut(Keys chosen)
    {
        using KeyComponent component = new();
        FakeContext context = new(component, nameof(KeyComponent.FireKey));
        UITypeEditor editor = EditorOf(component, nameof(KeyComponent.FireKey))!;
        Assert.IsType<ShortcutKeysEditor>(editor);
        Assert.False(ShortcutKeysEditor.NTIsMenuShortcut(context));
        Assert.False(ShortcutKeysEditor.NTIsMenuShortcut(null));
        using ToolStripMenuItem item = new();
        Assert.False(ShortcutKeysEditor.NTIsMenuShortcut(new FakeContext(new object[] { item, component }, context.PropertyDescriptor)));
        FakeService service = new(dropDown: control =>
        {
            ShortcutKeysEditor.ShortcutDropDown ui = (ShortcutKeysEditor.ShortcutDropDown)control;
            ui.Value = chosen;
            Assert.True(ui.IsValid);

            // No line about what a menu shortcut lacks: the drop-down is as compact as Classic's.
            Assert.Equal("", ui.Hint);
            Assert.Empty(ui.Controls.Find("hint", searchAllChildren: true));
        });
        component.FireKey = (Keys)editor.EditValue(context, service, component.FireKey)!;
        Assert.Equal(chosen, component.FireKey);

        // Without a context nothing says it is a menu's: every key too.
        Assert.Equal(chosen, new ShortcutKeysEditor().EditValue(null, service, Keys.None));
    }

    [Theory]
    [InlineData(Keys.F5)]
    [InlineData(Keys.Delete)]
    [InlineData(Keys.Control | Keys.A)]
    [InlineData(Keys.Alt | Keys.Enter)]
    [InlineData(Keys.Control | Keys.Shift | Keys.Tab)]
    public void TheShortcutKeysEditor_ReturnsWhatAMenuItemAccepts(Keys chosen)
    {
        FakeService service = new(dropDown: control =>
        {
            ShortcutKeysEditor.ShortcutDropDown ui = (ShortcutKeysEditor.ShortcutDropDown)control;
            ui.Value = Keys.A;
            Assert.False(ui.IsValid);
            ui.Value = chosen;
            Assert.True(ui.IsValid);
            Assert.Equal("", Find<Label>(ui, "hint").Text);
        });
        using ToolStripMenuItem item = new();
        item.ShortcutKeys = (Keys)new ShortcutKeysEditor().EditValue(new FakeContext(item, nameof(ToolStripMenuItem.ShortcutKeys)), service, Keys.None)!;
        Assert.Equal(chosen, item.ShortcutKeys);
    }

    [Fact]
    public void EnterOnAFocusedButtonOfADropDown_PressesIt_AndDoesNotClose()
    {
        FakeService? service = null;
        service = new(dropDown: control =>
        {
            ShortcutKeysEditor.ShortcutDropDown ui = (ShortcutKeysEditor.ShortcutDropDown)control;
            Find<Button>(ui, "reset").Focus();
            DoEvents();
            service!.Window.KeyPress(Keys.Enter);
            Assert.False(service.Closed);
            Assert.Equal(Keys.None, ui.Value);

            // In the list of keys Enter accepts.
            Find<ComboBox>(ui, "keys").Focus();
            DoEvents();
            service.Window.KeyPress(Keys.Enter);
            Assert.True(service.Closed);
        });
        Assert.Equal(Keys.None, new ShortcutKeysEditor().EditValue(null, service, Keys.Control | Keys.S));
    }

    [Fact]
    public void TheImageCollectionEditor_KeepsTheImagesAsTheyWereAdded()
    {
        using ImageList images = new() { ImageSize = new Size(16, 16) };
        using Bitmap big = new(32, 24);
        images.Images.Add("big", big);
        UITypeEditor editor = EditorOf(images, nameof(ImageList.Images))!;

        // OK without a change: the list is not touched, it still has the image it was given (and has made no copies).
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Assert.Equal("Index 0, 32 x 24 pixels", Find<Label>(form, "info").Text);
            Assert.False(((ImageCollectionDialog)form).Changed);
            return DialogResult.OK;
        }), images.Images);
        Assert.False(images.HandleCreated);
        Assert.Same(big, images.NTSourceImages()[0]);

        // A change: the list is filled again with the image as it was added, not with a copy in the list's size.
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            ImageCollectionDialog dialog = (ImageCollectionDialog)form;
            dialog.AddImage(Swatch(Color.Red), "red");
            Assert.True(dialog.Changed);
            return DialogResult.OK;
        }), images.Images);
        Assert.False(images.HandleCreated);
        Assert.Same(big, images.NTSourceImages()[0]);
        Assert.Equal(["big", "red"], images.Images.Keys.Cast<string>());

        // A changed name is a change too; Cancel after a change is none.
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Find<TextBox>(form, "name").Text = "large";
            Assert.True(((ImageCollectionDialog)form).Changed);
            return DialogResult.OK;
        }), images.Images);
        Assert.Equal(["large", "red"], images.Images.Keys.Cast<string>());
        Assert.Same(big, images.NTSourceImages()[0]);
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Find<Button>(form, "remove").PerformClick();
            return DialogResult.Cancel;
        }), images.Images);
        Assert.Equal(2, images.Images.Count);

        // A list that has drawn keeps scaled copies only: an unchanged OK still leaves it alone.
        using (Image drawn = images.Images[0])
        {
            Assert.Equal(new Size(16, 16), drawn.Size);
        }

        Assert.True(images.HandleCreated);
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            Assert.Equal("Index 0, 16 x 16 pixels", Find<Label>(form, "info").Text);
            return DialogResult.OK;
        }), images.Images);
        Assert.Equal(["large", "red"], images.Images.Keys.Cast<string>());
        Assert.Equal(big.Size, new Size(32, 24));
    }

    [Fact]
    public void FilesThatCannotBeLoaded_AreReportedOverTheDialog_AndChangeNothing()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"wfnt-editors-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string bad = Path.Combine(directory, "bad.png");
            File.WriteAllText(bad, "not an image");
            string missing = Path.Combine(directory, "missing.png");

            using ImageCollectionDialog images = new([]);
            images.Show();
            DoEvents();
            List<Form?> owners = MessagesDuring(() => images.AddFiles([bad, missing]));
            Assert.Equal(new Form?[] { images, images }, owners);
            Assert.Empty(images.Entries);
            images.Close();

            using BinaryDialog binary = new([1, 2]);
            binary.Show();
            DoEvents();
            Assert.Equal(new Form?[] { binary }, MessagesDuring(() => binary.ImportFile(missing)));
            Assert.Equal(new byte[] { 1, 2 }, binary.Bytes);
            Assert.Equal(new Form?[] { binary }, MessagesDuring(() => binary.ExportFile(Path.Combine(directory, "no-such-folder", "data.bin"))));

            // And the paths that work.
            string data = Path.Combine(directory, "data.bin");
            Assert.Empty(MessagesDuring(() => binary.ExportFile(data)));
            Assert.Equal(new byte[] { 1, 2 }, File.ReadAllBytes(data));
            File.WriteAllBytes(data, [7, 8, 9]);
            Assert.Empty(MessagesDuring(() => binary.ImportFile(data)));
            Assert.Equal(new byte[] { 7, 8, 9 }, binary.Bytes);
            binary.Close();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TheFileAndFolderEditors_DoNothingWithoutAnEditorService()
    {
        NoServices provider = new();
        using Bitmap image = Swatch(Color.Gray);
        Assert.Same(image, new ImageEditor().EditValue(null, provider, image));
        Assert.Same(image, new BitmapEditor().EditValue(null, provider, image));
        Assert.Null(new IconEditor().EditValue(null, provider, null));
        Assert.Equal("C:\\x", new FolderNameEditor().EditValue(null, provider, "C:\\x"));
        Assert.Equal("C:\\x", new SelectedPathEditor().EditValue(null, provider, "C:\\x"));
        Assert.IsAssignableFrom<UITypeEditor>(new IconEditor());
        Assert.False(typeof(ImageEditor).IsAssignableFrom(typeof(IconEditor)));
    }

    [Fact]
    public void TheImageIndexEditor_NamesTheValuesWithoutAnImage_AsTheConverterDoes()
    {
        using ImageList images = new();
        images.Images.Add("red", Swatch(Color.Red));
        using TreeView tree = new() { ImageList = images };
        TreeNode node = tree.Nodes.Add("node");

        // A tree node: (default) is the tree's image, (none) is no image.
        FakeContext context = new(node, nameof(TreeNode.ImageIndex));
        IReadOnlyList<NTPickerList.Item> items = ImageIndexEditor.NTItems(context, images, byKey: false);
        Assert.Equal(["(default)", "(none)", "0   red"], items.Select(item => item.Text));
        Assert.Equal(new object?[] { -1, -2, 0 }, items.Select(item => item.Value));
        UITypeEditor editor = EditorOf(node, nameof(TreeNode.ImageIndex))!;
        FakeService service = new(dropDown: control =>
        {
            NTPickerList list = (NTPickerList)control;
            Assert.Equal(1, list.SelectedIndex);
            list.PickAt(0);
        });
        Assert.Equal(-1, editor.EditValue(context, service, -2));
        context = new(node, nameof(TreeNode.ImageKey));
        Assert.Equal(["(default)", "red"], ImageIndexEditor.NTItems(context, images, byKey: true).Select(item => item.Text));

        // A button: (none) only.
        using Button button = new() { ImageList = images };
        Assert.Equal(["(none)", "0   red"], ImageIndexEditor.NTItems(new FakeContext(button, nameof(Button.ImageIndex)), images, byKey: false).Select(item => item.Text));

        // A node, a strip item and a group that are in nothing yet: no image list, and no failure on the way.
        Assert.Null(ImageIndexEditor.NTFindImageList(new FakeContext(new TreeNode(), nameof(TreeNode.ImageIndex))));
        Assert.Null(ImageIndexEditor.NTFindImageList(new FakeContext(new TreeNode(), nameof(TreeNode.StateImageIndex))));
        using ToolStripButton stripButton = new();
        Assert.Null(ImageIndexEditor.NTFindImageList(new FakeContext(stripButton, nameof(ToolStripItem.ImageIndex))));
        Assert.Null(ImageIndexEditor.NTFindImageList(new FakeContext(new ListViewGroup(), nameof(ListViewGroup.TitleImageIndex))));
        Assert.Same(images, ImageIndexEditor.NTFindImageList(context));

        // A key that is not set (null) with no image list: (none) is selected, never the hint.
        using Button plain = new();
        service = new(dropDown: control =>
        {
            NTPickerList list = (NTPickerList)control;
            Assert.Equal(0, list.SelectedIndex);
            Assert.False(((NTPickerList.Item)list.Items[1]).Enabled);
        });
        Assert.Null(editor.EditValue(new FakeContext(plain, nameof(Button.ImageKey)), service, null));
    }

    [Fact]
    public void TheLinkAreaEditor_IgnoresAClick_AndCountsTextElements()
    {
        using LinkLabel link = new() { Text = "Visit the web site for more." };
        UITypeEditor editor = EditorOf(link, nameof(LinkLabel.LinkArea))!;

        // A click (a caret, no selection) leaves the link as it is.
        FakeService service = new(dialog: form =>
        {
            LinkAreaDialog dialog = (LinkAreaDialog)form;
            dialog.SelectText(12, 0);
            Assert.Equal(new LinkArea(6, 3), dialog.Value);
            return DialogResult.OK;
        });
        Assert.Equal(new LinkArea(6, 3), editor.EditValue(new FakeContext(link, nameof(LinkLabel.LinkArea)), service, new LinkArea(6, 3)));

        // An emoji is two characters and one text element: the numbers are elements, as the label counts them.
        link.Text = "\U0001F44D ok now";
        service = new(dialog: form =>
        {
            LinkAreaDialog dialog = (LinkAreaDialog)form;
            TextBox text = Find<TextBox>(dialog, "text");

            // The area 0, 1 is the emoji: two characters selected.
            Assert.Equal(0, text.SelectionStart);
            Assert.Equal(2, text.SelectionLength);
            Assert.Equal(8, Find<NumericUpDown>(dialog, "start").Maximum);

            // "ok" is at characters 3 and 4, the elements 2 and 3.
            dialog.SelectText(3, 2);
            return DialogResult.OK;
        });
        LinkArea area = Assert.IsType<LinkArea>(editor.EditValue(new FakeContext(link, nameof(LinkLabel.LinkArea)), service, new LinkArea(0, 1)));
        Assert.Equal(new LinkArea(2, 2), area);
        link.LinkArea = area;
        Assert.Equal(new LinkArea(2, 2), link.LinkArea);
    }

    [Fact]
    public void TheMaskDialog_AcceptsARowOnADoubleClick_ShowsAnInvalidMask_AndItsColumnsFollowItsSize()
    {
        using MaskDialog dialog = new("00000");
        dialog.Show();
        DoEvents();
        ListView masks = Find<ListView>(dialog, "masks");
        int columns = masks.Columns[0].Width + masks.Columns[1].Width;
        dialog.Width += 120;
        DoEvents();
        Assert.Equal(columns + 120, masks.Columns[0].Width + masks.Columns[1].Width);

        // A mask that is not valid: the error line with the system's error picture, in the text color; OK is off.
        Label error = Find<Label>(dialog, "error");
        Assert.False(error.Visible);
        Find<TextBox>(dialog, "mask").Text = "\u0001";
        Assert.True(error.Visible);
        Assert.True(Find<PictureBox>(dialog, "errorIcon").Visible);
        Assert.Equal(dialog.ForeColor, error.ForeColor);
        Assert.False(Find<Button>(dialog, "ok").Enabled);
        Snapshot(dialog, "editor-mask-invalid");
        dialog.AcceptRow();
        Assert.Equal(DialogResult.None, dialog.DialogResult);

        // A double click on a mask of the list accepts it.
        dialog.SelectRow(2);
        Assert.True(Find<Button>(dialog, "ok").Enabled);
        dialog.AcceptRow();
        Assert.Equal(DialogResult.OK, dialog.DialogResult);
        Assert.Equal("000-0000", dialog.Mask);
    }

    [Fact]
    public void TheCollectionEditor_CancelGivesTheItemsTheirValuesBack()
    {
        using ListView view = new();
        ColumnHeader name = view.Columns.Add("Name", 80);
        UITypeEditor editor = EditorOf(view, nameof(ListView.Columns))!;
        editor.EditValue(null, new FakeService(dialog: form =>
        {
            // The grid shows the column itself; what it changes is taken back on Cancel.
            Assert.Same(name, Find<PropertyGrid>(form, "properties").SelectedObject);
            name.Text = "Changed";
            name.Width = 200;
            Find<Button>(form, "add").PerformClick();
            return DialogResult.Cancel;
        }), view.Columns);
        Assert.Equal("Name", name.Text);
        Assert.Equal(80, name.Width);
        Assert.Same(name, Assert.Single(view.Columns.Cast<ColumnHeader>()));

        // OK with the same items in the same order: the properties stay changed and the collection is not refilled.
        System.Collections.ObjectModel.ObservableCollection<DesignEditorTests.Item> items = [new DesignEditorTests.Item { Name = "first" }];
        int changes = 0;
        items.CollectionChanged += (_, _) => changes++;
        new CollectionEditor(items.GetType()).EditValue(null, new FakeService(dialog: form =>
        {
            items[0].Name = "renamed";
            return DialogResult.OK;
        }), items);
        Assert.Equal("renamed", items[0].Name);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void TheToolStripItemsEditor_OffersTheItemsOfTheStripEdited_AndListsANewItemByItsKind()
    {
        string[] Types(ToolStrip strip)
        {
            string[] types = [];
            ToolStripItemCollectionEditor editor = new(typeof(ToolStripItemCollection));
            editor.EditValue(new FakeContext(strip, nameof(ToolStrip.Items)), new FakeService(dialog: form =>
            {
                types = [.. Find<ComboBox>(form, "types").Items.Cast<string>()];
                if (strip is not MenuStrip and not StatusStrip)
                {
                    // Add makes the first kind; with no name and no text yet, it is listed by its kind.
                    Find<Button>(form, "add").PerformClick();
                    Assert.Equal(["ToolStripButton"], Find<ListBox>(form, "items").Items.Cast<object>().Select(i => i.ToString()));
                }

                return DialogResult.Cancel;
            }), strip.Items);
            return types;
        }

        using ToolStrip toolStrip = new();
        using MenuStrip menu = new();
        using StatusStrip status = new();
        Assert.Equal("ToolStripButton", Types(toolStrip)[0]);
        Assert.DoesNotContain("ToolStripMenuItem", Types(toolStrip));
        Assert.Equal("ToolStripMenuItem", Types(menu)[0]);
        Assert.Equal("ToolStripStatusLabel", Types(status)[0]);
    }

    [Fact]
    public void TheCollectionEditor_DisablesAddForWhatItCannotCreate_AndLeavesArraysOfSeveralDimensionsAlone()
    {
        // A type without a constructor without parameters: Add is off and says why.
        List<NoDefault> list = [new NoDefault(1)];
        new CollectionEditor(list.GetType()).EditValue(null, new FakeService(dialog: form =>
        {
            Button add = Find<Button>(form, "add");
            Assert.False(add.Enabled);
            Assert.Equal("Items of type NoDefault cannot be created here.", add.AccessibleDescription);

            // The reason is the tool tip of the disabled button: it shows when the mouse rests on it.
            CollectionEditor.CollectionForm dialog = (CollectionEditor.CollectionForm)form;
            dialog.NTTips.InitialDelay = 20;
            Assert.Equal(add.AccessibleDescription, dialog.NTTips.GetToolTip(add));
            Point center = add.PointToScreen(new Point(add.Width / 2, add.Height / 2));
            WindowOf(form).MouseMove(center.X - form.Left, center.Y - form.Top);
            Thread.Sleep(120);
            DoEvents();
            Assert.True(dialog.NTTips.NTTipWindow is { Visible: true });
            add.PerformClick();
            Assert.Single(Find<ListBox>(form, "items").Items);
            Assert.True(Find<Button>(form, "remove").Enabled);
            return DialogResult.OK;
        }, shot: "editor-collection-no-add"), list);
        Assert.Single(list);

        // Strings can be created, and an empty one is not a blank row.
        List<string> strings = ["a"];
        new CollectionEditor(strings.GetType()).EditValue(null, new FakeService(dialog: form =>
        {
            Button add = Find<Button>(form, "add");
            Assert.True(add.Enabled);
            add.PerformClick();
            Assert.Equal(["a", "(empty)"], Find<ListBox>(form, "items").Items.Cast<string>());

            // Selecting the item the grid shows does not give the grid a new object (it keeps its row and focus).
            PropertyGrid grid = Find<PropertyGrid>(form, "properties");
            ListBox items = Find<ListBox>(form, "items");
            object? shown = grid.SelectedObject;
            items.SelectedIndex = items.SelectedIndex;
            Assert.Same(shown, grid.SelectedObject);
            return DialogResult.OK;
        }), strings);
        Assert.Equal(["a", ""], strings);

        // A sub-item without a text.
        ListViewItem item = new("item");
        item.SubItems.Add("");
        EditorOf(item, nameof(ListViewItem.SubItems))!.EditValue(null, new FakeService(dialog: form =>
        {
            Assert.Equal(["item", "(empty)"], Find<ListBox>(form, "items").Items.Cast<string>());
            return DialogResult.Cancel;
        }), item.SubItems);

        // An array of two dimensions: no dialog, the array itself.
        int[,] table = new int[2, 2];
        bool shownDialog = false;
        Assert.Same(table, new ArrayEditor(table.GetType()).EditValue(null, new FakeService(dialog: _ =>
        {
            shownDialog = true;
            return DialogResult.OK;
        }), table));
        Assert.False(shownDialog);
    }

    [Fact]
    public void TheTreeNodeEditor_NamesNewNodesUnlikeTheOnesThere()
    {
        using TreeView tree = new();
        tree.Nodes.Add("Node2").Name = "first";
        tree.Nodes.Add("x").Name = "node3";
        EditorOf(tree, nameof(TreeView.Nodes))!.EditValue(null, new FakeService(dialog: form =>
        {
            // Two nodes: Node2 is the next name, but a node has it as its text, and Node3 is a node's name.
            Find<Button>(form, "addRoot").PerformClick();
            Assert.Equal("Node4", ((TreeNodeDialog)form).Tree.SelectedNode!.Text);
            Find<Button>(form, "addChild").PerformClick();
            Assert.Equal("Node5", ((TreeNodeDialog)form).Tree.SelectedNode!.Name);
            return DialogResult.OK;
        }), tree.Nodes);
        Assert.Equal(["Node2", "x", "Node4"], tree.Nodes.Cast<TreeNode>().Select(node => node.Text));
    }

    [Fact]
    public void TheBinaryEditor_HandlesStreamsThatCannotSeek_AndPropertiesOfTheirOwnStreamType()
    {
        BinaryEditor editor = new();

        // Reading a stream that cannot seek uses it up: a copy in memory comes back, also on Cancel.
        using ForwardOnly forward = new([1, 2, 3]);
        MemoryStream copy = Assert.IsType<MemoryStream>(editor.EditValue(null, new FakeService(dialog: form =>
        {
            Assert.Equal("3 bytes", Find<Label>(form, "size").Text);
            return DialogResult.Cancel;
        }), forward));
        Assert.Equal(new byte[] { 1, 2, 3 }, copy.ToArray());
        Assert.Equal(0, copy.Position);

        // A property of its own stream type cannot take a memory stream: such a stream is not read at all...
        StreamHolder holder = new() { Forward = new ForwardOnly([4, 5]) };
        bool shown = false;
        Assert.Same(holder.Forward, editor.EditValue(new FakeContext(holder, nameof(StreamHolder.Forward)), new FakeService(dialog: _ =>
        {
            shown = true;
            return DialogResult.OK;
        }), holder.Forward));
        Assert.False(shown);
        Assert.Equal(4, holder.Forward.ReadByte());

        // ...and one that can seek and be written takes the new data itself.
        holder.Own = new OwnStream();
        holder.Own.Write([9, 9, 9]);
        Assert.Same(holder.Own, editor.EditValue(new FakeContext(holder, nameof(StreamHolder.Own)), new FakeService(dialog: form =>
        {
            Find<Button>(form, "clear").PerformClick();
            return DialogResult.OK;
        }), holder.Own));
        Assert.Equal(0, holder.Own.Length);

        // A Stream property takes a new memory stream.
        holder.Any = new MemoryStream([6, 7]);
        Stream changed = Assert.IsType<MemoryStream>(editor.EditValue(new FakeContext(holder, nameof(StreamHolder.Any)), new FakeService(dialog: form =>
        {
            Find<Button>(form, "clear").PerformClick();
            return DialogResult.OK;
        }), holder.Any));
        Assert.NotSame(holder.Any, changed);
        Assert.Equal(2, holder.Any.Length);
    }

    [Theory]
    [InlineData("", "Sample")]
    [InlineData("N2", "1,234.50")]
    [InlineData("0.0", "1234.5")]
    [InlineData("d", "11/17/2026")]
    [InlineData("T", "13:45:30")]
    [InlineData("yyyy-MM", "2026-11")]
    [InlineData("HH:mm", "13:45")]
    public void TheCellStylePreview_ShowsADateForADateFormat(string format, string sample)
        => Assert.Equal(sample, CellStyleDialog.SampleText(format, Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void TheAlignmentCells_AreNamedInTheLanguageShown()
    {
        Assert.Equal("Top, Left", ContentAlignmentEditor.AlignmentUI.CellName(ContentAlignment.TopLeft));
        Assert.Equal("Middle, Center", ContentAlignmentEditor.AlignmentUI.CellName(ContentAlignment.MiddleCenter));
        Assert.Equal("Bottom, Right", ContentAlignmentEditor.AlignmentUI.CellName(ContentAlignment.BottomRight));
        using ContentAlignmentEditor.AlignmentUI ui = new(ContentAlignment.MiddleRight, null);
        Assert.Equal("Middle, Right", ui.AccessibleName);
        Globalization.CultureInfo.CurrentUICulture = Globalization.CultureInfo.GetCultureInfo("de");
        Assert.Equal("Oben, Links", ContentAlignmentEditor.AlignmentUI.CellName(ContentAlignment.TopLeft));
    }

    [Fact]
    public void TheEditorsClassicKeepsToItself_AreNotPublic_AndTheOthersCanBeDerivedFrom()
    {
        Type[] notPublic =
        [
            typeof(LinkAreaEditor), typeof(MaskPropertyEditor), typeof(MaskedTextBoxTextEditor), typeof(DataGridViewCellStyleEditor),
            typeof(TreeNodeCollectionEditor), typeof(ImageCollectionEditor), typeof(ImageIndexEditor), typeof(ToolStripImageIndexEditor),
            typeof(DataMemberFieldEditor), typeof(DataMemberListEditor), typeof(DataGridViewColumnDataPropertyNameEditor),
            typeof(ColumnHeaderCollectionEditor), typeof(ListViewItemCollectionEditor), typeof(ListViewSubItemCollectionEditor),
            typeof(ListViewGroupCollectionEditor), typeof(TabPageCollectionEditor), typeof(ToolStripCollectionEditor),
            typeof(RichTextBoxToolbarButtonCollectionEditor),
            typeof(InitialDirectoryEditor), typeof(SelectedPathEditor), typeof(HelpNamespaceEditor),
            typeof(StringArrayEditor), typeof(ListControlStringCollectionEditor),
        ];
        Assert.All(notPublic, type => Assert.False(type.IsPublic, type.Name));
        Type[] open = [typeof(ContentAlignmentEditor), typeof(CursorEditor), typeof(ShortcutKeysEditor), typeof(BorderSidesEditor), typeof(ImageEditor), typeof(BitmapEditor), typeof(IconEditor), typeof(FolderNameEditor), typeof(ArrayEditor)];
        Assert.All(open, type => Assert.True(type.IsPublic && !type.IsSealed, type.Name));
    }

    /// <summary>A component of an application with a key of its own: any key will do.</summary>
    public sealed class KeyComponent : Component
    {
        public Keys FireKey { get; set; }
    }

    public sealed class NoDefault(int value)
    {
        public int Value { get; set; } = value;
    }

    /// <summary>A stream that reads forward only.</summary>
    public sealed class ForwardOnly(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    public sealed class OwnStream : MemoryStream
    {
    }

    public sealed class StreamHolder
    {
        public ForwardOnly? Forward { get; set; }

        public OwnStream? Own { get; set; }

        public Stream? Any { get; set; }
    }

    private sealed class NoServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    // Helpers --------------------------------------------------------------------------------------------------

    private static Bitmap Swatch(Color color)
    {
        Bitmap bitmap = new(16, 16);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        return bitmap;
    }

    public sealed class Customer
    {
        public string? Name { get; set; }

        public string? City { get; set; }

        public List<string> Orders { get; } = [];
    }

    /// <summary>The context of a property of an object, as a property grid gives it to an editor.</summary>
    private sealed class FakeContext(object instance, PropertyDescriptor property) : ITypeDescriptorContext
    {
        public FakeContext(object instance, string property)
            : this(instance, TypeDescriptor.GetProperties(instance)[property]!)
        {
        }

        public IContainer? Container => null;

        public object Instance => instance;

        public PropertyDescriptor PropertyDescriptor { get; } = property;

        public object? GetService(Type serviceType) => null;

        public void OnComponentChanged()
        {
        }

        public bool OnComponentChanging() => true;
    }

    /// <summary>
    ///  An editor service that runs a step instead of the user: the drop-down control is shown in a window of its
    ///  size with the focus (so that keys reach it), the dialog is shown not modally; then the step runs.
    /// </summary>
    private sealed class FakeService(Action<Control>? dropDown = null, Func<Form, DialogResult>? dialog = null, string? shot = null) : IWindowsFormsEditorService, IServiceProvider
    {
        private Form? _host;

        public bool Closed { get; private set; }

        /// <summary>The window of the drop-down, for keys.</summary>
        public Platform.Headless.HeadlessWindow Window => WindowOf(_host!);

        public void CloseDropDown() => Closed = true;

        public void DropDownControl(Control? control)
        {
            using Form host = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = control!.Size };
            _host = host;
            control.Location = Point.Empty;
            host.Controls.Add(control);
            host.Show();
            control.Focus();
            DoEvents();
            if (shot is not null)
            {
                Snapshot(host, shot);
            }

            try
            {
                dropDown?.Invoke(control);
            }
            finally
            {
                host.Controls.Remove(control);
                host.Close();
                _host = null;
            }
        }

        public DialogResult ShowDialog(Form dialogForm)
        {
            dialogForm.Show();
            DoEvents();
            try
            {
                DialogResult result = dialog?.Invoke(dialogForm) ?? DialogResult.Cancel;
                if (shot is not null)
                {
                    Snapshot(dialogForm, shot);
                }

                return result;
            }
            finally
            {
                dialogForm.Close();
            }
        }

        public object? GetService(Type serviceType) => serviceType == typeof(IWindowsFormsEditorService) ? this : null;
    }
}
