// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms
{
    /// <summary>
    /// WinForms-NT (from Wisej.NET): specifies the buttons shown in the toolbar of a <see cref="RichTextBox" />.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Combine the flags to compose the toolbar; <see cref="RichTextBoxToolbarItems.All" /> shows every button.
    /// The buttons appear in a fixed order, grouped and separated by kind.
    /// </para>
    /// </remarks>
    [Flags]
    public enum RichTextBoxToolbarItems
    {
        /// <summary>No buttons.</summary>
        None = 0,

        /// <summary>Undo and redo.</summary>
        History = 0x0001,

        /// <summary>The block format drop-down: paragraph, headings, quote and code.</summary>
        BlockFormat = 0x0002,

        /// <summary>Bold.</summary>
        Bold = 0x0004,

        /// <summary>Italic.</summary>
        Italic = 0x0008,

        /// <summary>Underline.</summary>
        Underline = 0x0010,

        /// <summary>Strikethrough.</summary>
        Strikethrough = 0x0020,

        /// <summary>Text color.</summary>
        ForeColor = 0x0040,

        /// <summary>Highlight color.</summary>
        BackColor = 0x0080,

        /// <summary>Bulleted and numbered lists.</summary>
        Lists = 0x0100,

        /// <summary>Decrease and increase indent.</summary>
        Indent = 0x0200,

        /// <summary>Left, center, right and justified alignment.</summary>
        Alignment = 0x0400,

        /// <summary>Insert and remove a hyperlink.</summary>
        Link = 0x0800,

        /// <summary>Remove character formatting.</summary>
        ClearFormatting = 0x1000,

        /// <summary>The font drop-down, with the fonts of <see cref="RichTextBox.Fonts" />.</summary>
        FontName = 0x2000,

        /// <summary>The font size drop-down, with the sizes of <see cref="RichTextBox.FontSizes" />.</summary>
        FontSize = 0x4000,

        /// <summary>Superscript and subscript.</summary>
        Script = 0x8000,

        /// <summary>Insert a table, choosing its rows and columns.</summary>
        Table = 0x10000,

        /// <summary>Insert a PNG or JPEG picture from a file.</summary>
        Picture = 0x20000,

        /// <summary>Every button.</summary>
        All = History | BlockFormat | FontName | FontSize | Bold | Italic | Underline | Strikethrough | Script | ForeColor | BackColor |
            Lists | Indent | Alignment | Link | Table | Picture | ClearFormatting
    }

    /// <summary>
    /// WinForms-NT (from Wisej.NET): specifies an editing command applied to the current selection of a <see cref="RichTextBox" />.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pass the value to <see cref="RichTextBox.ExecuteCommand(RichTextBoxCommand, string)" />. The commands that take an argument
    /// are <see cref="ForeColor" /> and <see cref="BackColor" /> (a CSS color),
    /// <see cref="CreateLink" /> (an address), <see cref="InsertHtml" /> (an HTML fragment),
    /// <see cref="InsertText" /> (plain text), <see cref="FormatBlock" /> (p, h1, h2, h3, blockquote or pre),
    /// <see cref="FontName" /> (a font family), <see cref="FontSize" /> (a size in points)
    /// and <see cref="InsertTable" /> (rows and columns, as "3x4", up to 100 rows and 30 columns).
    /// An unsafe address, a font name with quotes or semicolons and a size that is not a number are ignored.
    /// </para>
    /// </remarks>
    public enum RichTextBoxCommand
    {
        /// <summary>Undoes the last edit.</summary>
        Undo,

        /// <summary>Redoes the last undone edit.</summary>
        Redo,

        /// <summary>Toggles bold.</summary>
        Bold,

        /// <summary>Toggles italic.</summary>
        Italic,

        /// <summary>Toggles underline.</summary>
        Underline,

        /// <summary>Toggles strikethrough.</summary>
        Strikethrough,

        /// <summary>Toggles superscript.</summary>
        Superscript,

        /// <summary>Toggles subscript.</summary>
        Subscript,

        /// <summary>Sets the text color; the argument is a CSS color.</summary>
        ForeColor,

        /// <summary>Sets the highlight color; the argument is a CSS color.</summary>
        BackColor,

        /// <summary>Toggles a bulleted list.</summary>
        BulletedList,

        /// <summary>Toggles a numbered list.</summary>
        NumberedList,

        /// <summary>Decreases the indent.</summary>
        Outdent,

        /// <summary>Increases the indent.</summary>
        Indent,

        /// <summary>Aligns the paragraph to the left.</summary>
        AlignLeft,

        /// <summary>Centers the paragraph.</summary>
        AlignCenter,

        /// <summary>Aligns the paragraph to the right.</summary>
        AlignRight,

        /// <summary>Justifies the paragraph.</summary>
        Justify,

        /// <summary>Changes the block format; the argument is p, h1, h2, h3, blockquote or pre.</summary>
        FormatBlock,

        /// <summary>Turns the selection into a hyperlink; the argument is the address.</summary>
        CreateLink,

        /// <summary>Removes the hyperlink from the selection.</summary>
        Unlink,

        /// <summary>Removes character formatting from the selection.</summary>
        RemoveFormat,

        /// <summary>Replaces the selection with an HTML fragment; the fragment is sanitized first.</summary>
        InsertHtml,

        /// <summary>Replaces the selection with plain text.</summary>
        InsertText,

        /// <summary>Selects the whole content.</summary>
        SelectAll,

        /// <summary>Sets the font of the selection; the argument is a font family, such as Arial.</summary>
        FontName,

        /// <summary>Sets the font size of the selection; the argument is the size in points, such as 14 or 10.5.</summary>
        FontSize,

        /// <summary>Inserts an empty table at the caret; the argument is the number of rows and columns, as "3x4".</summary>
        InsertTable,

        /// <summary>Inserts an empty row above the row of the caret (in a table).</summary>
        InsertRowAbove,

        /// <summary>Inserts an empty row below the row of the caret (in a table).</summary>
        InsertRowBelow,

        /// <summary>Inserts an empty column left of the cell of the caret (in a table).</summary>
        InsertColumnLeft,

        /// <summary>Inserts an empty column right of the cell of the caret (in a table).</summary>
        InsertColumnRight,

        /// <summary>Deletes the row of the caret (in a table).</summary>
        DeleteRow,

        /// <summary>Deletes the column of the caret (in a table).</summary>
        DeleteColumn,

        /// <summary>Deletes the table of the caret.</summary>
        DeleteTable
    }

    /// <summary>
    /// WinForms-NT (from Wisej.NET): a button added to the toolbar of a <see cref="RichTextBox" /> by the application.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Add it to <see cref="RichTextBox.ToolbarButtons" />; a click raises <see cref="RichTextBox.ToolbarButtonClick" />.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    editor.ToolbarButtons.Add(new RichTextBoxToolbarButton("signature", signatureIcon, "Insert signature"));
    ///    editor.ToolbarButtonClick += (s, e) => {
    ///        if (e.Button.Name == "signature") editor.SelectedHtml = "<p><b>" + userName + "</b></p>";
    ///    };
    /// ]]>
    /// </code>
    /// </example>
    public class RichTextBoxToolbarButton : INotifyPropertyChanged
    {
        private string name = "", text = "", toolTipText = "";
        private bool enabled = true;
        private Image image;

        /// <summary>Creates a button without a name.</summary>
        public RichTextBoxToolbarButton() { }

        /// <summary>Creates a button.</summary>
        /// <param name="name">The name passed back by <see cref="RichTextBox.ToolbarButtonClick" />.</param>
        /// <param name="image">The icon.</param>
        /// <param name="toolTipText">The tooltip.</param>
        public RichTextBoxToolbarButton(string name, Image image = null, string toolTipText = null)
        {
            Name = name;
            Image = image;
            ToolTipText = toolTipText;
        }

        /// <summary>Occurs when a property changes, so that the toolbar is updated.</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Gets or sets the name that identifies the button in <see cref="RichTextBox.ToolbarButtonClick" />.</summary>
        [DefaultValue("")]
        public string Name { get => name; set => Set(ref name, value ?? ""); }

        /// <summary>Gets or sets the icon.</summary>
        [DefaultValue(null)]
        public Image Image { get => image; set => Set(ref image, value); }

        /// <summary>Gets or sets the caption; it is shown when there is no icon.</summary>
        [DefaultValue("")]
        public string Text { get => text; set => Set(ref text, value ?? ""); }

        /// <summary>Gets or sets the tooltip.</summary>
        [DefaultValue("")]
        public string ToolTipText { get => toolTipText; set => Set(ref toolTipText, value ?? ""); }

        /// <summary>Gets or sets whether the button can be clicked; the whole toolbar is disabled while the editor is read-only.</summary>
        [DefaultValue(true)]
        public bool Enabled { get => enabled; set => Set(ref enabled, value); }

        /// <summary>Gets or sets an object with data about the button.</summary>
        [DefaultValue(null)]
        public object Tag { get; set; }

        internal RichTextBoxToolbarButtonCollection Owner { get; set; }

        private void Set<T>(ref T field, T value, [CallerMemberName] string property = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }

    /// <summary>
    /// WinForms-NT (from Wisej.NET): the buttons added to the toolbar of a <see cref="RichTextBox" />.
    /// </summary>
    /// <remarks>
    /// <para>Adding, removing or changing a button updates the toolbar. A button belongs to one collection.</para>
    /// </remarks>
    public class RichTextBoxToolbarButtonCollection : Collection<RichTextBoxToolbarButton>
    {
        internal RichTextBoxToolbarButtonCollection() { }

        /// <summary>Returns the button with the name, or null.</summary>
        /// <param name="name">The name of the button.</param>
        public RichTextBoxToolbarButton this[string name] => this.FirstOrDefault(b => b.Name == name);

        internal event EventHandler Changed;

        /// <inheritdoc />
        protected override void InsertItem(int index, RichTextBoxToolbarButton item)
        {
            Check(item);
            base.InsertItem(index, item);
            Attach(item);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <inheritdoc />
        protected override void SetItem(int index, RichTextBoxToolbarButton item)
        {
            Check(item);
            Detach(this[index]);
            base.SetItem(index, item);
            Attach(item);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <inheritdoc />
        protected override void RemoveItem(int index)
        {
            Detach(this[index]);
            base.RemoveItem(index);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <inheritdoc />
        protected override void ClearItems()
        {
            foreach (var item in this) Detach(item);
            base.ClearItems();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private static void Check(RichTextBoxToolbarButton item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (item.Owner != null) throw new ArgumentException("The button already belongs to a toolbar.", nameof(item));
        }

        private void Attach(RichTextBoxToolbarButton item) { item.Owner = this; item.PropertyChanged += ItemChanged; }

        private void Detach(RichTextBoxToolbarButton item) { item.Owner = null; item.PropertyChanged -= ItemChanged; }

        private void ItemChanged(object sender, PropertyChangedEventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// WinForms-NT (from Wisej.NET): provides the button of <see cref="RichTextBox.ToolbarButtons" /> that was clicked.
    /// </summary>
    public class RichTextBoxToolbarButtonClickEventArgs : EventArgs
    {
        /// <summary>Initializes the event data.</summary>
        /// <param name="button">The clicked button.</param>
        public RichTextBoxToolbarButtonClickEventArgs(RichTextBoxToolbarButton button)
        {
            Button = button ?? throw new ArgumentNullException(nameof(button));
        }

        /// <summary>Gets the clicked button.</summary>
        public RichTextBoxToolbarButton Button { get; }
    }
}
