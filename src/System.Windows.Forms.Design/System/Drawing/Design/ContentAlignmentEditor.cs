// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms;
using System.Windows.Forms.Design;

namespace System.Drawing.Design;

/// <summary>
///  Edits a <see cref="ContentAlignment"/> in a drop-down that looks and behaves as Classic's: nine buttons laid
///  out as the alignments are, the one of the current value pressed. A click picks one; the arrow keys and Tab move
///  between the buttons and Enter or Space picks the focused one. WinForms-NT: written for this assembly.
/// </summary>
public class ContentAlignmentEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service || value is not ContentAlignment alignment)
        {
            return value;
        }

        using AlignmentUI ui = new(alignment, service);
        await NTEditorAsync.DropDown(service, ui, nonBlocking).ConfigureAwait(true);
        return ui.Picked ? ui.Value : value;
    }

    /// <summary>The drop-down: three rows of three buttons.</summary>
    internal sealed class AlignmentUI : NTCellPicker
    {
        // Classic's measures: 125 by 89; the outer columns 24 wide, the middle one between them with 8 on each side,
        // 2 on the right of the last; rows of 25 with 7 between them.
        private const int SideWidth = 24;
        private const int Gap = 8;
        private const int RightSpace = 2;
        private const int RowHeight = 25;
        private const int RowStep = 32;

        private static readonly ContentAlignment[] s_cells =
        [
            ContentAlignment.TopLeft, ContentAlignment.TopCenter, ContentAlignment.TopRight,
            ContentAlignment.MiddleLeft, ContentAlignment.MiddleCenter, ContentAlignment.MiddleRight,
            ContentAlignment.BottomLeft, ContentAlignment.BottomCenter, ContentAlignment.BottomRight,
        ];

        public AlignmentUI(ContentAlignment value, IWindowsFormsEditorService? service)
            : base(service, s_cells.Length, Math.Max(0, Array.IndexOf(s_cells, value)))
        {
            Size = new Size(125, 2 * RowStep + RowHeight);
            MinimumSize = Size;
        }

        public ContentAlignment Value => s_cells[Current];

        /// <summary>An alignment in the language shown ("Top, Left"): what a screen reader says for the focused button.</summary>
        internal static string CellName(ContentAlignment alignment)
        {
            int index = Math.Max(0, Array.IndexOf(s_cells, alignment));
            string vertical = (index / 3) switch
            {
                0 => SR.NTContentAlignmentEditor_Top,
                1 => SR.NTContentAlignmentEditor_Middle,
                _ => SR.NTContentAlignmentEditor_Bottom,
            };
            string horizontal = (index % 3) switch
            {
                0 => SR.NTContentAlignmentEditor_Left,
                1 => SR.NTContentAlignmentEditor_Center,
                _ => SR.NTContentAlignmentEditor_Right,
            };
            return string.Format(CultureInfo.CurrentCulture, SR.NTContentAlignmentEditor_AccName, vertical, horizontal);
        }

        /// <summary>The button that has the keyboard focus.</summary>
        internal ContentAlignment FocusedCell => s_cells[FocusedIndex];

        /// <summary>The bounds of an alignment's button.</summary>
        internal Rectangle Cell(ContentAlignment alignment) => CellBounds(Array.IndexOf(s_cells, alignment));

        protected override Rectangle CellBounds(int index, Size client)
        {
            // The middle column takes what a wider drop-down adds; the right one stays at the right.
            int right = client.Width - RightSpace - SideWidth;
            int y = index / 3 * RowStep;
            return (index % 3) switch
            {
                0 => new(0, y, SideWidth, RowHeight),
                1 => new(SideWidth + Gap, y, right - Gap - (SideWidth + Gap), RowHeight),
                _ => new(right, y, SideWidth, RowHeight),
            };
        }

        protected override string CellName(int index) => CellName(s_cells[index]);

        protected override int Neighbor(int index, Keys direction)
        {
            int column = index % 3;
            int row = index / 3;
            switch (direction)
            {
                case Keys.Left:
                    column = Math.Max(0, column - 1);
                    break;
                case Keys.Right:
                    column = Math.Min(2, column + 1);
                    break;
                case Keys.Up:
                    row = Math.Max(0, row - 1);
                    break;
                case Keys.Down:
                    row = Math.Min(2, row + 1);
                    break;
                case Keys.Home:
                    column = 0;
                    break;
                case Keys.End:
                    column = 2;
                    break;
            }

            return row * 3 + column;
        }
    }
}
