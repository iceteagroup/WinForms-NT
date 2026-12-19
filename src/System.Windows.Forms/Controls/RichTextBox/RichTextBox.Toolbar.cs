// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace System.Windows.Forms;

// WinForms-NT extension from the Wisej.NET RichTextBox: the optional formatting toolbar at the top of the control.
public partial class RichTextBox
{
    private static readonly object s_toolbarButtonClickEvent = new();

    private static readonly string[] s_defaultFonts =
    [
        "Arial", "Calibri", "Cambria", "Courier New", "Georgia", "Segoe UI", "Tahoma", "Times New Roman", "Trebuchet MS", "Verdana",
    ];

    private static readonly float[] s_defaultFontSizes = [8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48, 72];

    private bool _showToolbar;
    private RichTextBoxToolbarItems _toolbarItems = RichTextBoxToolbarItems.All;
    private string[] _fonts = s_defaultFonts;
    private float[] _fontSizes = s_defaultFontSizes;
    private RichTextBoxToolbarButtonCollection? _toolbarButtons;

    /// <summary>
    ///  WinForms-NT: gets or sets whether the formatting toolbar is shown at the top of the control.
    /// </summary>
    /// <remarks>
    ///  <para>Off by default, for compatibility with Windows Forms.</para>
    /// </remarks>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(false)]
    [Description("WinForms-NT: whether the formatting toolbar is shown at the top of the control.")]
    public bool ShowToolbar
    {
        get => _showToolbar;
        set
        {
            if (_showToolbar != value)
            {
                _showToolbar = value;
                NTUpdateToolbar();
            }
        }
    }

    /// <summary>WinForms-NT: gets or sets the buttons of the formatting toolbar.</summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(RichTextBoxToolbarItems.All)]
    [Description("WinForms-NT: the buttons of the formatting toolbar.")]
    public RichTextBoxToolbarItems ToolbarItems
    {
        get => _toolbarItems;
        set
        {
            value &= RichTextBoxToolbarItems.All;
            if (_toolbarItems != value)
            {
                _toolbarItems = value;
                NTUpdateToolbar();
            }
        }
    }

    /// <summary>WinForms-NT: gets or sets the fonts offered by the font drop-down of the toolbar.</summary>
    /// <remarks>
    ///  <para>Null restores the default list. Names with quotes, semicolons, braces or angle brackets are left out.</para>
    /// </remarks>
    [SRCategory(nameof(SR.CatAppearance))]
    [Description("WinForms-NT: the fonts offered by the font drop-down of the toolbar.")]
    [AllowNull]
    public string[] Fonts
    {
        get => (string[])_fonts.Clone();
        set
        {
            string[] list = value is null ? s_defaultFonts : value.Where(NTIsFontName).Select(f => f.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (!list.SequenceEqual(_fonts))
            {
                _fonts = list;
                NTUpdateToolbar();
            }
        }
    }

    private bool ShouldSerializeFonts() => !_fonts.SequenceEqual(s_defaultFonts);

    private void ResetFonts() => Fonts = null;

    /// <summary>WinForms-NT: gets or sets the font sizes, in points, offered by the font size drop-down of the toolbar.</summary>
    /// <remarks>
    ///  <para>Null restores the default list. Sizes are kept between 1 and 1,638 points, the sizes RTF can store.</para>
    /// </remarks>
    [SRCategory(nameof(SR.CatAppearance))]
    [Description("WinForms-NT: the font sizes offered by the font size drop-down of the toolbar.")]
    [AllowNull]
    public float[] FontSizes
    {
        get => (float[])_fontSizes.Clone();
        set
        {
            float[] list = value is null ? s_defaultFontSizes : value.Where(s => s >= 1 && s <= 1638).Distinct().OrderBy(s => s).ToArray();
            if (!list.SequenceEqual(_fontSizes))
            {
                _fontSizes = list;
                NTUpdateToolbar();
            }
        }
    }

    private bool ShouldSerializeFontSizes() => !_fontSizes.SequenceEqual(s_defaultFontSizes);

    private void ResetFontSizes() => FontSizes = null;

    /// <summary>WinForms-NT: gets the buttons the application adds after the toolbar's own buttons.</summary>
    /// <remarks>
    ///  <para>A click raises <see cref="ToolbarButtonClick"/>. The buttons are shown also when <see cref="ToolbarItems"/> is None.</para>
    /// </remarks>
    [SRCategory(nameof(SR.CatAppearance))]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
    [Editor($"System.Windows.Forms.Design.RichTextBoxToolbarButtonCollectionEditor, {Assemblies.SystemDesign}", typeof(UITypeEditor))]
    [Description("WinForms-NT: the buttons the application adds to the toolbar.")]
    public RichTextBoxToolbarButtonCollection ToolbarButtons
    {
        get
        {
            if (_toolbarButtons is null)
            {
                _toolbarButtons = new RichTextBoxToolbarButtonCollection();
                _toolbarButtons.Changed += (s, e) => NTUpdateToolbar();
            }

            return _toolbarButtons;
        }
    }

    /// <summary>WinForms-NT: occurs when a button of <see cref="ToolbarButtons"/> is clicked.</summary>
    [SRCategory(nameof(SR.CatAction))]
    [Description("WinForms-NT: occurs when a button of ToolbarButtons is clicked.")]
    public event EventHandler<RichTextBoxToolbarButtonClickEventArgs>? ToolbarButtonClick
    {
        add => Events.AddHandler(s_toolbarButtonClickEvent, value);
        remove => Events.RemoveHandler(s_toolbarButtonClickEvent, value);
    }

    /// <summary>Raises <see cref="ToolbarButtonClick"/>.</summary>
    protected virtual void OnToolbarButtonClick(RichTextBoxToolbarButtonClickEventArgs e)
    {
        ((EventHandler<RichTextBoxToolbarButtonClickEventArgs>?)Events[s_toolbarButtonClickEvent])?.Invoke(this, e);
    }

    /// <summary>The toolbar, when it is shown.</summary>
    internal NTRichTextToolbar? NTToolbar => _ntToolbar as NTRichTextToolbar;

    /// <summary>Creates, rebuilds or removes the toolbar.</summary>
    private void NTUpdateToolbar()
    {
        bool visible = _showToolbar && (_toolbarItems != RichTextBoxToolbarItems.None || _toolbarButtons is { Count: > 0 });
        if (!visible)
        {
            if (_ntToolbar is { } old)
            {
                _ntToolbar = null;
                Controls.Remove(old);
                old.Dispose();
                NTLayoutEditor();
                NTOnStyleChanged();
            }

            return;
        }

        if (_ntToolbar is not NTRichTextToolbar toolbar)
        {
            toolbar = new NTRichTextToolbar(this);
            _ntToolbar = toolbar;
            toolbar.Build();
            toolbar.SizeChanged += (s, e) => NTOnStyleChanged();
            Controls.Add(toolbar);
        }
        else
        {
            toolbar.Build();
        }

        NTLayoutEditor();
        NTOnStyleChanged();
        NTUpdateToolbarState();
    }

    private void NTUpdateToolbarState() => NTToolbar?.UpdateState();

    /// <summary>The vertical scroll bar starts below the toolbar.</summary>
    private protected override int NTScrollBarTopInset => NTToolbarHeight;

    internal override void NTPaintNonClient(Graphics g)
    {
        base.NTPaintNonClient(g);
        if (NTToolbar is { } toolbar && NTScrollBarsShown.Vertical)
        {
            // The corner next to the toolbar, above the vertical scroll bar, continues the toolbar.
            Padding padding = NTNonClientPadding;
            int width = Math.Max(0, Width - padding.Horizontal - ClientSize.Width);
            Rectangle corner = NTLeftScrollBar
                ? new Rectangle(padding.Left - width, padding.Top, width, toolbar.Height)
                : new Rectangle(padding.Left + ClientSize.Width, padding.Top, width, toolbar.Height);
            g.FillRectangle(NTThemeBrushes.Brush(NTRichTextToolbarRenderer.Background), corner);
            g.FillRectangle(NTThemeBrushes.Brush(NTRichTextToolbarRenderer.Border), corner.X, corner.Bottom - 1, corner.Width, 1);
        }
    }

    internal void NTRaiseToolbarButtonClick(RichTextBoxToolbarButton button)
    {
        if (button.Enabled && !ReadOnly && Enabled)
        {
            OnToolbarButtonClick(new RichTextBoxToolbarButtonClickEventArgs(button));
        }
    }

    internal string[] NTToolbarFonts => _fonts;

    internal float[] NTToolbarFontSizes => _fontSizes;

    internal IReadOnlyList<RichTextBoxToolbarButton> NTCustomButtons => (IReadOnlyList<RichTextBoxToolbarButton>?)_toolbarButtons ?? [];

    /// <summary>The Picture button: opens a file and inserts the picture.</summary>
    internal void NTChoosePicture()
    {
        OpenFileDialog dialog = new()
        {
            Filter = SR.RichTextBoxToolbar_PictureFilter,
        };

        dialog.NTShowDialogOrBegin(this, result =>
        {
            using (dialog)
            {
                if (result == DialogResult.OK && !IsDisposed)
                {
                    try
                    {
                        NTInsertPicture(File.ReadAllBytes(dialog.FileName));
                    }
                    catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or ExternalException)
                    {
                        NTPlatform.Current.Beep();
                    }
                }
            }

            if (!IsDisposed)
            {
                Focus();
            }
        });
    }
}

/// <summary>
///  The formatting toolbar of a <see cref="RichTextBox"/> (the Wisej.NET RichTextBox toolbar): groups of buttons and
///  drop-downs that reflect the selection, docked at the top of the control.
/// </summary>
internal sealed class NTRichTextToolbar : ToolStrip
{
    private readonly RichTextBox _owner;
    private readonly Dictionary<RichTextBoxCommand, ToolStripButton> _toggles = [];
    private ToolStripButton? _undo;
    private ToolStripButton? _redo;
    private ToolStripDropDownButton? _block;
    private ToolStripDropDownButton? _fontName;
    private ToolStripDropDownButton? _fontSize;
    private readonly Dictionary<RichTextBoxCommand, Color?> _lastColors = [];

    internal static readonly (string Tag, string Name)[] Blocks =
    [
        ("p", "Paragraph"), ("h1", "Heading 1"), ("h2", "Heading 2"), ("h3", "Heading 3"), ("blockquote", "Quote"), ("pre", "Code"),
    ];

    /// <summary>The commands of the table menu, with their captions.</summary>
    internal static (RichTextBoxCommand Command, string Caption)[] TableCommands =>
    [
        (RichTextBoxCommand.InsertRowAbove, SR.RichTextBoxToolbar_InsertRowAbove),
        (RichTextBoxCommand.InsertRowBelow, SR.RichTextBoxToolbar_InsertRowBelow),
        (RichTextBoxCommand.InsertColumnLeft, SR.RichTextBoxToolbar_InsertColumnLeft),
        (RichTextBoxCommand.InsertColumnRight, SR.RichTextBoxToolbar_InsertColumnRight),
        (RichTextBoxCommand.DeleteRow, SR.RichTextBoxToolbar_DeleteRow),
        (RichTextBoxCommand.DeleteColumn, SR.RichTextBoxToolbar_DeleteColumn),
        (RichTextBoxCommand.DeleteTable, SR.RichTextBoxToolbar_DeleteTable),
    ];

    /// <summary>The localized caption of a block format (p, h1, h2, h3, blockquote, pre).</summary>
    internal static string BlockCaption(string tag) => tag switch
    {
        "p" => SR.RichTextBoxToolbar_Paragraph,
        "h1" => SR.RichTextBoxToolbar_Heading1,
        "h2" => SR.RichTextBoxToolbar_Heading2,
        "h3" => SR.RichTextBoxToolbar_Heading3,
        "blockquote" => SR.RichTextBoxToolbar_Quote,
        "pre" => SR.RichTextBoxToolbar_Code,
        _ => string.Empty,
    };

    internal static readonly string[][] Palette =
    [
        ["#000000", "#434343", "#666666", "#999999", "#b7b7b7", "#d9d9d9", "#ffffff"],
        ["#d91d34", "#e8710a", "#c99a00", "#00875e", "#1a73e8", "#4946ee", "#9334e6"],
        ["#ffe7eb", "#fff1df", "#fff8c5", "#def5e9", "#e3efff", "#ecebff", "#f6e8ff"],
    ];

    public NTRichTextToolbar(RichTextBox owner)
    {
        _owner = owner;
        Dock = DockStyle.Top;
        GripStyle = ToolStripGripStyle.Hidden;
        Renderer = new NTRichTextToolbarRenderer();
        Padding = new Padding(6, 4, 6, 4);
        ImageScalingSize = new Size(18, 18);
        // The buttons wrap onto more rows when the control is narrow, like the Wisej toolbar.
        LayoutStyle = ToolStripLayoutStyle.Flow;
        CanOverflow = false;
        TabStop = false;
        AutoSize = true;
        ShowItemToolTips = true;
    }

    internal RichTextBox Owner => _owner;

    /// <summary>The button of a command (for tests).</summary>
    internal ToolStripItem? ItemOf(string name) => Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Name == name);

    /// <summary>Creates the items for the owner's <see cref="RichTextBox.ToolbarItems"/>, fonts and custom buttons.</summary>
    internal void Build()
    {
        SuspendLayout();
        Items.Clear();
        _toggles.Clear();
        _undo = _redo = null;
        _block = _fontName = _fontSize = null;
        RichTextBoxToolbarItems items = _owner.ToolbarItems;
        List<List<ToolStripItem>> groups = [];

        if (items.HasFlag(RichTextBoxToolbarItems.History))
        {
            _undo = Button(RichTextBoxCommand.Undo, "undo", SR.RichTextBoxToolbar_Undo);
            _redo = Button(RichTextBoxCommand.Redo, "redo", SR.RichTextBoxToolbar_Redo);
            groups.Add([_undo, _redo]);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.BlockFormat))
        {
            _block = DropDown("BlockFormat", SR.RichTextBoxToolbar_Paragraph, SR.RichTextBoxToolbar_BlockFormat, 104, Blocks.Select(b => (BlockCaption(b.Tag), (Action)(() => Execute(RichTextBoxCommand.FormatBlock, b.Tag)), (Font?)null)));
            for (int i = 0; i < Blocks.Length; i++)
            {
                // The items keep their invariant names when the captions are localized.
                _block.DropDownItems[i].Name = Blocks[i].Name;
            }

            groups.Add([_block]);
        }

        List<ToolStripItem> fonts = [];
        if (items.HasFlag(RichTextBoxToolbarItems.FontName) && _owner.NTToolbarFonts.Length > 0)
        {
            _fontName = DropDown("FontName", string.Empty, SR.RichTextBoxToolbar_Font, 128, _owner.NTToolbarFonts.Select(name => (name, (Action)(() => Execute(RichTextBoxCommand.FontName, name)), (Font?)NTRichTextEditor.CreateFont(name, 9, FontStyle.Regular))));
            fonts.Add(_fontName);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.FontSize) && _owner.NTToolbarFontSizes.Length > 0)
        {
            _fontSize = DropDown("FontSize", string.Empty, SR.RichTextBoxToolbar_FontSize, 56, _owner.NTToolbarFontSizes.Select(size =>
            {
                string text = size.ToString(CultureInfo.InvariantCulture);
                return (text, (Action)(() => Execute(RichTextBoxCommand.FontSize, text)), (Font?)null);
            }));
            fonts.Add(_fontSize);
        }

        if (fonts.Count > 0)
        {
            groups.Add(fonts);
        }

        List<ToolStripItem> character = [];
        AddToggle(character, items, RichTextBoxToolbarItems.Bold, RichTextBoxCommand.Bold, "bold", SR.RichTextBoxToolbar_Bold);
        AddToggle(character, items, RichTextBoxToolbarItems.Italic, RichTextBoxCommand.Italic, "italic", SR.RichTextBoxToolbar_Italic);
        AddToggle(character, items, RichTextBoxToolbarItems.Underline, RichTextBoxCommand.Underline, "underline", SR.RichTextBoxToolbar_Underline);
        AddToggle(character, items, RichTextBoxToolbarItems.Strikethrough, RichTextBoxCommand.Strikethrough, "strikethrough", SR.RichTextBoxToolbar_Strikethrough);
        if (character.Count > 0)
        {
            groups.Add(character);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.Script))
        {
            List<ToolStripItem> script = [];
            AddToggle(script, items, RichTextBoxToolbarItems.Script, RichTextBoxCommand.Superscript, "superscript", SR.RichTextBoxToolbar_Superscript);
            AddToggle(script, items, RichTextBoxToolbarItems.Script, RichTextBoxCommand.Subscript, "subscript", SR.RichTextBoxToolbar_Subscript);
            groups.Add(script);
        }

        List<ToolStripItem> colors = [];
        if (items.HasFlag(RichTextBoxToolbarItems.ForeColor))
        {
            colors.Add(ColorButton(RichTextBoxCommand.ForeColor, "forecolor", SR.RichTextBoxToolbar_TextColor));
        }

        if (items.HasFlag(RichTextBoxToolbarItems.BackColor))
        {
            colors.Add(ColorButton(RichTextBoxCommand.BackColor, "backcolor", SR.RichTextBoxToolbar_HighlightColor));
        }

        if (colors.Count > 0)
        {
            groups.Add(colors);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.Lists))
        {
            List<ToolStripItem> lists = [];
            AddToggle(lists, items, RichTextBoxToolbarItems.Lists, RichTextBoxCommand.BulletedList, "bulletedlist", SR.RichTextBoxToolbar_BulletedList);
            AddToggle(lists, items, RichTextBoxToolbarItems.Lists, RichTextBoxCommand.NumberedList, "numberedlist", SR.RichTextBoxToolbar_NumberedList);
            groups.Add(lists);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.Indent))
        {
            groups.Add([Button(RichTextBoxCommand.Outdent, "outdent", SR.RichTextBoxToolbar_DecreaseIndent), Button(RichTextBoxCommand.Indent, "indent", SR.RichTextBoxToolbar_IncreaseIndent)]);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.Alignment))
        {
            List<ToolStripItem> alignment = [];
            AddToggle(alignment, items, RichTextBoxToolbarItems.Alignment, RichTextBoxCommand.AlignLeft, "alignleft", SR.RichTextBoxToolbar_AlignLeft);
            AddToggle(alignment, items, RichTextBoxToolbarItems.Alignment, RichTextBoxCommand.AlignCenter, "aligncenter", SR.RichTextBoxToolbar_AlignCenter);
            AddToggle(alignment, items, RichTextBoxToolbarItems.Alignment, RichTextBoxCommand.AlignRight, "alignright", SR.RichTextBoxToolbar_AlignRight);
            AddToggle(alignment, items, RichTextBoxToolbarItems.Alignment, RichTextBoxCommand.Justify, "justify", SR.RichTextBoxToolbar_Justify);
            groups.Add(alignment);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.Link))
        {
            groups.Add([LinkButton(), Button(RichTextBoxCommand.Unlink, "unlink", SR.RichTextBoxToolbar_RemoveLink)]);
        }

        List<ToolStripItem> insert = [];
        if (items.HasFlag(RichTextBoxToolbarItems.Table))
        {
            insert.Add(TableButton());
        }

        if (items.HasFlag(RichTextBoxToolbarItems.Picture))
        {
            ToolStripButton picture = IconButton("Picture", "picture", SR.RichTextBoxToolbar_InsertPicture);
            picture.Click += (s, e) => _owner.NTChoosePicture();
            insert.Add(picture);
        }

        if (insert.Count > 0)
        {
            groups.Add(insert);
        }

        if (items.HasFlag(RichTextBoxToolbarItems.ClearFormatting))
        {
            groups.Add([Button(RichTextBoxCommand.RemoveFormat, "clearformatting", SR.RichTextBoxToolbar_ClearFormatting)]);
        }

        List<ToolStripItem> custom = [];
        foreach (RichTextBoxToolbarButton definition in _owner.NTCustomButtons)
        {
            if (definition.Name.Length > 0)
            {
                custom.Add(CustomButton(definition));
            }
        }

        if (custom.Count > 0)
        {
            groups.Add(custom);
        }

        for (int g = 0; g < groups.Count; g++)
        {
            if (g > 0)
            {
                Items.Add(new ToolStripSeparator { Margin = new Padding(4, 0, 4, 0) });
            }

            foreach (ToolStripItem item in groups[g])
            {
                Items.Add(item);
            }
        }

        ResumeLayout(performLayout: true);
        UpdateState();
    }

    private void AddToggle(List<ToolStripItem> group, RichTextBoxToolbarItems items, RichTextBoxToolbarItems flag, RichTextBoxCommand command, string icon, string caption)
    {
        if (items.HasFlag(flag))
        {
            ToolStripButton button = Button(command, icon, caption);
            _toggles[command] = button;
            group.Add(button);
        }
    }

    private ToolStripButton IconButton(string name, string icon, string caption) => new()
    {
        Name = name,
        Tag = icon,
        Image = NTRichTextIcons.Get(icon, NTRichTextToolbarRenderer.Text),
        ImageScaling = ToolStripItemImageScaling.SizeToFit,
        DisplayStyle = ToolStripItemDisplayStyle.Image,
        AutoSize = false,
        Size = new Size(28, 28),
        Margin = new Padding(1, 0, 1, 0),
        ToolTipText = caption,
        AccessibleName = caption,
    };

    private ToolStripButton Button(RichTextBoxCommand command, string icon, string caption)
    {
        ToolStripButton button = IconButton(command.ToString(), icon, caption);
        button.Click += (s, e) => Execute(command, null);
        return button;
    }

    private ToolStripDropDownButton DropDown(string name, string text, string caption, int width, IEnumerable<(string Text, Action Click, Font? Font)> choices)
    {
        ToolStripDropDownButton button = new()
        {
            Name = name,
            Text = text,
            DisplayStyle = ToolStripItemDisplayStyle.Text,
            AutoSize = false,
            Size = new Size(width, 28),
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(1, 0, 1, 0),
            ToolTipText = caption,
            AccessibleName = caption,
        };

        foreach ((string itemText, Action click, Font? font) in choices)
        {
            ToolStripMenuItem item = new(itemText) { Name = itemText };
            if (font is not null)
            {
                item.Font = font;
            }

            item.Click += (s, e) => click();
            button.DropDownItems.Add(item);
        }

        return button;
    }

    private ToolStripItem ColorButton(RichTextBoxCommand command, string icon, string caption)
    {
        ToolStripDropDownButton button = new()
        {
            Name = command.ToString(),
            Tag = icon,
            Image = NTRichTextIcons.Get(icon, NTRichTextToolbarRenderer.Text),
            ImageScaling = ToolStripItemImageScaling.SizeToFit,
            DisplayStyle = ToolStripItemDisplayStyle.Image,
            ShowDropDownArrow = false,
            AutoSize = false,
            Size = new Size(28, 28),
            Margin = new Padding(1, 0, 1, 0),
            ToolTipText = caption,
            AccessibleName = caption,
        };

        NTRichColorPalette palette = new();
        ToolStripDropDown dropDown = new() { Padding = new Padding(6), AutoSize = true };
        dropDown.Items.Add(new ToolStripControlHost(palette) { AutoSize = false, Size = palette.Size, Margin = Padding.Empty, Padding = Padding.Empty });
        palette.Picked += color =>
        {
            dropDown.Close(ToolStripDropDownCloseReason.ItemClicked);
            _lastColors[command] = color;
            string argument = color is { } c ? "#" + (c.ToArgb() & 0xFFFFFF).ToString("x6", CultureInfo.InvariantCulture) : "transparent";
            Execute(command, argument);
            Invalidate();
        };

        button.DropDown = dropDown;
        return button;
    }

    /// <summary>The color picked last with a color button (shown as a bar under its icon), or null.</summary>
    internal Color? LastColor(ToolStripItem item)
        => Enum.TryParse(item.Name, out RichTextBoxCommand command) && _lastColors.TryGetValue(command, out Color? color) ? color : null;

    private ToolStripItem LinkButton()
    {
        ToolStripDropDownButton button = new()
        {
            Name = "CreateLink",
            Tag = "link",
            Image = NTRichTextIcons.Get("link", NTRichTextToolbarRenderer.Text),
            ImageScaling = ToolStripItemImageScaling.SizeToFit,
            DisplayStyle = ToolStripItemDisplayStyle.Image,
            ShowDropDownArrow = false,
            AutoSize = false,
            Size = new Size(28, 28),
            Margin = new Padding(1, 0, 1, 0),
            ToolTipText = SR.RichTextBoxToolbar_InsertLink,
            AccessibleName = SR.RichTextBoxToolbar_InsertLink,
        };

        ToolStripDropDown dropDown = new() { Padding = new Padding(6), AutoSize = true };
        ToolStripTextBox address = new() { Name = "LinkAddress", AutoSize = false, Size = new Size(220, 24) };
        address.TextBox.PlaceholderText = "https://";
        ToolStripButton apply = new(SR.RichTextBoxToolbar_Apply) { Name = "LinkApply" };
        void Apply()
        {
            string url = address.Text;
            dropDown.Close(ToolStripDropDownCloseReason.ItemClicked);
            Execute(RichTextBoxCommand.CreateLink, url);
        }

        apply.Click += (s, e) => Apply();
        address.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = e.SuppressKeyPress = true;
                Apply();
            }
        };

        dropDown.Items.Add(address);
        dropDown.Items.Add(apply);
        dropDown.Opening += (s, e) => address.Text = CurrentLink() ?? string.Empty;
        dropDown.Opened += (s, e) => address.Focus();
        button.DropDown = dropDown;
        return button;
    }

    /// <summary>The address of the link at the selection, or null.</summary>
    private string? CurrentLink()
    {
        foreach (NTCharFormat format in _owner.NTRich.SelectionCharFormats())
        {
            if (format.Link is { } link)
            {
                return link;
            }
        }

        return null;
    }

    private ToolStripItem TableButton()
    {
        ToolStripDropDownButton button = new()
        {
            Name = "InsertTable",
            Tag = "table",
            Image = NTRichTextIcons.Get("table", NTRichTextToolbarRenderer.Text),
            ImageScaling = ToolStripItemImageScaling.SizeToFit,
            DisplayStyle = ToolStripItemDisplayStyle.Image,
            ShowDropDownArrow = false,
            AutoSize = false,
            Size = new Size(28, 28),
            Margin = new Padding(1, 0, 1, 0),
            ToolTipText = SR.RichTextBoxToolbar_InsertTable,
            AccessibleName = SR.RichTextBoxToolbar_InsertTable,
        };

        NTRichTablePicker picker = new();
        ToolStripDropDown dropDown = new() { Padding = new Padding(6), AutoSize = true };
        dropDown.Items.Add(new ToolStripControlHost(picker) { AutoSize = false, Size = picker.Size, Margin = Padding.Empty, Padding = Padding.Empty });
        picker.Picked += (rows, columns) =>
        {
            dropDown.Close(ToolStripDropDownCloseReason.ItemClicked);
            Execute(RichTextBoxCommand.InsertTable, rows.ToString(CultureInfo.InvariantCulture) + "x" + columns.ToString(CultureInfo.InvariantCulture));
        };

        // The commands on the table of the caret.
        dropDown.Items.Add(new ToolStripSeparator());
        List<ToolStripItem> tableItems = [];
        foreach ((RichTextBoxCommand command, string caption) in TableCommands)
        {
            ToolStripMenuItem item = new(caption) { Name = command.ToString() };
            item.Click += (s, e) => Execute(command, null);
            tableItems.Add(item);
            dropDown.Items.Add(item);
        }

        dropDown.Opening += (s, e) =>
        {
            bool inTable = _owner.NTRich.IsInTable && !_owner.ReadOnly;
            foreach (ToolStripItem item in tableItems)
            {
                item.Enabled = inTable;
            }
        };

        button.DropDown = dropDown;
        return button;
    }

    private ToolStripItem CustomButton(RichTextBoxToolbarButton definition)
    {
        Image? image = definition.Image;
        ToolStripButton button = new()
        {
            Name = "Custom." + definition.Name,
            Text = definition.Text,
            Image = image,
            ImageScaling = ToolStripItemImageScaling.SizeToFit,
            DisplayStyle = image is not null ? ToolStripItemDisplayStyle.Image : ToolStripItemDisplayStyle.Text,
            AutoSize = image is null,
            Margin = new Padding(1, 0, 1, 0),
            ToolTipText = definition.ToolTipText,
            Enabled = definition.Enabled,
            AccessibleName = definition.ToolTipText.Length > 0 ? definition.ToolTipText : definition.Text,
        };

        if (image is not null)
        {
            button.Size = new Size(28, 28);
        }
        else
        {
            button.Height = 28;
        }

        button.Click += (s, e) => _owner.NTRaiseToolbarButtonClick(definition);
        return button;
    }

    private void Execute(RichTextBoxCommand command, string? argument)
    {
        _owner.ExecuteCommand(command, argument);
        if (_owner.CanFocus && !_owner.Focused)
        {
            _owner.Focus();
        }

        UpdateState();
    }

    /// <summary>Shows the state of the selection: the pressed formatting buttons, the font, the size and the block.</summary>
    internal void UpdateState()
    {
        if (IsDisposed)
        {
            return;
        }

        RichTextBox owner = _owner;
        NTRichTextEditor editor = owner.NTRich;
        bool editable = !owner.ReadOnly && owner.Enabled;
        List<NTCharFormat> formats = editor.SelectionCharFormats().Take(4096).ToList();
        (int first, int last) = editor.SelectionParagraphs();
        List<NTParaFormat> paragraphs = [];
        for (int p = first; p <= last && paragraphs.Count < 4096; p++)
        {
            paragraphs.Add(editor.Document.Paragraphs[p].Format);
        }

        bool AllChars(Func<NTCharFormat, bool> test) => formats.Count > 0 && formats.All(test);
        bool AllParagraphs(Func<NTParaFormat, bool> test) => paragraphs.Count > 0 && paragraphs.All(test);

        SetChecked(RichTextBoxCommand.Bold, AllChars(f => f.Bold));
        SetChecked(RichTextBoxCommand.Italic, AllChars(f => f.Italic));
        SetChecked(RichTextBoxCommand.Underline, AllChars(f => f.Underline));
        SetChecked(RichTextBoxCommand.Strikethrough, AllChars(f => f.Strikeout));
        SetChecked(RichTextBoxCommand.Superscript, AllChars(f => f.Script == NTRichScript.Superscript));
        SetChecked(RichTextBoxCommand.Subscript, AllChars(f => f.Script == NTRichScript.Subscript));
        SetChecked(RichTextBoxCommand.BulletedList, AllParagraphs(f => f.Numbering == NTRichNumbering.Bullet));
        SetChecked(RichTextBoxCommand.NumberedList, AllParagraphs(f => f.Numbering is not (NTRichNumbering.None or NTRichNumbering.Bullet)));
        SetChecked(RichTextBoxCommand.AlignLeft, AllParagraphs(f => f.Alignment == NTRichAlignment.Left));
        SetChecked(RichTextBoxCommand.AlignCenter, AllParagraphs(f => f.Alignment == NTRichAlignment.Center));
        SetChecked(RichTextBoxCommand.AlignRight, AllParagraphs(f => f.Alignment == NTRichAlignment.Right));
        SetChecked(RichTextBoxCommand.Justify, AllParagraphs(f => f.Alignment == NTRichAlignment.Justify));

        if (_fontName is not null)
        {
            string? family = formats.Count > 0 && formats.All(f => string.Equals(f.FontFamily, formats[0].FontFamily, StringComparison.OrdinalIgnoreCase)) ? formats[0].FontFamily : null;
            _fontName.Text = family ?? string.Empty;
        }

        if (_fontSize is not null)
        {
            float? size = formats.Count > 0 && formats.All(f => f.Size == formats[0].Size) ? formats[0].Size : null;
            _fontSize.Text = size?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        }

        if (_block is not null)
        {
            string? block = paragraphs.Count > 0 && paragraphs.All(f => f.Block == paragraphs[0].Block) ? paragraphs[0].Block ?? "p" : null;
            _block.Text = block is null ? string.Empty : BlockCaption(block);
        }

        foreach (ToolStripItem item in Items)
        {
            if (!item.Name.StartsWith("Custom.", StringComparison.Ordinal) && item is not ToolStripSeparator)
            {
                item.Enabled = editable;
            }
        }

        if (_undo is not null)
        {
            _undo.Enabled = editable && editor.CanUndo;
        }

        if (_redo is not null)
        {
            _redo.Enabled = editable && editor.CanRedo;
        }

        foreach (RichTextBoxToolbarButton definition in owner.NTCustomButtons)
        {
            if (ItemOf("Custom." + definition.Name) is { } item)
            {
                item.Enabled = editable && definition.Enabled;
            }
        }
    }

    private void SetChecked(RichTextBoxCommand command, bool value)
    {
        if (_toggles.TryGetValue(command, out ToolStripButton? button) && button.Checked != value)
        {
            button.Checked = value;
        }
    }
}

/// <summary>Paints the toolbar of the rich text box like the Wisej.NET theme: flat, rounded buttons.</summary>
internal sealed class NTRichTextToolbarRenderer : ToolStripRenderer
{
    internal static Color Background => ModernTheme.Get("RichTextBox.Toolbar", "#f8f9fc", "#262a33");

    internal static Color Border => ModernTheme.Get("RichTextBox.Border", "#e1e5ef", "#3a404c");

    internal static Color Text => ModernTheme.Get("RichTextBox.Text", "#13213b", "#e3e7f0");

    internal static Color Primary => ModernTheme.Get("RichTextBox.Primary", "#4946ee", "#8f8cff");

    internal static Color Hover => ModernTheme.Get("RichTextBox.Hover", "#eceef6", "#323844");

    internal static Color Pressed => ModernTheme.Get("RichTextBox.Pressed", "#e1e4f0", "#3b4250");

    internal static Color Checked => ModernTheme.Get("RichTextBox.Checked", "#e6e7fd", "#34355c");

    /// <summary>
    ///  The renderer of the drop-downs of the toolbar (the block, font and size menus, the table menu): the menus of the
    ///  application (<see cref="ToolStripManager.Renderer"/>, themed), so that their items get the highlight and text
    ///  colors of the theme's menus. The base <see cref="ToolStripRenderer"/> draws no item highlight while
    ///  <see cref="ToolStripMenuItem"/> asks for <see cref="SystemColors.HighlightText"/>: white text on the menu.
    /// </summary>
    private static ToolStripRenderer? Menus => ToolStripManager.Renderer is { } renderer and not NTRichTextToolbarRenderer ? renderer : null;

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown)
        {
            if (Menus is { } menus)
            {
                menus.DrawToolStripBackground(e);
            }
            else
            {
                base.OnRenderToolStripBackground(e);
            }

            return;
        }

        e.Graphics.FillRectangle(NTThemeBrushes.Brush(Background), e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown)
        {
            if (Menus is { } menus)
            {
                menus.DrawToolStripBorder(e);
            }
            else
            {
                base.OnRenderToolStripBorder(e);
            }

            return;
        }

        Rectangle bounds = e.ToolStrip.ClientRectangle;
        e.Graphics.FillRectangle(NTThemeBrushes.Brush(Border), bounds.X, bounds.Bottom - 1, bounds.Width, 1);
    }

    private static void PaintButton(Graphics g, ToolStripItem item, bool isChecked)
    {
        Color? back = !item.Enabled ? null
            : item.Pressed ? Pressed
            : isChecked ? Checked
            : item.Selected ? Hover
            : null;
        if (back is not { } color)
        {
            return;
        }

        Rectangle bounds = new(Point.Empty, item.Size);
        bounds.Inflate(-1, -1);
        using GraphicsPath path = RoundedRectangle(bounds, 5);
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPath(NTThemeBrushes.Brush(color), path);
        g.SmoothingMode = smoothing;
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        GraphicsPath path = new();
        int d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        => PaintButton(e.Graphics, e.Item, e.Item is ToolStripButton { Checked: true });

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (Menus is { } menus)
        {
            menus.DrawMenuItemBackground(e);
            return;
        }

        // No themed renderer: the selection of the menus of Windows.
        if (e.Item.Selected && e.Item.Enabled)
        {
            e.Graphics.FillRectangle(NTThemeBrushes.Brush(SystemColors.Highlight), new Rectangle(Point.Empty, e.Item.Size));
        }
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
    {
        if (Menus is { } menus)
        {
            menus.DrawImageMargin(e);
            return;
        }

        base.OnRenderImageMargin(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown && Menus is { } menus)
        {
            menus.DrawItemCheck(e);
            return;
        }

        base.OnRenderItemCheck(e);
    }

    protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown)
        {
            base.OnRenderDropDownButtonBackground(e);
            return;
        }

        PaintButton(e.Graphics, e.Item, isChecked: false);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown)
        {
            if (Menus is { } menus)
            {
                menus.DrawSeparator(e);
            }
            else
            {
                base.OnRenderSeparator(e);
            }

            return;
        }

        Rectangle bounds = new(Point.Empty, e.Item.Size);
        int x = bounds.Width / 2;
        e.Graphics.FillRectangle(NTThemeBrushes.Brush(Border), x, Math.Max(0, (bounds.Height - 18) / 2), 1, Math.Min(18, bounds.Height));
    }

    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item.Tag is string icon && NTRichTextIcons.Contains(icon))
        {
            Color color = e.Item is ToolStripButton { Checked: true } ? Primary : Text;
            if (!e.Item.Enabled)
            {
                color = Color.FromArgb(115, color);
            }

            Rectangle bounds = e.ImageRectangle;
            if (bounds.Width <= 0)
            {
                bounds = new Rectangle((e.Item.Width - 18) / 2, (e.Item.Height - 18) / 2, 18, 18);
            }

            if (NTRichTextIcons.Get(icon, color) is { } image)
            {
                e.Graphics.DrawImage(image, bounds);
            }

            // The color picked last, as a bar on the icon of the color buttons.
            if (e.Item.Owner is NTRichTextToolbar toolbar && toolbar.LastColor(e.Item) is { } last)
            {
                int y = icon == "forecolor" ? bounds.Bottom - 2 : bounds.Bottom;
                e.Graphics.FillRectangle(NTThemeBrushes.Brush(last), bounds.X + 2, y, bounds.Width - 4, 3);
            }

            return;
        }

        base.OnRenderItemImage(e);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e.ToolStrip is not ToolStripDropDown)
        {
            e.TextColor = e.Item.Enabled ? Text : Color.FromArgb(115, Text);
        }
        else if (Menus is { } menus)
        {
            menus.DrawItemText(e);
            return;
        }

        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        if (e.Item?.Owner is not ToolStripDropDown)
        {
            e.ArrowColor = e.Item?.Enabled != false ? Text : Color.FromArgb(115, Text);
        }

        base.OnRenderArrow(e);
    }
}

/// <summary>The color palette of the toolbar: "Automatic" and the swatches of the Wisej.NET palette.</summary>
internal sealed class NTRichColorPalette : Control
{
    private const int Swatch = 20;
    private const int Gap = 3;
    private const int AutomaticHeight = 26;
    private int _hover = -2;

    public NTRichColorPalette()
    {
        SetStyle(ControlStyles.Selectable, false);
        int columns = NTRichTextToolbar.Palette[0].Length;
        int rows = NTRichTextToolbar.Palette.Length;
        Size = new Size(columns * Swatch + (columns - 1) * Gap, AutomaticHeight + Gap + rows * Swatch + (rows - 1) * Gap);
    }

    /// <summary>A color was picked (null: automatic).</summary>
    internal event Action<Color?>? Picked;

    private Rectangle CellBounds(int row, int column)
        => new(column * (Swatch + Gap), AutomaticHeight + Gap + row * (Swatch + Gap), Swatch, Swatch);

    /// <summary>-1: automatic, otherwise row * columns + column; -2: none.</summary>
    private int HitTest(Point point)
    {
        if (point.Y >= 0 && point.Y < AutomaticHeight && point.X >= 0 && point.X < Width)
        {
            return -1;
        }

        int columns = NTRichTextToolbar.Palette[0].Length;
        for (int r = 0; r < NTRichTextToolbar.Palette.Length; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                if (CellBounds(r, c).Contains(point))
                {
                    return r * columns + c;
                }
            }
        }

        return -2;
    }

    /// <summary>Picks a swatch (or -1 for automatic), as a click does.</summary>
    internal void Pick(int index)
    {
        if (index == -1)
        {
            Picked?.Invoke(null);
            return;
        }

        int columns = NTRichTextToolbar.Palette[0].Length;
        string hex = NTRichTextToolbar.Palette[index / columns][index % columns];
        Picked?.Invoke(ColorTranslator.FromHtml(hex));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hover = HitTest(e.Location);
        if (hover != _hover)
        {
            _hover = hover;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -2;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int index = HitTest(e.Location);
        if (e.Button == MouseButtons.Left && index > -2)
        {
            Pick(index);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(NTTheme.Resolve(SystemColors.Window));
        Rectangle automatic = new(0, 0, Width, AutomaticHeight);
        if (_hover == -1)
        {
            g.FillRectangle(NTThemeBrushes.Brush(NTRichTextToolbarRenderer.Hover), automatic);
        }

        TextRenderer.DrawText(g, SR.RichTextBoxToolbar_Automatic, Font, automatic, NTTheme.Resolve(SystemColors.WindowText), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        int columns = NTRichTextToolbar.Palette[0].Length;
        for (int r = 0; r < NTRichTextToolbar.Palette.Length; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                Rectangle cell = CellBounds(r, c);
                g.FillRectangle(NTThemeBrushes.Brush(ColorTranslator.FromHtml(NTRichTextToolbar.Palette[r][c])), cell);
                bool hover = _hover == r * columns + c;
                g.DrawRectangle(NTThemeBrushes.Pen(hover ? NTRichTextToolbarRenderer.Primary : ModernTheme.Parse("#d0d5e2")), cell.X, cell.Y, cell.Width - 1, cell.Height - 1);
            }
        }
    }
}

/// <summary>The table picker of the toolbar: a grid of 8 by 10 cells to choose the rows and columns.</summary>
internal sealed class NTRichTablePicker : Control
{
    internal const int Rows = 8;
    internal const int Columns = 10;
    private const int Cell = 16;
    private const int Gap = 2;
    private const int CaptionHeight = 20;
    private (int Rows, int Columns) _hover;

    public NTRichTablePicker()
    {
        SetStyle(ControlStyles.Selectable, false);
        Size = new Size(Columns * (Cell + Gap) - Gap, Rows * (Cell + Gap) - Gap + CaptionHeight);
    }

    /// <summary>A size was picked: rows and columns.</summary>
    internal event Action<int, int>? Picked;

    internal void Pick(int rows, int columns) => Picked?.Invoke(rows, columns);

    private (int Rows, int Columns) HitTest(Point point)
    {
        int column = point.X / (Cell + Gap);
        int row = point.Y / (Cell + Gap);
        return row >= 0 && row < Rows && column >= 0 && column < Columns && point.X >= 0 && point.Y >= 0 ? (row + 1, column + 1) : (0, 0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        (int, int) hover = HitTest(e.Location);
        if (hover != _hover)
        {
            _hover = hover;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = (0, 0);
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        (int rows, int columns) = HitTest(e.Location);
        if (e.Button == MouseButtons.Left && rows > 0)
        {
            Pick(rows, columns);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(NTTheme.Resolve(SystemColors.Window));
        for (int r = 0; r < Rows; r++)
        {
            for (int c = 0; c < Columns; c++)
            {
                Rectangle cell = new(c * (Cell + Gap), r * (Cell + Gap), Cell, Cell);
                bool on = r < _hover.Rows && c < _hover.Columns;
                if (on)
                {
                    g.FillRectangle(NTThemeBrushes.Brush(NTRichTextToolbarRenderer.Checked), cell);
                }

                g.DrawRectangle(NTThemeBrushes.Pen(on ? NTRichTextToolbarRenderer.Primary : ModernTheme.Parse("#d0d5e2")), cell.X, cell.Y, cell.Width - 1, cell.Height - 1);
            }
        }

        if (_hover.Rows > 0)
        {
            Rectangle caption = new(0, Rows * (Cell + Gap), Width, CaptionHeight);
            TextRenderer.DrawText(g, string.Format(CultureInfo.CurrentCulture, SR.RichTextBoxToolbar_TableSize, _hover.Rows, _hover.Columns),
                Font, caption, NTTheme.Resolve(SystemColors.WindowText), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
