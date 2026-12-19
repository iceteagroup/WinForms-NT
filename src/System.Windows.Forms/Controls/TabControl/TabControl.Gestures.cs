// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

public partial class TabControl
{
    /// <summary>
    ///  A swipe over the pages goes to the next page (left) or the previous one (right), as on phones, unless a handler
    ///  of the application took it. A swipe is only raised where the movement scrolled nothing sideways.
    /// </summary>
    protected override void OnSwipe(SwipeEventArgs e)
    {
        base.OnSwipe(e);
        if (e.Handled || TabCount < 2 || e.Direction is not (SwipeDirection.Left or SwipeDirection.Right))
        {
            return;
        }

        bool forward = (e.Direction == SwipeDirection.Left) != (RightToLeft == RightToLeft.Yes && RightToLeftLayout);
        int index = SelectedIndex + (forward ? 1 : -1);
        if (index >= 0 && index < TabCount)
        {
            SelectedIndex = index;
            e.Handled = true;
        }
    }
}
