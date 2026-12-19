// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;

namespace System.Windows.Forms;

/// <summary>A snapshot of elements returned by an <see cref="HtmlDocument"/> or <see cref="HtmlElement"/> query.</summary>
public sealed class HtmlElementCollection : ICollection
{
    private readonly List<HtmlElement> _elements;

    internal HtmlElementCollection(List<HtmlElement> elements) => _elements = elements;

    public HtmlElement? this[int index]
    {
        get
        {
            if (index < 0 || index >= Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, string.Format(SR.InvalidBoundArgument, nameof(index), index, 0, Count - 1));
            }

            return _elements[index];
        }
    }

    /// <summary>The first element whose id (or name) is <paramref name="elementId"/>.</summary>
    public HtmlElement? this[string elementId]
    {
        get
        {
            foreach (HtmlElement element in _elements)
            {
                if (string.Equals(element.Id, elementId, StringComparison.OrdinalIgnoreCase))
                {
                    return element;
                }
            }

            foreach (HtmlElement element in _elements)
            {
                if (string.Equals(element.Name, elementId, StringComparison.OrdinalIgnoreCase))
                {
                    return element;
                }
            }

            return null;
        }
    }

    public HtmlElementCollection GetElementsByName(string name)
        => new([.. _elements.Where(e => e.GetAttribute("name") == name)]);

    public int Count => _elements.Count;

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    void ICollection.CopyTo(Array dest, int index) => ((ICollection)_elements).CopyTo(dest, index);

    public IEnumerator GetEnumerator() => _elements.GetEnumerator();
}
