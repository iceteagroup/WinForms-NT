// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits <see cref="DockStyle"/> in a drop-down that looks and behaves as Classic's: a button per side around
///  Fill, laid out as the sides dock, and None below; the one of the current value is pressed. A click (or Enter or
///  Space on the focused button) picks one and closes; Escape or a click outside keeps the value. WinForms-NT:
///  written for this assembly (Classic's is in its design assembly).
/// </summary>
public sealed class DockEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (provider.GetService(typeof(IWindowsFormsEditorService)) is not IWindowsFormsEditorService service || value is not DockStyle dock)
        {
            return value;
        }

        using DockUI ui = new(dock, service);
        await NTEditorAsync.DropDown(service, ui, nonBlocking).ConfigureAwait(true);
        return ui.Picked ? ui.Value : value;
    }

    /// <summary>The drop-down: Top, Left, Fill, Right and Bottom laid out as they dock, and None below them.</summary>
    internal sealed class DockUI : NTCellPicker
    {
        // Classic's measures: 94 by 116, the side buttons 20 thick, None 24 high.
        private const int Thickness = 20;
        private const int NoneHeight = 24;

        // In the order of Tab, as in Classic.
        private static readonly DockStyle[] s_cells = [DockStyle.Top, DockStyle.Left, DockStyle.Fill, DockStyle.Right, DockStyle.Bottom, DockStyle.None];
        private static readonly DockStyle[] s_upDown = [DockStyle.Top, DockStyle.Fill, DockStyle.Bottom, DockStyle.None];
        private static readonly DockStyle[] s_leftRight = [DockStyle.Left, DockStyle.Fill, DockStyle.Right];

        public DockUI(DockStyle value, IWindowsFormsEditorService? service)
            : base(service, s_cells.Length, Math.Max(0, Array.IndexOf(s_cells, value)))
        {
            // None is as wide as its text needs in the language shown.
            Size = new Size(Math.Max(94, TextRenderer.MeasureText(SR.DockEditorNoneAccName, Font).Width + 16), 116);
            MinimumSize = Size;
        }

        public DockStyle Value => s_cells[Current];

        /// <summary>The button with the keyboard focus.</summary>
        internal DockStyle FocusedCell => s_cells[FocusedIndex];

        /// <summary>The bounds of a dock style's button.</summary>
        internal Rectangle Cell(DockStyle dock) => CellBounds(Array.IndexOf(s_cells, dock));

        protected override Rectangle CellBounds(int index, Size client)
        {
            int width = client.Width;
            int height = client.Height - NoneHeight;
            return s_cells[index] switch
            {
                DockStyle.Top => new(0, 0, width, Thickness),
                DockStyle.Bottom => new(0, height - Thickness, width, Thickness),
                DockStyle.Left => new(0, Thickness, Thickness, height - 2 * Thickness),
                DockStyle.Right => new(width - Thickness, Thickness, Thickness, height - 2 * Thickness),
                DockStyle.Fill => new(Thickness, Thickness, width - 2 * Thickness, height - 2 * Thickness),
                _ => new(0, height, width, NoneHeight),
            };
        }

        protected override string CellName(int index) => s_cells[index] == DockStyle.None ? SR.DockEditorNoneAccName : s_cells[index].ToString();

        protected override string CellText(int index) => s_cells[index] == DockStyle.None ? SR.DockEditorNoneAccName : "";

        protected override int Neighbor(int index, Keys direction)
        {
            DockStyle cell = s_cells[index];
            DockStyle[] order;
            bool back;
            switch (direction)
            {
                case Keys.Up or Keys.Down:
                    // Up and down go through the middle: from Left and Right as from Fill.
                    cell = cell is DockStyle.Left or DockStyle.Right ? DockStyle.Fill : cell;
                    order = s_upDown;
                    back = direction == Keys.Up;
                    break;
                case Keys.Left or Keys.Right:
                    order = s_leftRight;
                    back = direction == Keys.Left;
                    break;
                default:
                    return index;
            }

            int at = Array.IndexOf(order, cell);
            return at < 0 ? index : Array.IndexOf(s_cells, order[Math.Clamp(at + (back ? -1 : 1), 0, order.Length - 1)]);
        }
    }
}
