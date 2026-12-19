// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Design;

public partial class ComponentEditorForm
{
    // This should be moved into a shared location
    //  Its a duplication of what exists in the StyleBuilder.
    //
    // NT: upstream custom draws the items with GDI (NM_CUSTOMDRAW, dither brush, WS_EX_STATICEDGE). Here the managed
    // TreeView draws them (full row selection, hot tracking) with taller rows (TVM_SETITEMHEIGHT).
    internal sealed class PageSelector : TreeView
    {
        private const int PADDING_VERT = 3;

        public PageSelector()
        {
            HotTracking = true;
            HideSelection = false;
            BackColor = SystemColors.Control;
            Indent = 0;
            LabelEdit = false;
            Scrollable = false;
            ShowLines = false;
            ShowPlusMinus = false;
            ShowRootLines = false;
            BorderStyle = BorderStyle.FixedSingle;
            Indent = 0;
            FullRowSelect = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ItemHeight += 2 * PADDING_VERT;
        }
    }
}
