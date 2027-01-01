// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Markup;
using System.Globalization;
using System.Windows.Forms.Layout;

namespace System.Windows.Forms
{

    /// <summary>
    /// Base of the controls that show formatted text (<see cref="MarkdownView"/>, <see cref="HtmlView"/> and the messages
    /// of a <see cref="ChatBox"/>): selection and copying, links, images, and controls of the application inside the text.
    /// System.Drawing.Managed reads, lays out and draws the text.
    /// </summary>
    [ToolboxItem(false)]
    [Category("Modern")]
    public abstract partial class MarkupControl : Control
    {
        internal const int CopyButtonSize = 26;

        private static readonly object s_linkClickEvent = new();
        private static readonly object s_imageLoadingEvent = new();
        private static readonly object s_selectionChangedEvent = new();

        private protected readonly WorkflowParts _parts;
        private protected readonly WorkflowScrollBar _scrollBar;
        private readonly Dictionary<string, Image> _images = new(StringComparer.Ordinal);
        private readonly HostedLayout _layoutEngine = new();
        private string _styleSheet;
        private Func<string, string, IEnumerable<MarkupHighlight>> _codeHighlighter;
        private bool _isTextSelectionEnabled = true;
        private bool _layoutValid;
        private bool _inLayout;
        private bool _arranging;
        private int _layoutQueued;
        private MarkupLook _drawnLook;
        private MarkupText _selected;
        private MarkupText _dragText;
        private (int Start, int End) _dragWord;
        private bool _dragByWord;
        private Point _dragPoint;
        private Timer _dragTimer;
        private int _anchor;
        private int _caret;
        private (MarkupText Text, int Index)? _copied;
        private Timer _copiedTimer;
        private ContextMenuStrip _menu;

        private protected MarkupControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.ContainerControl
                | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
            _parts = new WorkflowParts(this);
            _scrollBar = new WorkflowScrollBar(this);
            _scrollBar.ValueChanged += () =>
            {
                _parts.ScrollOffset = _scrollBar.Value;
                if (!_inLayout)
                {
                    ArrangeHosted();
                    OnScrollChanged();
                }
            };
            _parts.FocusChanged += part => _scrollBar.EnsureVisible(part.Bounds);
            BlockTemplates = new MarkupTemplateCollection();
            BlockTemplates.CollectionChanged += (s, e) => ResetTexts();
            TagHandlers = new MarkupTagHandlerCollection();
            TagHandlers.Changed += ResetTexts;
        }

        // What the application shows inside the texts changed: they are made again.
        private void ResetTexts()
        {
            foreach ((MarkupText text, _) in Texts.ToArray())
            {
                text.ResetHosted();
            }

            UpdateView();
        }

        #region Events

        /// <summary>Occurs when a link is clicked, or activated with Enter. The control does not open it.</summary>
        [Category("Action"), Description("Occurs when a link is clicked. The application decides what opens.")]
        public event EventHandler<MarkupLinkEventArgs> LinkClick
        {
            add => Events.AddHandler(s_linkClickEvent, value);
            remove => Events.RemoveHandler(s_linkClickEvent, value);
        }

        /// <summary>Occurs once for each image source of the text. The control loads nothing by itself.</summary>
        [Category("Behavior"), Description("Occurs when the text contains an image. The application supplies the ones it allows.")]
        public event EventHandler<MarkupImageEventArgs> ImageLoading
        {
            add => Events.AddHandler(s_imageLoadingEvent, value);
            remove => Events.RemoveHandler(s_imageLoadingEvent, value);
        }

        /// <summary>Occurs when the selection changes.</summary>
        [Category("Behavior"), Description("Occurs when the selected text changes.")]
        public event EventHandler SelectionChanged
        {
            add => Events.AddHandler(s_selectionChangedEvent, value);
            remove => Events.RemoveHandler(s_selectionChangedEvent, value);
        }

        /// <summary>Raises <see cref="LinkClick"/>.</summary>
        /// <param name="e">The link.</param>
        protected virtual void OnLinkClick(MarkupLinkEventArgs e) => ((EventHandler<MarkupLinkEventArgs>)Events[s_linkClickEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="ImageLoading"/>.</summary>
        /// <param name="e">The image.</param>
        protected virtual void OnImageLoading(MarkupImageEventArgs e) => ((EventHandler<MarkupImageEventArgs>)Events[s_imageLoadingEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="SelectionChanged"/>.</summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnSelectionChanged(EventArgs e) => ((EventHandler)Events[s_selectionChangedEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets the controls shown inside the text, by the name of the fenced Markdown block (<c>```name</c>) or the HTML
        /// <c>object</c> element they stand for.
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Description("Controls of the application shown inside the text, by the name of the block.")]
        public MarkupTemplateCollection BlockTemplates { get; }

        /// <summary>
        /// Gets the functions that show tags of the application, in HTML and inside Markdown, by the name of the tag.
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Description("Functions that show tags of the application, by the name of the tag.")]
        public MarkupTagHandlerCollection TagHandlers { get; }

        /// <summary>
        /// Gets or sets the function that colors code, or null. It receives the language (<c>cs</c> for <c>```cs</c>) and the
        /// code of each code block, and returns the look of its parts, or null to leave the block as it is.
        /// </summary>
        /// <remarks>It is called again when the text or the theme changes, and for a block that is still growing.</remarks>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Description("The function that colors code blocks.")]
        public Func<string, string, IEnumerable<MarkupHighlight>> CodeHighlighter
        {
            get => _codeHighlighter;
            set
            {
                if (_codeHighlighter != value)
                {
                    _codeHighlighter = value;
                    UpdateView();
                }
            }
        }

        /// <summary>Gets or sets whether the user can select text. The default is true.</summary>
        [Category("Behavior"), DefaultValue(true), Description("Whether the user can select and copy text.")]
        public bool IsTextSelectionEnabled
        {
            get => _isTextSelectionEnabled;
            set
            {
                if (_isTextSelectionEnabled != value)
                {
                    _isTextSelectionEnabled = value;
                    ClearSelection();
                }
            }
        }

        /// <summary>
        /// Gets or sets a CSS style sheet of the application, or null. It comes after the default styles and before those
        /// of an HTML text.
        /// </summary>
        /// <example><code>h1 { font-size: 2em } blockquote { font-style: italic }</code></example>
        [Category("Appearance"), DefaultValue(null), Description("CSS of the application for the text.")]
        [Editor($"System.ComponentModel.Design.MultilineStringEditor, {Assemblies.SystemDesign}", typeof(System.Drawing.Design.UITypeEditor))]
        public string StyleSheet
        {
            get => _styleSheet;
            set
            {
                if (_styleSheet != value)
                {
                    _styleSheet = value;
                    UpdateView();
                }
            }
        }

        /// <summary>Gets the selected text, or an empty string.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string SelectedText => _selected is { SelectionLength: > 0 } text ? text.GetText(text.SelectionStart, text.SelectionLength) : string.Empty;

        /// <summary>Gets the layout engine: the controls inside the text are placed by it.</summary>
        public override LayoutEngine LayoutEngine => _layoutEngine;

        #endregion

        #region Methods

        /// <summary>Selects all the text (in a chat, the text of the message the selection is in, or of the last one).</summary>
        public void SelectAll()
        {
            if (!IsTextSelectionEnabled)
            {
                return;
            }

            EnsureLayout();
            if ((_selected ?? LastText()) is { } text)
            {
                SelectIn(text, 0, text.Length);
            }
        }

        private MarkupText LastText()
        {
            MarkupText last = null;
            foreach ((MarkupText text, _) in Texts)
            {
                last = text;
            }

            return last;
        }

        /// <summary>Removes the selection.</summary>
        public void ClearSelection()
        {
            if (_selected is { } text)
            {
                SelectIn(text, 0, 0);
            }
        }

        /// <summary>Copies the selected text to the clipboard. Does nothing without a selection.</summary>
        public void Copy()
        {
            if (SelectedText is { Length: > 0 } text)
            {
                CopyText(text);
            }
        }

        /// <summary>
        /// Shows an image that was not there when <see cref="ImageLoading"/> occurred, or replaces it. Call it on the
        /// thread of the control.
        /// </summary>
        /// <param name="source">The source, as the event gave it.</param>
        /// <param name="image">The image, or null to show the alternative text. The application keeps it as long as it is shown.</param>
        public void SetImage(string source, Image image)
        {
            ArgumentNullException.ThrowIfNull(source);
            _images[source] = image;
            foreach ((MarkupText text, _) in Texts)
            {
                text.SetImage(source, image);
            }

            UpdateView();
        }

        #endregion

        #region Text

        /// <summary>The texts with their place in the content.</summary>
        internal abstract IEnumerable<(MarkupText Text, Point Origin)> Texts { get; }

        /// <summary>Whether code blocks have a button that copies them.</summary>
        internal virtual bool HasCopyButtons => true;

        private protected bool IsMirroredText => RightToLeft == RightToLeft.Yes;

        /// <summary>The look of the texts now, from the theme and the properties.</summary>
        internal virtual MarkupLook CreateLook() => new()
        {
            Font = Font,
            MonospaceFamily = VisualPaint.MonoFont(12).FontFamily,
            ForeColor = Fade(TextColor),
            LinkColor = Fade(WorkflowDraw.C("Markdown.Link", "#4946EE", "#A5A8FF")),
            MutedColor = Fade(WorkflowDraw.C("Markdown.MutedText", "#5D6A85", "#A3AEC6")),
            CodeBackColor = WorkflowDraw.C("Markdown.Code.Background", "#F3F4F8", "#363944"),
            TableHeaderColor = WorkflowDraw.C("Markdown.Table.Header", "#F3F4F8", "#363944"),
            BorderColor = WorkflowDraw.C("Markdown.Border", "#D7DCE8", "#4A5164"),
            AccentColor = Fade(WorkflowDraw.C("Markdown.Accent", "#4946EE", "#8B8EF9")),
            SelectionColor = WorkflowDraw.C("Markdown.Selection", "#C9CCFF", "#4A4E9C"),
            StyleSheet = StyleSheet,
            CodeHighlighter = CodeHighlighter,
            TagHandlers = TagHandlers,
            RightToLeft = IsMirroredText,
            ObjectNames = BlockTemplates.Names,
        };

        // A color set on the control comes before the palette.
        private protected virtual Color TextColor => ShouldSerializeForeColor() ? ForeColor : WorkflowDraw.C("Markdown.Text", "#13213B", "#E5E9F2");

        private protected Color Fade(Color color) => WorkflowDraw.Fade(color, Enabled);

        internal Image ResolveImage(string source)
        {
            if (!_images.TryGetValue(source, out Image image))
            {
                _images[source] = null;
                var e = new MarkupImageEventArgs(source);
                OnImageLoading(e);

                // The handler can have called SetImage.
                image = _images[source] ?? e.Image;
                _images[source] = image;
            }

            return image;
        }

        /// <summary>A text got a new document: its selection is gone.</summary>
        internal void OnDocumentReplaced(MarkupText text)
        {
            if (ReferenceEquals(text, _selected))
            {
                _selected = null;
                if (IsHandleCreated)
                {
                    BeginInvoke(() => OnSelectionChanged(EventArgs.Empty));
                }
            }

            if (ReferenceEquals(text, _dragText))
            {
                EndDrag();
            }
        }

        #endregion

        #region Parts

        private protected readonly record struct TextPart(MarkupText Text, string Kind, int Index, int Line);

        /// <summary>Adds the links and copy buttons of a text to the parts of the control.</summary>
        internal void AddTextParts(MarkupText text, Point origin)
        {
            for (int i = 0; i < text.Links.Count; i++)
            {
                MarkupText.LinkArea link = text.Links[i];
                for (int line = 0; line < link.Bounds.Count; line++)
                {
                    Rectangle bounds = link.Bounds[line];
                    bounds.Offset(origin);
                    _parts.Add(new TextPart(text, "link", i, line), bounds, () => OnLinkClick(new MarkupLinkEventArgs(link.Url, link.Title, link.Text)),
                        focusable: line == 0, toolTip: string.IsNullOrEmpty(link.Title) ? null : link.Title, radius: 3);
                }
            }

            if (HasCopyButtons)
            {
                for (int i = 0; i < text.CodeBlocks.Count; i++)
                {
                    int index = i;
                    MarkupText.CodeArea code = text.CodeBlocks[i];
                    Rectangle bounds = code.Button;
                    bounds.Offset(origin);
                    _parts.Add(new TextPart(text, "copy", i, 0), bounds, () =>
                    {
                        CopyText(code.Code);
                        ShowCopied(text, index);
                    }, toolTip: ControlText.Get("MarkupCopyCode", null), radius: 5);
                }
            }
        }

        private protected static void CopyText(string text)
        {
            try
            {
                Clipboard.SetText(text);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                // Another program holds the clipboard.
            }
        }

        // The button shows a check mark for a moment.
        private void ShowCopied(MarkupText text, int index)
        {
            _copied = (text, index);
            if (_copiedTimer is null)
            {
                _copiedTimer = new Timer { Interval = 1500 };
                _copiedTimer.Tick += (s, e) =>
                {
                    _copiedTimer.Stop();
                    _copied = null;
                    Invalidate();
                };
            }

            _copiedTimer.Stop();
            _copiedTimer.Start();
            Invalidate();
        }

        /// <summary>Draws a text with its copy buttons and focus ring. The visible part is that of the content.</summary>
        internal void RenderText(Graphics g, MarkupText text, Point origin, Rectangle visible, MarkupLook look)
        {
            text.Restyle(look);
            text.Render(g, origin, look.BorderColor);
            if (_parts.FocusKey is TextPart { Kind: "link" } focused && ReferenceEquals(focused.Text, text) && ShowsFocus(focused) && focused.Index < text.Links.Count)
            {
                foreach (Rectangle line in text.Links[focused.Index].Bounds)
                {
                    WorkflowDraw.Border(g, look.AccentColor, new Rectangle(line.X + origin.X - 2, line.Y + origin.Y, line.Width + 4, line.Height), 3, 1);
                }
            }

            if (!HasCopyButtons)
            {
                return;
            }

            for (int i = 0; i < text.CodeBlocks.Count; i++)
            {
                Rectangle button = text.CodeBlocks[i].Button;
                button.Offset(origin);
                if (!button.IntersectsWith(visible))
                {
                    continue;
                }

                var key = new TextPart(text, "copy", i, 0);
                WorkflowDraw.Fill(g, _parts.IsHot(key) ? WorkflowDraw.Mix(look.CodeBackColor, look.MutedColor, _parts.IsPressed(key) ? 0.3f : 0.18f) : look.CodeBackColor, button, 5);
                if (ShowsFocus(key))
                {
                    WorkflowDraw.Border(g, look.AccentColor, button, 5, 1);
                }

                if (_copied is { } copied && ReferenceEquals(copied.Text, text) && copied.Index == i)
                {
                    WorkflowDraw.Check(g, look.AccentColor, new Rectangle(button.X + 6, button.Y + 6, 14, 14), 1.6f);
                }
                else
                {
                    DrawCopyIcon(g, look.MutedColor, new RectangleF(button.X + 5, button.Y + 5, 16, 16));
                }
            }
        }

        // Two sheets.
        private static void DrawCopyIcon(Graphics g, Color color, RectangleF r)
        {
            using Pen pen = WorkflowDraw.GlyphPen(color, 1.2f);
            g.DrawRectangle(pen, r.X + 5.5f, r.Y + 5.5f, 8, 8);
            g.DrawLines(pen, [new PointF(r.X + 3.5f, r.Y + 10.5f), new PointF(r.X + 2.5f, r.Y + 10.5f), new PointF(r.X + 2.5f, r.Y + 2.5f), new PointF(r.X + 10.5f, r.Y + 2.5f), new PointF(r.X + 10.5f, r.Y + 3.5f)]);
        }

        private protected bool ShowsFocus(object key) => _parts.IsFocused(key) && ShowFocusCues;

        /// <summary>The look for drawing: the theme can have changed without a layout pass.</summary>
        internal MarkupLook LookForDrawing()
        {
            MarkupLook look = CreateLook();
            return look == _drawnLook ? _drawnLook : _drawnLook = look;
        }

        internal WorkflowParts Parts
        {
            get
            {
                EnsureLayout();
                return _parts;
            }
        }

        internal WorkflowScrollBar ScrollBar => _scrollBar;

        #endregion

        #region Selection

        /// <summary>The text at a point of the content (<paramref name="nearest"/>: or the nearest one above or below).</summary>
        private (MarkupText Text, Point Origin)? TextAt(Point content, bool nearest)
        {
            (MarkupText, Point)? best = null;
            int distance = int.MaxValue;
            foreach ((MarkupText text, Point origin) in Texts)
            {
                var bounds = new Rectangle(origin, text.Size);
                if (bounds.Contains(content))
                {
                    return (text, origin);
                }

                int away = Math.Max(0, Math.Max(bounds.Top - content.Y, content.Y - bounds.Bottom));
                if (nearest && away < distance)
                {
                    distance = away;
                    best = (text, origin);
                }
            }

            return best;
        }

        private Point ToContent(Point point) => new(point.X, point.Y + _scrollBar.Value);

        /// <summary>A rectangle of the content in client coordinates.</summary>
        internal Rectangle ToClient(Rectangle content)
        {
            content.Y -= _scrollBar.Value;
            return content;
        }

        internal void SelectIn(MarkupText text, int start, int length)
        {
            if (_selected is not null && !ReferenceEquals(_selected, text))
            {
                _selected.Select(0, 0);
            }

            int oldStart = text.SelectionStart, oldLength = text.SelectionLength;
            text.Select(start, length);
            bool changed = !ReferenceEquals(_selected, text) || oldStart != text.SelectionStart || oldLength != text.SelectionLength;
            _selected = text;
            if (changed)
            {
                Invalidate();
                OnSelectionChanged(EventArgs.Empty);
            }
        }

        /// <summary>Whether a press on this part of the content can start a selection.</summary>
        internal virtual bool SelectsNearestText => true;

        private int _clicks;
        private long _clickTime;
        private Point _clickPoint;

        // Windows counts to two; the third click selects a paragraph.
        private int CountClicks(MouseEventArgs e)
        {
            long now = Environment.TickCount64;
            bool again = now - _clickTime <= SystemInformation.DoubleClickTime && Math.Abs(e.X - _clickPoint.X) <= 4 && Math.Abs(e.Y - _clickPoint.Y) <= 4;
            _clicks = Math.Max(e.Clicks, again ? _clicks + 1 : 1);
            _clickTime = now;
            _clickPoint = e.Location;
            return _clicks;
        }

        private void BeginSelection(MouseEventArgs e)
        {
            int clicks = CountClicks(e);
            if (!IsTextSelectionEnabled || !Enabled || TextAt(ToContent(e.Location), SelectsNearestText) is not { } hit)
            {
                ClearSelection();
                return;
            }

            int position = hit.Text.PositionAt(ToContent(e.Location) - (Size)hit.Origin);
            _dragByWord = clicks == 2;
            if (clicks == 1 && (ModifierKeys & Keys.Shift) != 0 && ReferenceEquals(hit.Text, _selected))
            {
                // Shift and a click: from where the selection began.
                _dragWord = (_anchor, _anchor);
            }
            else if (clicks == 2)
            {
                (int start, int length) = hit.Text.WordAt(position);
                _dragWord = (start, start + length);
            }
            else if (clicks >= 3)
            {
                _dragWord = ParagraphAt(hit.Text.CaretText, position);
            }
            else
            {
                _dragWord = (position, position);
            }

            _dragText = hit.Text;
            _dragPoint = e.Location;
            Capture = true;
            ExtendDrag(e.Location);
        }

        private static (int Start, int End) ParagraphAt(string text, int position)
        {
            position = Math.Min(position, text.Length);
            int start = position == 0 ? 0 : text.LastIndexOf('\n', position - 1) + 1;
            int end = text.IndexOf('\n', position);
            return (start, end < 0 ? text.Length : end);
        }

        private Point? OriginOf(MarkupText wanted)
        {
            foreach ((MarkupText text, Point origin) in Texts)
            {
                if (ReferenceEquals(text, wanted))
                {
                    return origin;
                }
            }

            return null;
        }

        private void ExtendDrag(Point point)
        {
            if (OriginOf(_dragText) is not { } origin)
            {
                EndDrag();
                return;
            }

            int position = _dragText.PositionAt(ToContent(point) - (Size)origin);
            int start = position, end = position;
            if (_dragByWord)
            {
                (int word, int length) = _dragText.WordAt(position);
                (start, end) = (word, word + length);
            }

            (_anchor, _caret) = position < _dragWord.Start ? (_dragWord.End, Math.Min(start, position)) : (_dragWord.Start, Math.Max(_dragWord.End, end));
            SelectIn(_dragText, Math.Min(_anchor, _caret), Math.Abs(_caret - _anchor));
        }

        private void EndDrag()
        {
            if (_dragText is not null)
            {
                _dragText = null;
                _dragTimer?.Stop();
                Capture = false;
            }
        }

        private void ScrollDrag()
        {
            int beyond = _dragPoint.Y < 0 ? _dragPoint.Y : Math.Max(0, _dragPoint.Y - ClientSize.Height);
            if (_dragText is null || beyond == 0)
            {
                _dragTimer.Stop();
                return;
            }

            _scrollBar.SetValue(_scrollBar.Value + Math.Clamp(beyond, -60, 60));
            ExtendDrag(_dragPoint);
        }

        private void MoveCaret(MarkupText text, Keys key, bool control)
        {
            // A selection made by code has no caret yet: its end.
            int start = text.SelectionStart, end = start + text.SelectionLength;
            if (Math.Min(_anchor, _caret) != start || Math.Max(_anchor, _caret) != end)
            {
                (_anchor, _caret) = (start, end);
            }

            string content = text.CaretText;
            switch (key)
            {
                case Keys.Left or Keys.Right when control:
                    _caret = key == Keys.Right ? NextWord(content, _caret) : PreviousWord(content, _caret);
                    break;
                case Keys.Left:
                    _caret = Previous(content, _caret);
                    break;
                case Keys.Right:
                    _caret = Next(content, _caret);
                    break;
                case Keys.Home:
                    _caret = control ? 0 : LineEdge(text, false);
                    break;
                case Keys.End:
                    _caret = control ? content.Length : LineEdge(text, true);
                    break;
                default:
                    if (CaretBounds(text) is { IsEmpty: false } line)
                    {
                        int moved = text.PositionAt(new Point(line.X, key == Keys.Up ? line.Top - (line.Height / 2) : line.Bottom + (line.Height / 2)));
                        _caret = moved == _caret ? (key == Keys.Up ? 0 : content.Length) : moved;
                    }

                    break;
            }

            SelectIn(text, Math.Min(_anchor, _caret), Math.Abs(_caret - _anchor));
            if (OriginOf(text) is { } origin && CaretBounds(text) is { IsEmpty: false } caret)
            {
                caret.Offset(origin);
                _scrollBar.EnsureVisible(caret);
            }
        }

        private Rectangle CaretBounds(MarkupText text)
        {
            if (text.Length == 0)
            {
                return Rectangle.Empty;
            }

            bool last = _caret >= text.Length || text.CaretText[_caret] == '\n';
            Rectangle bounds = text.BoundsOf(last ? Math.Max(0, _caret - 1) : _caret, 1).FirstOrDefault();
            return bounds.IsEmpty ? bounds : new Rectangle(last != IsMirroredText ? bounds.Right : bounds.X, bounds.Y, 1, bounds.Height);
        }

        private int LineEdge(MarkupText text, bool end) => CaretBounds(text) is { IsEmpty: false } line
            ? text.PositionAt(new Point(end != IsMirroredText ? text.Size.Width + 1 : -1, line.Top + (line.Height / 2)))
            : _caret;

        private static int Next(string text, int position) =>
            position >= text.Length ? text.Length : position + StringInfo.GetNextTextElementLength(text, position);

        private static int Previous(string text, int position)
        {
            // From a little before: a text element is rarely longer than this.
            int from = Math.Max(0, position - 32), at = from;
            while (at < position)
            {
                from = at;
                at += Math.Max(1, StringInfo.GetNextTextElementLength(text, at));
            }

            return position <= 0 ? 0 : from;
        }

        private static int NextWord(string text, int position)
        {
            while (position < text.Length && !char.IsWhiteSpace(text[position]))
            {
                position++;
            }

            while (position < text.Length && char.IsWhiteSpace(text[position]))
            {
                position++;
            }

            return position;
        }

        private static int PreviousWord(string text, int position)
        {
            while (position > 0 && char.IsWhiteSpace(text[position - 1]))
            {
                position--;
            }

            while (position > 0 && !char.IsWhiteSpace(text[position - 1]))
            {
                position--;
            }

            return position;
        }

        internal override bool NTHasBuiltInContextMenu => IsTextSelectionEnabled && NTEditContextMenu.ShownOnLongPress;

        /// <summary>Copy and Select all, when the application has no menu of its own. A press on a word selects it first.</summary>
        internal override void NTOnContextMenu(Point clientLocation, bool keyboardActivated)
        {
            for (Control c = this; c is not null; c = c.Parent)
            {
                if (c.ContextMenuStrip is not null)
                {
                    base.NTOnContextMenu(clientLocation, keyboardActivated);
                    return;
                }
            }

            if (!IsTextSelectionEnabled || !Enabled)
            {
                return;
            }

            EnsureLayout();
            if (!keyboardActivated)
            {
                Point content = ToContent(clientLocation);
                if (TextAt(content, false) is not { } at)
                {
                    return;
                }

                int position = at.Text.PositionAt(content - (Size)at.Origin);
                bool inside = ReferenceEquals(at.Text, _selected) && at.Text.SelectionLength > 0 && position >= at.Text.SelectionStart && position <= at.Text.SelectionStart + at.Text.SelectionLength;
                if (!inside)
                {
                    (int start, int length) = at.Text.WordAt(position);
                    (_anchor, _caret) = (start, start + length);
                    SelectIn(at.Text, start, length);
                }
            }

            if (_menu is null)
            {
                _menu = new ContextMenuStrip();
                _menu.Items.Add(new ToolStripMenuItem(SR.NTEditMenuCopy, null, (s, e) => Copy()) { Name = "Copy", ShortcutKeyDisplayString = "Ctrl+C" });
                _menu.Items.Add(new ToolStripMenuItem(SR.NTEditMenuSelectAll, null, (s, e) => SelectAll()) { Name = "SelectAll", ShortcutKeyDisplayString = "Ctrl+A" });
            }

            _menu.Items[0].Enabled = SelectedText.Length > 0;
            _menu.RightToLeft = RightToLeft;
            _menu.ShowInternal(this, keyboardActivated ? new Point(Width / 2, Height / 2) : clientLocation, keyboardActivated);
        }

        internal ContextMenuStrip TextMenu => _menu;

        #endregion

        #region Layout

        /// <summary>The content changed: it is laid out before the next frame, once for all the changes until then.</summary>
        internal void UpdateView()
        {
            if (InvokeRequired)
            {
                QueueLayout(UpdateView);
                return;
            }

            _layoutValid = false;
            Invalidate();
            QueueLayout(() =>
            {
                if (!IsDisposed)
                {
                    EnsureLayout();
                }
            });
        }

        private void QueueLayout(Action layout)
        {
            if (!IsDisposed && IsHandleCreated && Interlocked.Exchange(ref _layoutQueued, 1) == 0)
            {
                try
                {
                    BeginInvoke(() =>
                    {
                        Volatile.Write(ref _layoutQueued, 0);
                        layout();
                    });
                }
                catch (InvalidOperationException)
                {
                    // The window was closed meanwhile.
                    Volatile.Write(ref _layoutQueued, 0);
                }
            }
        }

        /// <summary>Lays the content out in a width, adds its parts, and returns its height.</summary>
        internal abstract int LayoutContent(int width);

        /// <summary>Draws the content (<paramref name="visible"/>: the part of it that is in view).</summary>
        internal abstract void RenderContent(Graphics g, Rectangle visible);

        /// <summary>Where the content is scrolled to after a layout.</summary>
        internal virtual int ScrollAfterLayout(int offset, int maximum) => offset;

        internal virtual void OnScrollChanged()
        {
        }

        internal void EnsureLayout()
        {
            if (_layoutValid || _inLayout || ClientSize.Width <= 0)
            {
                return;
            }

            _inLayout = true;
            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    _parts.Clear();
                    if (!_scrollBar.SetContentHeight(LayoutContent(ClientSize.Width)))
                    {
                        break;
                    }
                }

                _parts.Validate();
                _scrollBar.SetValue(ScrollAfterLayout(_scrollBar.Value, _scrollBar.MaxValue));
                _parts.ScrollOffset = _scrollBar.Value;
                _layoutValid = true;
                ArrangeHosted();
            }
            finally
            {
                _inLayout = false;
            }
        }

        // The controls in the text have the place the text gives them: docking and anchors only say whether they are stretched.
        private sealed class HostedLayout : LayoutEngine
        {
            public override bool Layout(object container, LayoutEventArgs layoutEventArgs) => false;
        }

        internal static bool IsStretched(Control element) =>
            element.Dock is DockStyle.Top or DockStyle.Bottom or DockStyle.Fill || (element.Anchor & (AnchorStyles.Left | AnchorStyles.Right)) == (AnchorStyles.Left | AnchorStyles.Right);

        /// <summary>The size a control of the application has in a width.</summary>
        internal static Size MeasureHosted(Control element, int width)
        {
            bool stretched = IsStretched(element);
            if (!element.AutoSize)
            {
                return new Size(stretched ? width : Math.Min(width, element.Width), element.Height);
            }

            Size size = element.GetPreferredSize(new Size(width, 0));
            return new Size(stretched ? width : Math.Min(width, size.Width), size.Height);
        }

        private readonly List<Control> _hosted = [];

        internal IReadOnlyList<Control> Hosted => _hosted;

        internal void Host(Control element)
        {
            _hosted.Add(element);
            element.SizeChanged += HostedSizeChanged;
            element.Enter += HostedEnter;
            _arranging = true;
            try
            {
                // Out of view until it has its place.
                element.Location = new Point(0, -element.Height - 10);
                Controls.Add(element);
            }
            finally
            {
                _arranging = false;
            }
        }

        internal void Unhost(Control element)
        {
            _hosted.Remove(element);
            element.SizeChanged -= HostedSizeChanged;
            element.Enter -= HostedEnter;
            Controls.Remove(element);
            element.Dispose();
        }

        private void HostedSizeChanged(object sender, EventArgs e)
        {
            if (!_arranging && !_inLayout)
            {
                UpdateView();
            }
        }

        private void HostedEnter(object sender, EventArgs e)
        {
            Rectangle bounds = ((Control)sender).Bounds;
            bounds.Y += _scrollBar.Value;
            if (bounds.Height < ClientSize.Height)
            {
                _scrollBar.EnsureVisible(bounds);
            }
        }

        private void ArrangeHosted()
        {
            if (_hosted.Count > 0)
            {
                _arranging = true;
                try
                {
                    ArrangeHostedControls();
                }
                finally
                {
                    _arranging = false;
                }
            }
        }

        internal virtual void ArrangeHostedControls()
        {
            foreach ((MarkupText text, Point origin) in Texts)
            {
                text.ArrangeHosted(origin);
            }
        }

        /// <summary>Places a control at bounds of the content.</summary>
        internal void ArrangeHosted(Control element, Rectangle content)
        {
            Rectangle bounds = ToClient(content);
            if (element.Bounds != bounds)
            {
                element.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
        }

        /// <inheritdoc/>
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            EnsureLayout();
            Graphics g = e.Graphics;
            GraphicsState saved = g.Save();
            WorkflowDraw.Prepare(g);
            g.TranslateTransform(0, -_scrollBar.Value);
            RenderContent(g, new Rectangle(0, _scrollBar.Value, ClientSize.Width, Math.Max(1, ClientSize.Height)));
            g.Restore(saved);
        }

        /// <inheritdoc/>
        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            if (!_inLayout)
            {
                UpdateView();
            }
        }

        /// <inheritdoc/>
        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            UpdateView();
        }

        /// <inheritdoc/>
        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            UpdateView();
        }

        /// <inheritdoc/>
        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            UpdateView();
        }

        /// <inheritdoc/>
        protected override void OnRightToLeftChanged(EventArgs e)
        {
            base.OnRightToLeftChanged(e);
            UpdateView();
        }

        /// <inheritdoc/>
        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            UpdateView();
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _dragTimer?.Dispose();
                _copiedTimer?.Dispose();
                _menu?.Dispose();
                _parts.Dispose();
            }

            base.Dispose(disposing);
        }

        #endregion

        #region Mouse and keyboard

        /// <inheritdoc/>
        protected override void OnMouseDown(MouseEventArgs e)
        {
            EnsureLayout();
            if (CanFocus && !Focused)
            {
                Focus();
            }

            if (e.Button == MouseButtons.Left)
            {
                if (_parts.HitTest(e.Location) is { Enabled: true, Activate: not null })
                {
                    _parts.OnMouseDown(e);
                }
                else
                {
                    BeginSelection(e);
                }
            }

            base.OnMouseDown(e);
        }

        /// <inheritdoc/>
        protected override void OnMouseMove(MouseEventArgs e)
        {
            EnsureLayout();
            if (_dragText is not null)
            {
                _dragPoint = e.Location;
                ExtendDrag(e.Location);

                // Beyond the edge the content scrolls until the pointer is back.
                if (_dragText is not null && _scrollBar.MaxValue > 0 && (e.Y < 0 || e.Y > ClientSize.Height))
                {
                    if (_dragTimer is null)
                    {
                        _dragTimer = new Timer { Interval = 40 };
                        _dragTimer.Tick += (s, a) => ScrollDrag();
                    }

                    _dragTimer.Start();
                }
                else
                {
                    _dragTimer?.Stop();
                }
            }
            else
            {
                _parts.OnMouseMove(e);
                if (_parts.HotKey is null && IsTextSelectionEnabled && Enabled && TextAt(ToContent(e.Location), false) is not null)
                {
                    Cursor = Cursors.IBeam;
                }
            }

            base.OnMouseMove(e);
        }

        /// <inheritdoc/>
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragText is not null)
            {
                EndDrag();
            }
            else
            {
                _parts.OnMouseUp(e);
            }

            base.OnMouseUp(e);
        }

        /// <inheritdoc/>
        protected override void OnMouseLeave(EventArgs e)
        {
            _parts.OnMouseLeave();
            _scrollBar.OnMouseLeave();
            base.OnMouseLeave(e);
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!_scrollBar.OnMouseWheel(e))
            {
                base.OnMouseWheel(e);
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
            {
                _scrollBar.OnCaptureLost();
                _dragText = null;
                _dragTimer?.Stop();
            }

            base.OnMouseCaptureChanged(e);
        }

        /// <inheritdoc/>
        protected override void OnGotFocus(EventArgs e)
        {
            // With the keyboard the first link has the focus; a click starts a selection.
            if (MouseButtons == MouseButtons.None)
            {
                EnsureLayout();
                _parts.OnEnter((ModifierKeys & Keys.Shift) != 0);
            }

            Invalidate();
            base.OnGotFocus(e);
        }

        /// <inheritdoc/>
        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        /// <inheritdoc/>
        protected override bool IsInputKey(Keys keyData)
            => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

        /// <inheritdoc/>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!e.Handled)
            {
                EnsureLayout();
                e.Handled = HandleKey(e);
            }
        }

        private bool HandleKey(KeyEventArgs e)
        {
            if (e.KeyData == (Keys.Control | Keys.C) || e.KeyData == (Keys.Control | Keys.Insert))
            {
                Copy();
                return true;
            }

            if (e.KeyData == (Keys.Control | Keys.A))
            {
                SelectAll();
                return true;
            }

            if (e.Shift && !e.Alt && _selected is not null && e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End)
            {
                MoveCaret(_selected, e.KeyCode, e.Control);
                return true;
            }

            if (e.KeyData == Keys.Escape && SelectedText.Length > 0)
            {
                ClearSelection();
                return true;
            }

            // Tab goes through the links and buttons; the arrows scroll.
            if (e.Modifiers == Keys.None && ScrollBy(e.KeyCode) is int offset)
            {
                int before = _scrollBar.Value;
                _scrollBar.SetValue(offset);
                return _scrollBar.Value != before;
            }

            return _parts.OnKeyDown(e.KeyData);
        }

        private int? ScrollBy(Keys key) => _scrollBar.MaxValue <= 0 ? null : key switch
        {
            Keys.Up => _scrollBar.Value - 40,
            Keys.Down => _scrollBar.Value + 40,
            Keys.PageUp => _scrollBar.Value - (ClientSize.Height * 9 / 10),
            Keys.PageDown => _scrollBar.Value + (ClientSize.Height * 9 / 10),
            Keys.Home => 0,
            Keys.End => _scrollBar.MaxValue,
            _ => null,
        };

        /// <inheritdoc/>
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if ((keyData & (Keys.KeyCode | Keys.Control | Keys.Alt)) == Keys.Tab && Focused)
            {
                EnsureLayout();
                if (_parts.ProcessTab((keyData & Keys.Shift) == 0))
                {
                    return true;
                }
            }

            return base.ProcessDialogKey(keyData);
        }

        #endregion

        #region Scroll bar (non-client area)

        internal override Padding NTNonClientPadding => _scrollBar?.Padding ?? Padding.Empty;

        internal override void NTPaintNonClient(Graphics g) => _scrollBar?.Paint(g);

        internal override void NTOnNonClientMouseMove(Point windowLocation) => _scrollBar.OnNonClientMouseMove(windowLocation);

        internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
        {
            if (!_scrollBar.OnNonClientMouseDown(windowLocation, button))
            {
                base.NTOnNonClientMouseDown(windowLocation, button, clicks);
            }
        }

        internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button) => _scrollBar.OnNonClientMouseUp(windowLocation, button);

        internal override bool NTHandlesMouseWheel => _scrollBar?.Visible ?? false;

        internal override bool? NTCanScrollFurther(bool vertical, bool forward) => _scrollBar?.CanScrollFurther(vertical, forward) ?? false;

        internal override NTScrollArea? NTScrollArea => _scrollBar?.ScrollArea;

        internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars => _scrollBar?.DragBars ?? [];

        #endregion
    }
}
