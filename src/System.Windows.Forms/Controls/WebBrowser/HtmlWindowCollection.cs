// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;

namespace System.Windows.Forms;

/// <summary>
///  The frames of an <see cref="HtmlWindow"/>. Frames are documents of their own that the WinForms-NT script bridge
///  does not reach yet: the collection is empty.
/// </summary>
public class HtmlWindowCollection : ICollection
{
    private readonly List<HtmlWindow> _windows;

    internal HtmlWindowCollection(List<HtmlWindow> windows) => _windows = windows;

    public HtmlWindow? this[int index]
    {
        get
        {
            if (index < 0 || index >= Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, string.Format(SR.InvalidBoundArgument, nameof(index), index, 0, Count - 1));
            }

            return _windows[index];
        }
    }

    public HtmlWindow? this[string windowId]
    {
        get
        {
            foreach (HtmlWindow window in _windows)
            {
                if (string.Equals(window.Name, windowId, StringComparison.Ordinal))
                {
                    return window;
                }
            }

            throw new ArgumentException(string.Format(SR.InvalidArgument, nameof(windowId), windowId), nameof(windowId));
        }
    }

    public int Count => _windows.Count;

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    void ICollection.CopyTo(Array dest, int index) => ((ICollection)_windows).CopyTo(dest, index);

    public IEnumerator GetEnumerator() => _windows.GetEnumerator();
}
