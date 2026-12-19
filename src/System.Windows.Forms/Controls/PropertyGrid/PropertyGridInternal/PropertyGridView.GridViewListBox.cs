// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms.PropertyGridInternal;

internal partial class PropertyGridView
{
    internal class GridViewListBox : ListBox
    {
        private bool _inSetSelectedIndex;
        private readonly PropertyGridView _owningPropertyGridView;

        public GridViewListBox(PropertyGridView gridView)
        {
            ArgumentNullException.ThrowIfNull(gridView);

            IntegralHeight = false;

            // NT: no WS_BORDER / WS_EX_CLIENTEDGE (CreateParams upstream): the drop-down holder draws the border.
            BorderStyle = BorderStyle.None;
            _owningPropertyGridView = gridView;
            base.BackColor = gridView.BackColor;
        }

        /// <summary>
        ///  Gets the owning PropertyGridView.
        /// </summary>
        internal PropertyGridView OwningPropertyGridView
            => _owningPropertyGridView;

        public virtual bool InSetSelectedIndex() => _inSetSelectedIndex;

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            _inSetSelectedIndex = true;
            base.OnSelectedIndexChanged(e);
            _inSetSelectedIndex = false;
        }
    }
}
