// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

public partial class ListView
{
    private static readonly object s_itemSwipedEvent = new();

    /// <summary>
    ///  A swipe on an item (a sideways flick in a list that scrolls vertically): delete, archive, reveal actions. Raised
    ///  when no <see cref="Control.Swipe"/> handler took the swipe.
    /// </summary>
    [Category("Touch")]
    [Description("Occurs when a finger swipes over an item.")]
    public event EventHandler<ListViewItemSwipedEventArgs>? ItemSwiped
    {
        add => Events.AddHandler(s_itemSwipedEvent, value);
        remove => Events.RemoveHandler(s_itemSwipedEvent, value);
    }

    protected virtual void OnItemSwiped(ListViewItemSwipedEventArgs e) => (Events[s_itemSwipedEvent] as EventHandler<ListViewItemSwipedEventArgs>)?.Invoke(this, e);

    protected override void OnSwipe(SwipeEventArgs e)
    {
        base.OnSwipe(e);
        if (!e.Handled && GetItemAt(e.Location.X, e.Location.Y) is { } item)
        {
            ListViewItemSwipedEventArgs swiped = new(item, e.Direction);
            OnItemSwiped(swiped);
            e.Handled = swiped.Handled;
        }
    }

    /// <summary>
    ///  Whether pulling the content down at its top (a finger on a touch screen) past a threshold raises
    ///  <see cref="RefreshRequested"/>: a spinner shows in the gap and the content stays pulled down until the refresh
    ///  completes (<see cref="RefreshRequestedEventArgs"/>).
    /// </summary>
    [Category("Touch")]
    [DefaultValue(false)]
    [Description("Whether pulling the content down at its top asks for a refresh.")]
    public bool PullToRefresh
    {
        get => NTPullToRefresh;
        set => NTPullToRefresh = value;
    }

    /// <summary>The content was pulled down past the threshold and released, with <see cref="PullToRefresh"/> on.</summary>
    [Category("Touch")]
    [Description("Occurs when the content is pulled down to refresh it.")]
    public event EventHandler<RefreshRequestedEventArgs>? RefreshRequested
    {
        add => NTAddRefreshRequested(value);
        remove => NTRemoveRefreshRequested(value);
    }

    protected virtual void OnRefreshRequested(RefreshRequestedEventArgs e) => NTRaiseRefreshRequested(e);

    internal override void NTOnRefreshRequested(RefreshRequestedEventArgs e) => OnRefreshRequested(e);
}
