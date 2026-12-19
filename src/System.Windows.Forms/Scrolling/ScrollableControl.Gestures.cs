// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

// Pull to refresh (docs/TOUCH-GESTURES.md, "Events").
public partial class ScrollableControl
{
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
