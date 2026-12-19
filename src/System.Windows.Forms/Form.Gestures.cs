// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

// Form.EdgeSwipe (docs/TOUCH-GESTURES.md): a swipe that starts at the left or right edge of the screen, to open a drawer
// or go back. Only a form with a handler gets the edge: without one the system's own edge gestures (iOS's back swipe)
// and the controls there keep it.
public partial class Form
{
    private static readonly object s_edgeSwipeEvent = new();

    /// <summary>
    ///  A swipe that started within 20 logical pixels of the left or right edge of the screen (its
    ///  <see cref="SwipeEventArgs.Direction"/> is <see cref="SwipeDirection.Left"/> or <see cref="SwipeDirection.Right"/>).
    ///  While the form has a handler, a finger that goes down in that zone does not scroll or press what is there.
    /// </summary>
    [Category("Touch")]
    [Description("Occurs when a finger swipes in from the left or right edge of the screen.")]
    public event EventHandler<SwipeEventArgs>? EdgeSwipe
    {
        add => Events.AddHandler(s_edgeSwipeEvent, value);
        remove => Events.RemoveHandler(s_edgeSwipeEvent, value);
    }

    protected virtual void OnEdgeSwipe(SwipeEventArgs e) => (Events[s_edgeSwipeEvent] as EventHandler<SwipeEventArgs>)?.Invoke(this, e);

    /// <summary>Whether the form takes edge swipes: a handler, or an override of <see cref="OnEdgeSwipe"/>.</summary>
    internal bool NTHandlesEdgeSwipe
        => Events[s_edgeSwipeEvent] is not null || new Action<SwipeEventArgs>(OnEdgeSwipe).Method.DeclaringType != typeof(Form);

    internal void NTRaiseEdgeSwipe(SwipeEventArgs e) => OnEdgeSwipe(e);
}
