// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.Drawing.Markup;

namespace System.Windows.Forms
{

    /// <summary>
    /// The functions of the application that show tags of a formatted text, by the name of the tag, such as <c>mention</c> for
    /// <c>&lt;mention id="5"&gt;Ann&lt;/mention&gt;</c>.
    /// </summary>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    markdownView.TagHandlers["mention"] = tag => MarkupTagContent.FromText("@" + tag.Text, "color: teal");
    /// ]]>
    /// </code>
    /// </example>
    /// <remarks>
    /// A function returns what the text shows for the tag, or null to leave the tag as it is without one. For
    /// <see cref="MarkupTagContent.FromObject"/> the text shows the control that the template of
    /// <see cref="MarkupControl.BlockTemplates"/> with the name of the tag makes, or an empty frame without a template. In Markdown a tag
    /// begins and ends in one paragraph, heading or table cell, and the tags without a function are text. The attributes and
    /// the text come from the document: an application that did not write it must check them.
    /// </remarks>
    public sealed class MarkupTagHandlerCollection : IEnumerable<KeyValuePair<string, Func<MarkupTag, MarkupTagContent>>>
    {
        private readonly Dictionary<string, Func<MarkupTag, MarkupTagContent>> _handlers = new(StringComparer.OrdinalIgnoreCase);

        internal MarkupTagHandlerCollection()
        {
        }

        internal event Action Changed;

        /// <summary>Gets the number of functions.</summary>
        public int Count => _handlers.Count;

        /// <summary>Gets or sets the function for tags named <paramref name="name"/>; null removes it.</summary>
        /// <param name="name">The name, compared without regard to case.</param>
        /// <returns>The function, or null when there is none.</returns>
        public Func<MarkupTag, MarkupTagContent> this[string name]
        {
            get => _handlers.GetValueOrDefault(name);
            set
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                if (value is null)
                {
                    if (!_handlers.Remove(name))
                    {
                        return;
                    }
                }
                else
                {
                    _handlers[name] = value;
                }

                Changed?.Invoke();
            }
        }

        /// <summary>Removes all the functions.</summary>
        public void Clear()
        {
            if (_handlers.Count > 0)
            {
                _handlers.Clear();
                Changed?.Invoke();
            }
        }

        /// <inheritdoc/>
        public IEnumerator<KeyValuePair<string, Func<MarkupTag, MarkupTagContent>>> GetEnumerator() => _handlers.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
