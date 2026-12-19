// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public partial class SplitContainer
{
    private class SplitContainerMessageFilter : IMessageFilter
    {
        private readonly SplitContainer _owner;

        public SplitContainerMessageFilter(SplitContainer splitContainer)
        {
            _owner = splitContainer;
        }

        bool IMessageFilter.PreFilterMessage(ref Message m)
        {
            if (m.Msg < 0x0100 || m.Msg > 0x0109)
            {
                return false;
            }

            if ((m.Msg == 0x100 && (Keys)(nint)m.WParam == Keys.Escape)
                || (m.Msg == 0x104))
            {
                // Notify that splitMOVE was reverted. This is used in ONKEYUP.
                _owner._splitBegin = false;
                _owner.SplitEnd(false);
                _owner._splitterClick = false;
                _owner._splitterDrag = false;
            }

            return true;
        }
    }
}
