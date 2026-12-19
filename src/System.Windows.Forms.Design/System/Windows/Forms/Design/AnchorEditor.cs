// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits <see cref="AnchorStyles"/> in a drop-down that looks and behaves as Classic's: a sunken box with the
///  control as a raised block in its middle and a bar from each side of the box to the block. A click on a bar (or
///  Space on the focused one) anchors the control to that side or releases it, and the drop-down stays open; Enter
///  or a click outside takes the anchors shown, Escape keeps the value. WinForms-NT: written for this assembly
///  (Classic's is in its design assembly).
/// </summary>
public sealed class AnchorEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service || value is not AnchorStyles anchor)
        {
            return value;
        }

        using AnchorUI ui = new(anchor, service);
        await NTEditorAsync.DropDown(service, ui, nonBlocking).ConfigureAwait(true);
        return ui.Canceled ? value : ui.Value;
    }

    /// <summary>The drop-down: the four anchors as bars between the box (the container) and the block (the control).</summary>
    internal sealed class AnchorUI : NTSidePicker
    {
        // Classic's measures: a box of 90 by 90 with a border of 2, the block 30 from each side, bars 10 thick.
        private const int Border = 2;
        private const int Inset = 30;
        private const int Thickness = 10;

        public AnchorUI(AnchorStyles value, IWindowsFormsEditorService? service)
            : base(service)
        {
            Size = new Size(BoxSize, BoxSize);
            MinimumSize = Size;
            Value = value;
        }

        public AnchorStyles Value
        {
            get => (this[Side.Left] ? AnchorStyles.Left : 0)
                | (this[Side.Top] ? AnchorStyles.Top : 0)
                | (this[Side.Right] ? AnchorStyles.Right : 0)
                | (this[Side.Bottom] ? AnchorStyles.Bottom : 0);
            internal set
            {
                this[Side.Left] = (value & AnchorStyles.Left) != 0;
                this[Side.Top] = (value & AnchorStyles.Top) != 0;
                this[Side.Right] = (value & AnchorStyles.Right) != 0;
                this[Side.Bottom] = (value & AnchorStyles.Bottom) != 0;
            }
        }

        /// <summary>The bar of an anchor, in the coordinates of the drop-down.</summary>
        internal Rectangle Bar(AnchorStyles side) => BarOf(side switch
        {
            AnchorStyles.Left => Side.Left,
            AnchorStyles.Top => Side.Top,
            AnchorStyles.Right => Side.Right,
            _ => Side.Bottom,
        });

        protected override Rectangle Block(Rectangle box)
            => new(box.X + Inset, box.Y + Inset, box.Width - 2 * Inset, box.Height - 2 * Inset);

        protected override Rectangle BarBounds(Rectangle box, Side side)
        {
            int x = box.X + (box.Width - Thickness) / 2;
            int y = box.Y + (box.Height - Thickness) / 2;
            return side switch
            {
                Side.Left => new(box.X + Border, y, Inset - Border, Thickness),
                Side.Top => new(x, box.Y + Border, Thickness, Inset - Border),
                Side.Right => new(box.Right - Inset, y, Inset - Border, Thickness),
                _ => new(x, box.Bottom - Inset, Thickness, Inset - Border),
            };
        }
    }
}
