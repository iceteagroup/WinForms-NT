// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits <see cref="ToolStripStatusLabelBorderSides"/> in a drop-down: a picker in the look of Classic's anchor
///  editor, without check boxes. The label is the raised block in the middle of a sunken box and each of its four
///  edges is a bar: a click on a bar (or Space on the focused one) turns that side on (filled) or off (a dotted
///  outline). None and All below the box set no side and every side. The arrow keys go from bar to bar, Enter or a
///  click outside takes the sides shown, Escape keeps the value. WinForms-NT: written for this assembly.
/// </summary>
public class BorderSidesEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service || value is not ToolStripStatusLabelBorderSides sides)
        {
            return value;
        }

        using BorderSidesUI ui = new(sides, service);
        await NTEditorAsync.DropDown(service, ui, nonBlocking).ConfigureAwait(true);
        return ui.Canceled ? value : ui.Value;
    }

    /// <summary>The drop-down: the label with a bar on each edge, and None and All below.</summary>
    internal sealed class BorderSidesUI : NTSidePicker
    {
        // The bars lie along the edges of the block (they are its borders), as thick as the bars of the anchor editor.
        private const int Inset = 24;
        private const int Thickness = 10;
        private const int Space = 2;
        private const int ButtonHeight = 24;

        private readonly Button _none;
        private readonly Button _all;
        private readonly Control[] _tabOrder;

        public BorderSidesUI(ToolStripStatusLabelBorderSides value, IWindowsFormsEditorService? service)
            : base(service)
        {
            _none = NTEditorUI.Button("none", SR.NTBorderSidesEditor_None, Rectangle.Empty, () => Value = ToolStripStatusLabelBorderSides.None);
            _all = NTEditorUI.Button("all", SR.NTBorderSidesEditor_All, Rectangle.Empty, () => Value = ToolStripStatusLabelBorderSides.All);
            _none.TabIndex = 4;
            _all.TabIndex = 5;
            Controls.Add(_none);
            Controls.Add(_all);
            _tabOrder = [.. base.TabOrder, _none, _all];

            // Both buttons as wide as the wider text needs, in the language shown.
            int button = Math.Max(NTEditorUI.ButtonWidthFor(_none.Text, 42), NTEditorUI.ButtonWidthFor(_all.Text, 42));
            Size = new Size(Math.Max(BoxSize, 3 * Space + 2 * button), BoxSize + ButtonHeight + 2 * Space);
            MinimumSize = Size;
            Value = value;
        }

        public ToolStripStatusLabelBorderSides Value
        {
            get => (this[Side.Left] ? ToolStripStatusLabelBorderSides.Left : 0)
                | (this[Side.Top] ? ToolStripStatusLabelBorderSides.Top : 0)
                | (this[Side.Right] ? ToolStripStatusLabelBorderSides.Right : 0)
                | (this[Side.Bottom] ? ToolStripStatusLabelBorderSides.Bottom : 0);
            internal set
            {
                this[Side.Left] = (value & ToolStripStatusLabelBorderSides.Left) != 0;
                this[Side.Top] = (value & ToolStripStatusLabelBorderSides.Top) != 0;
                this[Side.Right] = (value & ToolStripStatusLabelBorderSides.Right) != 0;
                this[Side.Bottom] = (value & ToolStripStatusLabelBorderSides.Bottom) != 0;
            }
        }

        /// <summary>The bar of a side, in the coordinates of the drop-down.</summary>
        internal Rectangle Bar(ToolStripStatusLabelBorderSides side) => BarOf(side switch
        {
            ToolStripStatusLabelBorderSides.Left => Side.Left,
            ToolStripStatusLabelBorderSides.Top => Side.Top,
            ToolStripStatusLabelBorderSides.Right => Side.Right,
            _ => Side.Bottom,
        });

        protected override Rectangle Box => new(0, 0, ClientSize.Width, ClientSize.Height - ButtonHeight - 2 * Space);

        protected override IReadOnlyList<Control> TabOrder => _tabOrder;

        protected override Rectangle Block(Rectangle box)
            => new(box.X + Inset, box.Y + Inset, box.Width - 2 * Inset, box.Height - 2 * Inset);

        protected override Rectangle BarBounds(Rectangle box, Side side)
        {
            Rectangle block = Block(box);
            int away = Thickness + Space;
            return side switch
            {
                Side.Left => new(block.X - away, block.Y, Thickness, block.Height),
                Side.Top => new(block.X, block.Y - away, block.Width, Thickness),
                Side.Right => new(block.Right + Space, block.Y, Thickness, block.Height),
                _ => new(block.X, block.Bottom + Space, block.Width, Thickness),
            };
        }

        /// <summary>Down from the bottom bar goes to None, Up from a button back to the bottom bar; Left and Right go between the buttons.</summary>
        protected override Control? Neighbor(Control from, Keys direction)
        {
            if (from == _none || from == _all)
            {
                return direction switch
                {
                    Keys.Up => base.Neighbor(from, Keys.Down),
                    Keys.Left => _none,
                    Keys.Right => _all,
                    _ => null,
                };
            }

            return direction == Keys.Down && FocusedSide == Side.Bottom ? _none : base.Neighbor(from, direction);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_none is null)
            {
                // Laid out by the base, before the buttons exist.
                return;
            }

            Size client = ClientSize;
            int top = client.Height - Space - ButtonHeight;
            int width = (client.Width - 3 * Space) / 2;
            _none.Bounds = new Rectangle(Space, top, width, ButtonHeight);
            _all.Bounds = new Rectangle(client.Width - Space - width, top, width, ButtonHeight);
        }
    }
}
