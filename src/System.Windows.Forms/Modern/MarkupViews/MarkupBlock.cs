// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.ObjectModel;
using System.ComponentModel;

namespace System.Windows.Forms
{

    /// <summary>
    /// A block of a formatted text that a control of the application shows: a fenced Markdown block (<c>```name</c>) or
    /// an HTML <c>object</c> element whose name is in <see cref="MarkupControl.BlockTemplates"/>, or a tag whose function
    /// in <see cref="MarkupControl.TagHandlers"/> returned an object.
    /// </summary>
    /// <remarks>
    /// It is the argument of a template function, which is called once the block is complete; when its text changes
    /// later, the block raises <see cref="PropertyChanged"/>.
    /// </remarks>
    public sealed class MarkupBlock : INotifyPropertyChanged
    {
        internal MarkupBlock(string name) => Name = name;

        /// <summary>Gets the name of the block.</summary>
        public string Name { get; }

        /// <summary>Gets what follows the name on the first line of the fenced block, or the title of the HTML element.</summary>
        public string Info { get; private set; } = string.Empty;

        /// <summary>Gets the text of the block.</summary>
        public string Text { get; private set; } = string.Empty;

        /// <summary>
        /// Gets the data a function of <see cref="MarkupControl.TagHandlers"/> gave for a tag, or null.
        /// </summary>
        public object Data { get; internal init; }

        /// <summary>Occurs when <see cref="Info"/> or <see cref="Text"/> changes.</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        internal void Update(string info, string text)
        {
            if (Info != info)
            {
                Info = info;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Info)));
            }

            if (Text != text)
            {
                Text = text;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
            }
        }
    }

    /// <summary>
    /// Shows the blocks of one name with a control of the application (see <see cref="MarkupTemplateCollection"/>).
    /// </summary>
    public class MarkupTemplate
    {
        /// <summary>Initializes an empty template.</summary>
        public MarkupTemplate()
        {
        }

        /// <summary>Initializes a template that calls a function.</summary>
        /// <param name="name">The name of the block.</param>
        /// <param name="create">Returns the control for a block, or null to show nothing.</param>
        public MarkupTemplate(string name, Func<MarkupBlock, Control> create)
        {
            Name = name;
            Create = create;
        }

        /// <summary>Gets or sets the name of the block, compared without regard to case.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the function that returns the control of a block.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<MarkupBlock, Control> Create { get; set; }
    }

    /// <summary>
    /// The controls of the application inside a formatted text, by the name of the block they are shown for.
    /// </summary>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    markdownView.BlockTemplates["chart"] = block => new ChartView { Series = Sales(block.Text) };
    /// ]]>
    /// </code>
    /// </example>
    /// <remarks>
    /// Fenced blocks with another name stay code blocks. A control docked to the top, or anchored to the left and the right,
    /// is as wide as the text; any other keeps its width. It is as high as it is (with <see cref="Control.AutoSize"/>, as
    /// its content needs), and is disposed when the block is gone.
    /// </remarks>
    public class MarkupTemplateCollection : ObservableCollection<MarkupTemplate>
    {
        /// <summary>Gets or sets the function for blocks named <paramref name="name"/>; null removes the template.</summary>
        /// <param name="name">The name, compared without regard to case.</param>
        /// <returns>The function, or null when there is none.</returns>
        public Func<MarkupBlock, Control> this[string name]
        {
            get => Find(name)?.Create;
            set
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                Put(name, value is null ? null : new MarkupTemplate(name, value));
            }
        }

        private void Put(string name, MarkupTemplate template)
        {
            MarkupTemplate old = Find(name);
            if (old is null)
            {
                if (template is not null)
                {
                    Add(template);
                }
            }
            else if (template is null)
            {
                Remove(old);
            }
            else
            {
                this[IndexOf(old)] = template;
            }
        }

        private MarkupTemplate Find(string name) => this.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>The names, one per line and in a fixed order.</summary>
        internal string Names => string.Join('\n', this.Select(t => t.Name?.ToLowerInvariant()).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().Order(StringComparer.Ordinal));

        /// <summary>The control of a block, or null.</summary>
        internal Control Create(MarkupBlock block) => Find(block.Name)?.Create?.Invoke(block);
    }
}
