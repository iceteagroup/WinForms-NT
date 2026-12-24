// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Windows.Forms;

namespace System.Drawing.Design;

public partial class ColorEditor
{
    private sealed partial class ColorUI
    {
        private sealed class ColorEditorTabControl : TabControl
        {
            public ColorEditorTabControl() : base()
            {
            }

            /// <summary>
            ///  NT: in every theme but the classic one, the names of the tabs over a line, the selected one underlined in
            ///  the accent color, without the frames of the tabs and the page.
            /// </summary>
            internal override bool NTPaintNativeClient(PaintEventArgs e)
            {
                if (!NTDialogs.IsFlat)
                {
                    return base.NTPaintNativeClient(e);
                }

                Graphics g = e.Graphics;
                g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Get(KnownColor.Window)), ClientRectangle);
                int unit = LogicalToDeviceUnits(1);
                int bottom = TabCount > 0 ? GetTabRect(0).Bottom : 0;
                using (SolidBrush line = new(NTDialogs.SoftLine))
                {
                    g.FillRectangle(line, 0, bottom - unit, Width, unit);
                }

                for (int i = 0; i < TabCount; i++)
                {
                    Rectangle tab = GetTabRect(i);
                    bool selected = i == SelectedIndex;
                    TextRenderer.DrawText(g, TabPages[i].Text, Font, tab, NTTheme.Get(selected ? KnownColor.WindowText : KnownColor.GrayText),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    if (selected)
                    {
                        g.FillRectangle(NTThemeBrushes.Brush(NTTheme.Accent), tab.X + (4 * unit), bottom - (2 * unit), tab.Width - (8 * unit), 2 * unit);
                    }
                }

                return true;
            }

            protected override void OnGotFocus(EventArgs e)
            {
                TabPage? selectedTab = SelectedTab;
                if (selectedTab is not null && selectedTab.Controls.Count > 0)
                {
                    selectedTab.Controls[0].Focus();
                }
            }
        }
    }
}
