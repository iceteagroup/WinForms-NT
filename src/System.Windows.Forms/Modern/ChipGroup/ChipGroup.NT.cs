// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// ChipGroup (wisej.web.ChipGroup.js): the SegmentedButton options become ChipLabel chips in a wrapping flow (6 pixel
// gaps). Appearance maps to the chip variant (Raised = soft, Outlined = outline, Pill = filled), selected chips use
// the primary tone, and the chip close button removes the item and raises ChipClosed.
public partial class ChipGroup
{
    private const int FlowGap = 6;

    private protected override Control CreateOption(Segment segment)
    {
        ChipLabel chip = new() { Selectable = false };
        chip.Click += OnChipClick;
        chip.CloseClick += OnChipCloseClick;
        return chip;
    }

    private protected override void UpdateOption(Control control, Segment segment, int index)
    {
        ChipLabel chip = (ChipLabel)control;
        string label = segment.Text;
        if (ShowCounts && segment.Count is int count)
        {
            label += " (" + count.ToString(Globalization.CultureInfo.CurrentCulture) + ")";
        }

        bool selected = IsSelected(segment);
        chip.CloseText = CloseText ?? VisualText.Get("ChipGroupDefaultCloseText", null);
        chip.Text = label;
        chip.Icon = segment.Icon;
        chip.Selected = selected;
        chip.Variant = Appearance switch { SegmentAppearance.Outlined => ChipVariant.Outline, SegmentAppearance.Pill => ChipVariant.Filled, _ => ChipVariant.Soft };
        chip.Tone = selected ? ChipTone.Primary : ChipTone.Neutral;
        chip.ChipSize = SegmentSize switch { SegmentSize.Small => ChipSize.Small, SegmentSize.Large => ChipSize.Large, _ => ChipSize.Medium };
        chip.Closable = Closable;
        chip.Enabled = segment.Enabled;
        chip.RightToLeft = RightToLeft;
    }

    private protected override void LayoutOptions()
    {
        bool rtl = RightToLeft == RightToLeft.Yes;
        int left = 4, right = Width - 4;
        int x = rtl ? right : left, y = 4, lineHeight = 0;
        foreach (Segment segment in Items)
        {
            if (GetOptionControl(segment) is not ChipLabel chip)
            {
                continue;
            }

            Size size = chip.GetPreferredSize(Size.Empty);
            if (Stretch)
            {
                // Each chip on its own row, filling the width.
                chip.Bounds = new Rectangle(left, y, Math.Max(0, right - left), size.Height);
                y += size.Height + FlowGap;
                continue;
            }

            size.Width = Math.Min(size.Width, Math.Max(0, right - left));
            bool fits = rtl ? x - size.Width >= left : x + size.Width <= right;
            if (!fits && lineHeight > 0)
            {
                x = rtl ? right : left;
                y += lineHeight + FlowGap;
                lineHeight = 0;
            }

            chip.Bounds = rtl ? new Rectangle(x - size.Width, y, size.Width, size.Height) : new Rectangle(x, y, size.Width, size.Height);
            x += rtl ? -(size.Width + FlowGap) : size.Width + FlowGap;
            lineHeight = Math.Max(lineHeight, size.Height);
        }
    }

    private protected override void PaintTrack(Graphics g)
    {
        // The chipgroup/row appearance has no track.
    }

    private void OnChipClick(object? sender, EventArgs e)
    {
        if (SegmentOf(sender) is { } segment)
        {
            ProcessItemClick(segment);
        }
    }

    private void OnChipCloseClick(object? sender, EventArgs e)
    {
        if (SegmentOf(sender) is { } segment)
        {
            ProcessChipClose(segment);
        }
    }

    /// <summary>Removes a closed chip (if enabled and Closable) and raises ChipClosed with its former index.</summary>
    internal void ProcessChipClose(Segment item)
    {
        if (!Closable || IsDisposed || !Enabled || !item.Enabled || !Items.Contains(item))
        {
            return;
        }

        int index = Items.IndexOf(item);
        SetRemovedIndex(index);
        Items.RemoveAt(index);

        // A selection callback can reinsert the item; do not report that it remains removed in that case.
        if (!IsDisposed && !Items.Contains(item))
        {
            OnChipClosed(new SegmentEventArgs(item, index));
        }
    }
}
