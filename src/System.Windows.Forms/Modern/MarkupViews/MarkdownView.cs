// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Layout;

namespace System.Windows.Forms
{

    /// <summary>Base of the controls that show one formatted text: <see cref="MarkdownView"/> and <see cref="HtmlView"/>.</summary>
    [ToolboxItem(false)]
    [Category("Modern")]
    public abstract partial class MarkupView : MarkupControl
    {
        private readonly MarkupText _content;

        private protected MarkupView(bool html)
        {
            SetAutoSizeMode(AutoSizeMode.GrowAndShrink);
            _content = new MarkupText(this, html ? MarkupTextFormat.Html : MarkupTextFormat.Markdown);
        }

        /// <summary>Gets the text as it is shown, without the markup.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string PlainText
        {
            get
            {
                EnsureLayout();
                return _content.Text;
            }
        }

        /// <summary>Gets or sets whether the control is as high as its text. Its width stays. Otherwise a longer text scrolls.</summary>
        [Browsable(true), EditorBrowsable(EditorBrowsableState.Always), DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        [Category("Layout"), DefaultValue(false), Description("Whether the control is as high as its text.")]
        public override bool AutoSize { get => base.AutoSize; set => base.AutoSize = value; }

        /// <inheritdoc/>
        protected override Size DefaultSize => new(280, 160);

        /// <summary>Selects a part of <see cref="PlainText"/>.</summary>
        /// <param name="start">The first character.</param>
        /// <param name="length">The number of characters.</param>
        public void Select(int start, int length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(start);
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            EnsureLayout();
            SelectIn(_content, start, length);
        }

        internal MarkupText Content => _content;

        internal Point Origin => new(Padding.Left, Padding.Top);

        internal override IEnumerable<(MarkupText Text, Point Origin)> Texts
        {
            get
            {
                // The base constructor asks before there is a text.
                if (_content is not null)
                {
                    yield return (_content, Origin);
                }
            }
        }

        internal void SetSource(string source)
        {
            if (_content.SetSource(source))
            {
                ContentChanged();
            }
        }

        // The height can follow the text.
        private void ContentChanged()
        {
            UpdateView();
            if (AutoSize)
            {
                LayoutTransaction.DoLayout(Parent, this, PropertyNames.Text);
            }
        }

        /// <inheritdoc/>
        public override Size GetPreferredSize(Size proposedSize)
        {
            int width = proposedSize.Width is > 1 and < int.MaxValue / 4 ? proposedSize.Width : Width;
            if (MaximumSize.Width > 0)
            {
                width = Math.Min(width, MaximumSize.Width);
            }

            _content.Layout(width - Padding.Horizontal, CreateLook());
            Size size = new(width, _content.Size.Height + Padding.Vertical);

            // The text may have another width now than it is shown with.
            if (width != ClientSize.Width)
            {
                UpdateView();
            }

            return size;
        }

        /// <inheritdoc/>
        protected override void OnPaddingChanged(EventArgs e)
        {
            base.OnPaddingChanged(e);
            ContentChanged();
        }

        /// <inheritdoc/>
        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ContentChanged();
        }

        internal override int LayoutContent(int width)
        {
            _content.Layout(width - Padding.Horizontal, CreateLook());
            AddTextParts(_content, Origin);
            return _content.Size.Height + Padding.Vertical;
        }

        internal override void RenderContent(Graphics g, Rectangle visible) => RenderText(g, _content, Origin, visible, LookForDrawing());
    }

    /// <summary>
    /// Shows Markdown: headings, lists, tables, quotes, code, links and images, with controls of the application in place of
    /// fenced blocks (<see cref="MarkupControl.BlockTemplates"/>).
    /// </summary>
    /// <remarks>
    /// The text can be selected and copied. Links are reported (<see cref="MarkupControl.LinkClick"/>) and images asked for
    /// (<see cref="MarkupControl.ImageLoading"/>): the control opens and loads nothing itself. Text that arrives in parts is
    /// added with <see cref="AppendText"/>. HTML inside Markdown is shown as text.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    markdownView.Text = "# Orders\n\nOnly **three** are late. See [the list](orders).";
    ///    markdownView.LinkClick += (sender, e) => Navigate(e.Url);
    /// ]]>
    /// </code>
    /// </example>
    [DefaultProperty(nameof(Text)), DefaultEvent(nameof(LinkClick))]
    [Description("Shows Markdown with selection, links, images and controls of the application.")]
    [Category("Modern")]
    [ToolboxItem(true)]
    public partial class MarkdownView : MarkupView
    {
        private readonly System.Text.StringBuilder _pending = new();
        private string _text = string.Empty;
        private bool _showCopyButton = true;

        /// <summary>Initializes an empty view.</summary>
        public MarkdownView()
            : base(html: false)
        {
        }

        /// <summary>Gets or sets the Markdown text.</summary>
        [Category("Appearance"), DefaultValue(""), Description("The Markdown text.")]
        [Editor($"System.ComponentModel.Design.MultilineStringEditor, {Assemblies.SystemDesign}", typeof(System.Drawing.Design.UITypeEditor))]
        [Design.DesignerActionList]
        public override string Text
        {
            get => _text ?? string.Empty;
            set
            {
                value ??= string.Empty;
                if (_text != value)
                {
                    _text = value;
                    SetSource(value);
                    OnTextChanged(EventArgs.Empty);
                }
            }
        }

        /// <summary>Gets or sets whether code blocks have a button that copies them. The default is true.</summary>
        [Category("Appearance"), DefaultValue(true), Description("Whether code blocks have a button that copies them.")]
        public bool ShowCopyButton
        {
            get => _showCopyButton;
            set
            {
                if (_showCopyButton != value)
                {
                    _showCopyButton = value;
                    UpdateView();
                }
            }
        }

        internal override bool HasCopyButtons => ShowCopyButton;

        /// <summary>
        /// Adds text at the end. It can be called from any thread and as often as text arrives: the control shows what
        /// arrived at most once per frame, and lays out only what changed.
        /// </summary>
        /// <param name="text">The text to add. It can end in the middle of a word or of a mark.</param>
        public void AppendText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            bool first;
            lock (_pending)
            {
                first = _pending.Length == 0;
                _pending.Append(text);
            }

            if (!InvokeRequired)
            {
                AppendPending();
            }
            else if (first)
            {
                BeginInvoke(AppendPending);
            }
        }

        private void AppendPending()
        {
            string text;
            lock (_pending)
            {
                text = _pending.ToString();
                _pending.Clear();
            }

            if (text.Length > 0)
            {
                Text += text;
            }
        }
    }

    /// <summary>
    /// Shows simple HTML with CSS: the text of a mail, a help page or a report. It is not a web browser: there are no
    /// scripts, forms or animations, and nothing is loaded.
    /// </summary>
    /// <remarks>
    /// The text can be selected and copied. Links are reported (<see cref="MarkupControl.LinkClick"/>) and images asked for
    /// (<see cref="MarkupControl.ImageLoading"/>). An <c>object</c> element is a place for a control of the application
    /// (<see cref="MarkupControl.BlockTemplates"/>).
    /// </remarks>
    [DefaultProperty(nameof(Html)), DefaultEvent(nameof(LinkClick))]
    [Description("Shows simple HTML with CSS, with selection, links and images.")]
    [Category("Modern")]
    [ToolboxItem(true)]
    public partial class HtmlView : MarkupView
    {
        private static readonly object s_htmlChangedEvent = new();
        private string _html = string.Empty;

        /// <summary>Initializes an empty view.</summary>
        public HtmlView()
            : base(html: true)
        {
        }

        /// <summary>Occurs when <see cref="Html"/> changes.</summary>
        [Category("Property Changed"), Description("Occurs when the Html property changes.")]
        public event EventHandler HtmlChanged
        {
            add => Events.AddHandler(s_htmlChangedEvent, value);
            remove => Events.RemoveHandler(s_htmlChangedEvent, value);
        }

        /// <summary>Raises <see cref="HtmlChanged"/>.</summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnHtmlChanged(EventArgs e) => ((EventHandler)Events[s_htmlChangedEvent])?.Invoke(this, e);

        /// <summary>Gets or sets the HTML: a page or a part of one.</summary>
        [Category("Appearance"), DefaultValue(""), Description("The HTML: a page or a part of one.")]
        [Editor($"System.ComponentModel.Design.MultilineStringEditor, {Assemblies.SystemDesign}", typeof(System.Drawing.Design.UITypeEditor))]
        [Design.DesignerActionList]
        public string Html
        {
            get => _html;
            set
            {
                value ??= string.Empty;
                if (_html != value)
                {
                    _html = value;
                    SetSource(value);
                    OnHtmlChanged(EventArgs.Empty);
                }
            }
        }

        /// <summary>Not used: the text is <see cref="Html"/>.</summary>
        [Browsable(false), EditorBrowsable(EditorBrowsableState.Never), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public override string Text { get => base.Text; set => base.Text = value; }
    }
}
