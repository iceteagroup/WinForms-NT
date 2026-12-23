// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Design;

/// <summary>
///  The drop-down list of the editors that pick one of several values (a cursor, an image of an image list, a field
///  of a data source): a row per value with an optional picture and a text. A click, or Enter on the selected row,
///  picks; the arrow keys, Home, End, the page keys and typing the first letters move the selection; the row under
///  the mouse is selected. Escape (the drop-down's holder) closes without a pick.
/// </summary>
internal sealed class NTPickerList : ListBox
{
    /// <summary>
    ///  A row: its text, the value it stands for, and what draws its picture in the given rectangle. A row that is not
    ///  <paramref name="Enabled"/> is a hint (why the list is empty): it is drawn gray and cannot be picked.
    /// </summary>
    internal sealed record Item(string Text, object? Value, Action<Graphics, Rectangle>? Paint = null, bool Enabled = true)
    {
        public override string ToString() => Text;
    }

    private const int MaxRows = 10;
    private const int Pad = 4;
    private readonly IWindowsFormsEditorService? _service;
    private readonly Size _picture;
    private readonly bool _framed;

    /// <param name="service">The service whose drop-down a pick closes.</param>
    /// <param name="items">The rows.</param>
    /// <param name="selected">The row of the current value, or -1.</param>
    /// <param name="picture">The size of the rows' pictures; empty for rows of text.</param>
    /// <param name="framed">
    ///  The pictures as Classic's cursor list shows them: each in a box of the color of a control with a frame, 2
    ///  from the left and as high as the row less 2 above and below, the text right after it.
    /// </param>
    /// <param name="maxRows">How many rows show before the list scrolls.</param>
    public NTPickerList(IWindowsFormsEditorService? service, IReadOnlyList<Item> items, int selected, Size picture = default, bool framed = false, int maxRows = MaxRows)
    {
        _service = service;
        _picture = picture;
        _framed = framed;
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;
        ItemHeight = Math.Max(Font.Height + 6, picture.Height + (framed ? 4 : 6));

        int textWidth = 0;
        foreach (Item item in items)
        {
            Items.Add(item);
            textWidth = Math.Max(textWidth, TextRenderer.MeasureText(item.Text, Font).Width);
        }

        int rows = Math.Clamp(items.Count, 1, maxRows);
        int scrollBar = items.Count > maxRows ? SystemInformation.VerticalScrollBarWidth : 0;
        int width = Pad + (picture.IsEmpty ? 0 : picture.Width + Pad + 2) + textWidth + Pad + scrollBar;
        Size = new Size(Math.Clamp(width, 160, 380), rows * ItemHeight);
        if (selected >= 0 && selected < items.Count)
        {
            SelectedIndex = selected;
        }
    }

    /// <summary>The row picked, or <see langword="null"/> when the drop-down closed without a pick.</summary>
    public Item? Picked { get; private set; }

    /// <summary>Shows <paramref name="items"/> in the drop-down of <paramref name="service"/>; the row picked, or <see langword="null"/>.</summary>
    public static async Task<Item?> Pick(IWindowsFormsEditorService service, IReadOnlyList<Item> items, int selected, bool nonBlocking, Size picture = default, bool framed = false, int maxRows = MaxRows)
    {
        using NTPickerList list = new(service, items, selected, picture, framed, maxRows);
        await NTEditorAsync.DropDown(service, list, nonBlocking).ConfigureAwait(true);
        return list.Picked;
    }

    /// <summary>Picks row <paramref name="index"/> and closes the drop-down.</summary>
    internal void PickAt(int index)
    {
        if (index < 0 || index >= Items.Count || !((Item)Items[index]).Enabled)
        {
            return;
        }

        SelectedIndex = index;
        Picked = (Item)Items[index];
        _service?.CloseDropDown();
    }

    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == Keys.Enter)
        {
            e.Handled = true;
            PickAt(SelectedIndex);
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = IndexFromPoint(e.Location);
        if (index >= 0 && index != SelectedIndex)
        {
            SelectedIndex = index;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            PickAt(IndexFromPoint(e.Location));
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
        {
            return;
        }

        Item item = (Item)Items[e.Index];
        bool selected = item.Enabled && (e.State & DrawItemState.Selected) != 0;
        using (var back = (selected ? SystemColors.Highlight : BackColor).GetCachedSolidBrushScope())
        {
            e.Graphics.FillRectangle(back, e.Bounds);
        }

        int x = e.Bounds.X + Pad;
        if (_framed)
        {
            Rectangle box = new(e.Bounds.X + 2, e.Bounds.Y + 2, _picture.Width, e.Bounds.Height - 4);
            using (var face = SystemColors.Control.GetCachedSolidBrushScope())
            {
                NTPixelGrid.FillSnapped(e.Graphics, face, box);
            }

            NTPixelGrid.DrawFrame(e.Graphics, selected ? SystemColors.HighlightText : SystemColors.WindowText, box);
            item.Paint?.Invoke(e.Graphics, box);
            x = box.Right + 2;
        }
        else if (!_picture.IsEmpty)
        {
            Rectangle picture = new(x, e.Bounds.Y + (e.Bounds.Height - _picture.Height) / 2, _picture.Width, _picture.Height);
            item.Paint?.Invoke(e.Graphics, picture);
            x = picture.Right + Pad + 2;
        }

        Rectangle text = new(x, e.Bounds.Y, e.Bounds.Right - x - Pad, e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            item.Text,
            e.Font ?? Font,
            text,
            selected ? SystemColors.HighlightText : item.Enabled ? ForeColor : SystemColors.GrayText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }
}
