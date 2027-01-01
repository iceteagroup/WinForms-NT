// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Markup;

namespace System.Windows.Forms
{

    /// <summary>
    /// Shows a conversation and lets the user write in it. The application fills it: the control knows nothing about where
    /// messages come from or go to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Messages are Markdown, plain text or HTML, with attachments and controls of the application between them
    /// (<see cref="PartTemplates"/>) or inside their text (<see cref="BlockTemplates"/>). A message can grow while it is
    /// shown (<see cref="ChatBoxMessage.AppendText"/>, from any thread); the list follows it when the user is at the end.
    /// </para>
    /// <para>
    /// <see cref="Header"/>, <see cref="InputArea"/> and <see cref="EmptyView"/> replace a whole region with a control. Every color has a
    /// palette name that starts with <c>ChatBox.</c> or <c>Markdown.</c> (see <see cref="ModernTheme"/>).
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    chatBox.User = me;
    ///    chatBox.MessageSent += (sender, e) => service.Post(e.Message);
    ///    chatBox.Messages.Add(new ChatBoxMessage(anna, "Only **Outback Lager** is still short."));
    /// ]]>
    /// </code>
    /// </example>
    [DefaultProperty(nameof(Messages)), DefaultEvent(nameof(MessageSent))]
    [Description("A conversation with formatted messages, tools and controls of the application, and an input.")]
    [Category("Modern")]
    [ToolboxItem(true)]
    public partial class ChatBox : Control
    {
        private static readonly object s_messageSendingEvent = new();
        private static readonly object s_messageSentEvent = new();
        private static readonly object s_stopClickEvent = new();
        private static readonly object s_toolClickEvent = new();
        private static readonly object s_attachmentAddingEvent = new();
        private static readonly object s_linkClickEvent = new();
        private static readonly object s_attachmentClickEvent = new();
        private static readonly object s_imageLoadingEvent = new();
        private static readonly object s_loadOlderEvent = new();
        private static readonly object s_inputTextChangedEvent = new();

        private readonly ChatBoxMessageList _list;
        private ChatBoxMessageCollection _messages;
        private ObservableCollection<ChatBoxUser> _typingUsers;
        private ObservableCollection<string> _suggestions;
        private ChatBoxUser _user;
        private string _title = string.Empty;
        private string _subtitle = string.Empty;
        private Control _header;
        private Control _inputArea;
        private Control _emptyView;
        private string _placeholder;
        private string _inputText = string.Empty;
        private bool _isBusy;
        private bool _isReadOnly;
        private bool _canAttach;
        private string[] _allowedExtensions = [];
        private bool _showAvatars = true;
        private bool _showDays = true;
        private string _timeFormat = "t";
        private int _cornerRadius = 10;
        private int _bubbleRadius = 10;

        /// <summary>Initializes an empty conversation.</summary>
        public ChatBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.ContainerControl
                | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            PartTemplates = new ChatBoxPartTemplateCollection();
            Tools = new ChatBoxToolCollection();
            Attachments = new ObservableCollection<ChatBoxAttachmentPart>();
            _list = new ChatBoxMessageList(this);
            _list.LinkClick += (s, e) => OnLinkClick(e);
            _list.ImageLoading += (s, e) => OnImageLoading(e);
            CreateView();
            PartTemplates.CollectionChanged += (s, e) => _list.TemplatesChanged();
            Tools.Changed += (s, e) => OnToolsChanged();
            Attachments.CollectionChanged += AttachmentsChanged;
            Messages = new ChatBoxMessageCollection();
            TypingUsers = new ObservableCollection<ChatBoxUser>();
            Suggestions = new ObservableCollection<string>();
        }

        #region Events

        /// <summary>Occurs when the user sends a message, before it is added: it can be changed or canceled.</summary>
        [Category("Action"), Description("Occurs before a message the user wrote is added. It can be changed or canceled.")]
        public event EventHandler<ChatBoxMessageSendingEventArgs> MessageSending
        {
            add => Events.AddHandler(s_messageSendingEvent, value);
            remove => Events.RemoveHandler(s_messageSendingEvent, value);
        }

        /// <summary>Occurs after a message the user wrote was added to <see cref="Messages"/>.</summary>
        [Category("Action"), Description("Occurs after a message the user wrote was added.")]
        public event EventHandler<ChatBoxMessageEventArgs> MessageSent
        {
            add => Events.AddHandler(s_messageSentEvent, value);
            remove => Events.RemoveHandler(s_messageSentEvent, value);
        }

        /// <summary>Occurs when the stop button is clicked, which is there while <see cref="IsBusy"/> is true.</summary>
        [Category("Action"), Description("Occurs when the stop button is clicked.")]
        public event EventHandler StopClick
        {
            add => Events.AddHandler(s_stopClickEvent, value);
            remove => Events.RemoveHandler(s_stopClickEvent, value);
        }

        /// <summary>Occurs when a tool or an item of its menu is clicked.</summary>
        [Category("Action"), Description("Occurs when a tool is clicked, with the message it is under.")]
        public event EventHandler<ChatBoxToolEventArgs> ToolClick
        {
            add => Events.AddHandler(s_toolClickEvent, value);
            remove => Events.RemoveHandler(s_toolClickEvent, value);
        }

        /// <summary>
        /// Occurs for each file the user attaches (<see cref="CanAttach"/>), before it is in <see cref="Attachments"/>: the
        /// application can refuse it, or start to upload it (<see cref="ChatBoxAttachmentPart.OpenRead"/>,
        /// <see cref="ChatBoxAttachmentPart.Progress"/>). For a file that <see cref="AllowedExtensions"/> does not allow,
        /// <see cref="CancelEventArgs.Cancel"/> is already true. The control uploads nothing by itself.
        /// </summary>
        [Category("Action"), Description("Occurs for each file the user attaches, before it is added. It can be canceled.")]
        public event EventHandler<ChatBoxAttachmentAddingEventArgs> AttachmentAdding
        {
            add => Events.AddHandler(s_attachmentAddingEvent, value);
            remove => Events.RemoveHandler(s_attachmentAddingEvent, value);
        }

        /// <summary>Occurs when a link in a message is clicked. The control does not open it.</summary>
        [Category("Action"), Description("Occurs when a link is clicked. The application decides what opens.")]
        public event EventHandler<MarkupLinkEventArgs> LinkClick
        {
            add => Events.AddHandler(s_linkClickEvent, value);
            remove => Events.RemoveHandler(s_linkClickEvent, value);
        }

        /// <summary>Occurs when an attachment of a message is clicked. The control does not open it.</summary>
        [Category("Action"), Description("Occurs when an attachment is clicked. The application decides what opens.")]
        public event EventHandler<ChatBoxAttachmentEventArgs> AttachmentClick
        {
            add => Events.AddHandler(s_attachmentClickEvent, value);
            remove => Events.RemoveHandler(s_attachmentClickEvent, value);
        }

        /// <summary>Occurs once for each image source in the messages. The control loads nothing by itself.</summary>
        [Category("Behavior"), Description("Occurs when a message contains an image. The application supplies the ones it allows.")]
        public event EventHandler<MarkupImageEventArgs> ImageLoading
        {
            add => Events.AddHandler(s_imageLoadingEvent, value);
            remove => Events.RemoveHandler(s_imageLoadingEvent, value);
        }

        /// <summary>
        /// Occurs when the user scrolls to the first message, so that the application can add earlier ones
        /// (<see cref="ChatBoxMessageCollection.InsertOlder"/>). The view stays where it is.
        /// </summary>
        [Category("Behavior"), Description("Occurs when the user scrolls to the first message.")]
        public event EventHandler LoadOlder
        {
            add => Events.AddHandler(s_loadOlderEvent, value);
            remove => Events.RemoveHandler(s_loadOlderEvent, value);
        }

        /// <summary>Occurs when <see cref="InputText"/> changes: the user writes, or the application sets it.</summary>
        [Category("Property Changed"), Description("Occurs when the InputText property changes.")]
        public event EventHandler InputTextChanged
        {
            add => Events.AddHandler(s_inputTextChangedEvent, value);
            remove => Events.RemoveHandler(s_inputTextChangedEvent, value);
        }

        /// <summary>Raises <see cref="InputTextChanged"/>.</summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnInputTextChanged(EventArgs e) => ((EventHandler)Events[s_inputTextChangedEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="MessageSending"/>.</summary>
        /// <param name="e">The message.</param>
        protected virtual void OnMessageSending(ChatBoxMessageSendingEventArgs e) => ((EventHandler<ChatBoxMessageSendingEventArgs>)Events[s_messageSendingEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="MessageSent"/>.</summary>
        /// <param name="e">The message.</param>
        protected virtual void OnMessageSent(ChatBoxMessageEventArgs e) => ((EventHandler<ChatBoxMessageEventArgs>)Events[s_messageSentEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="StopClick"/>.</summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnStopClick(EventArgs e) => ((EventHandler)Events[s_stopClickEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="ToolClick"/>.</summary>
        /// <param name="e">The tool.</param>
        protected virtual void OnToolClick(ChatBoxToolEventArgs e) => ((EventHandler<ChatBoxToolEventArgs>)Events[s_toolClickEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="AttachmentAdding"/>.</summary>
        /// <param name="e">The attachment.</param>
        protected virtual void OnAttachmentAdding(ChatBoxAttachmentAddingEventArgs e) => ((EventHandler<ChatBoxAttachmentAddingEventArgs>)Events[s_attachmentAddingEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="LinkClick"/>.</summary>
        /// <param name="e">The link.</param>
        protected virtual void OnLinkClick(MarkupLinkEventArgs e) => ((EventHandler<MarkupLinkEventArgs>)Events[s_linkClickEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="AttachmentClick"/>.</summary>
        /// <param name="e">The attachment.</param>
        protected virtual void OnAttachmentClick(ChatBoxAttachmentEventArgs e) => ((EventHandler<ChatBoxAttachmentEventArgs>)Events[s_attachmentClickEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="ImageLoading"/>.</summary>
        /// <param name="e">The image.</param>
        protected virtual void OnImageLoading(MarkupImageEventArgs e) => ((EventHandler<MarkupImageEventArgs>)Events[s_imageLoadingEvent])?.Invoke(this, e);

        /// <summary>Raises <see cref="LoadOlder"/>.</summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnLoadOlder(EventArgs e) => ((EventHandler)Events[s_loadOlderEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>Gets or sets the messages, from the oldest to the newest.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ChatBoxMessageCollection Messages
        {
            get => _messages;
            set
            {
                // The property is never null: without a collection it is empty.
                value ??= [];
                if (ReferenceEquals(_messages, value))
                {
                    return;
                }

                if (_messages is { } old)
                {
                    old.CollectionChanged -= MessagesCollectionChanged;
                }

                ChatBoxMessageCollection before = _messages;
                _messages = value;
                value.CollectionChanged += MessagesCollectionChanged;
                _list.Attach(before, value);
                UpdateEmpty();
            }
        }

        /// <summary>Gets or sets who is writing. The messages of this user are shown on the right.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ChatBoxUser User
        {
            get => _user;
            set
            {
                if (_user != value)
                {
                    _user = value;
                    _list.UpdateView();
                }
            }
        }

        /// <summary>Gets or sets who is typing now, shown under the last message.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ObservableCollection<ChatBoxUser> TypingUsers
        {
            get => _typingUsers;
            set
            {
                // The property is never null: without a collection it is empty.
                value ??= [];
                if (ReferenceEquals(_typingUsers, value))
                {
                    return;
                }

                if (_typingUsers is { } old)
                {
                    old.CollectionChanged -= TypingUsersCollectionChanged;
                }

                _typingUsers = value;
                value.CollectionChanged += TypingUsersCollectionChanged;
                _list.UpdateView();
            }
        }

        /// <summary>Gets or sets replies the user can pick instead of writing. A click sends the text.</summary>
        [Category("Data"), Description("Replies the user can pick instead of writing.")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        public ObservableCollection<string> Suggestions
        {
            get => _suggestions;
            set
            {
                // The property is never null: without a collection it is empty.
                value ??= [];
                if (ReferenceEquals(_suggestions, value))
                {
                    return;
                }

                if (_suggestions is { } old)
                {
                    old.CollectionChanged -= SuggestionsCollectionChanged;
                }

                _suggestions = value;
                value.CollectionChanged += SuggestionsCollectionChanged;
                UpdateSuggestions();
            }
        }

        /// <summary>Gets the files that go with the next message, shown above its text. The user adds them when <see cref="CanAttach"/> is true; the application can too.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ObservableCollection<ChatBoxAttachmentPart> Attachments { get; }

        /// <summary>Gets the buttons, toggles and menus of the application.</summary>
        [Category("Behavior"), Description("Buttons, toggles and menus in the header, the input and under messages.")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        public ChatBoxToolCollection Tools { get; }

        /// <summary>Gets the controls shown for fenced blocks of Markdown messages, by the name of the block.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public MarkupTemplateCollection BlockTemplates => _list.BlockTemplates;

        /// <summary>Gets the functions that show tags of the application in messages (see <see cref="MarkupControl.TagHandlers"/>).</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public MarkupTagHandlerCollection TagHandlers => _list.TagHandlers;

        /// <summary>Gets or sets the function that colors the code in messages, or null (see <see cref="MarkupControl.CodeHighlighter"/>).</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<string, string, IEnumerable<MarkupHighlight>> CodeHighlighter { get => _list.CodeHighlighter; set => _list.CodeHighlighter = value; }

        /// <summary>Gets the controls shown for message parts, by the type of the part.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ChatBoxPartTemplateCollection PartTemplates { get; }

        /// <summary>Gets or sets the title of the header.</summary>
        [Category("Appearance"), DefaultValue(""), Description("The title of the header.")]
        public string Title
        {
            get => _title;
            set
            {
                value ??= string.Empty;
                if (_title != value)
                {
                    _title = value;
                    UpdateHeader();
                }
            }
        }

        /// <summary>Gets or sets the smaller text under the title, for who takes part for example.</summary>
        [Category("Appearance"), DefaultValue(""), Description("The smaller text under the title.")]
        public string Subtitle
        {
            get => _subtitle;
            set
            {
                value ??= string.Empty;
                if (_subtitle != value)
                {
                    _subtitle = value;
                    UpdateHeader();
                }
            }
        }

        /// <summary>Gets or sets what is shown in place of the header, or null for the title and the header tools. Its height is kept.</summary>
        [Category("Appearance"), DefaultValue(null), Description("Replaces the header.")]
        public Control Header { get => _header; set => SetRegion(ref _header, value); }

        /// <summary>Gets or sets what is shown in place of the input. Its height is kept. It can call <see cref="Send(string)"/>.</summary>
        [Category("Appearance"), DefaultValue(null), Description("Replaces the input.")]
        public Control InputArea { get => _inputArea; set => SetRegion(ref _inputArea, value); }

        /// <summary>Gets or sets what is shown while there are no messages, or null for a short text. It fills the area when it is docked, or anchored to the left and the right, and is in the middle otherwise.</summary>
        [Category("Appearance"), DefaultValue(null), Description("Shown while there are no messages.")]
        public Control EmptyView { get => _emptyView; set => SetRegion(ref _emptyView, value); }

        /// <summary>Gets or sets the text shown in the empty input, or null for the default one.</summary>
        [Category("Appearance"), DefaultValue(null), Description("The text shown in the empty input.")]
        public string Placeholder
        {
            get => _placeholder;
            set
            {
                if (_placeholder != value)
                {
                    _placeholder = value;
                    UpdateInput();
                }
            }
        }

        /// <summary>Gets or sets what the user has written and not sent yet.</summary>
        [Category("Data"), DefaultValue(""), Description("What the user has written and not sent yet.")]
        public string InputText
        {
            get => _inputText;
            set
            {
                value = (value ?? string.Empty).ReplaceLineEndings("\n");
                if (_inputText != value)
                {
                    _inputText = value;
                    UpdateInput();
                    OnInputTextChanged(EventArgs.Empty);
                }
            }
        }

        /// <summary>Gets or sets how the text the user writes is read. The default is plain text.</summary>
        [Category("Behavior"), DefaultValue(ChatBoxTextFormat.PlainText), Description("How the text the user writes is read.")]
        public ChatBoxTextFormat InputFormat { get; set; } = ChatBoxTextFormat.PlainText;

        /// <summary>
        /// Gets or sets whether Enter sends the message and Shift+Enter starts a new line (the default). When false, Enter
        /// starts a new line and Ctrl+Enter sends.
        /// </summary>
        [Category("Behavior"), DefaultValue(true), Description("Whether Enter sends the message; Shift+Enter starts a new line.")]
        public bool SendOnEnter { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the application is working on something the user can stop: the send button is a stop button
        /// (<see cref="StopClick"/>), and nothing is sent.
        /// </summary>
        [Category("Behavior"), DefaultValue(false), Description("Whether the send button is a stop button.")]
        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (_isBusy != value)
                {
                    _isBusy = value;
                    UpdateInput();
                }
            }
        }

        /// <summary>Gets or sets whether the conversation can only be read: there is no input.</summary>
        [Category("Behavior"), DefaultValue(false), Description("Whether the conversation can only be read.")]
        public bool IsReadOnly
        {
            get => _isReadOnly;
            set
            {
                if (_isReadOnly != value)
                {
                    _isReadOnly = value;
                    UpdateInput();
                }
            }
        }

        /// <summary>
        /// Gets or sets whether the user can attach files: the message box has an add button that opens the file dialog,
        /// files can be dropped on the control, and files and pictures pasted into the input. The default is false.
        /// </summary>
        [Category("Behavior"), DefaultValue(false), Description("Whether the user can add files with a button, drop them and paste them.")]
        public bool CanAttach
        {
            get => _canAttach;
            set
            {
                if (_canAttach != value)
                {
                    _canAttach = value;
                    AllowDrop = value;
                    UpdateInput();
                }
            }
        }

        /// <summary>Gets or sets the extensions of the files the user can attach (<c>.pdf</c>), or an empty array for all files.</summary>
        [Category("Behavior"), Description("The extensions of the files the user can attach; empty for all files.")]
        public string[] AllowedExtensions
        {
            get => _allowedExtensions;
            set => _allowedExtensions = value ?? [];
        }

        private bool ShouldSerializeAllowedExtensions() => AllowedExtensions is { Length: > 0 };

        private void ResetAllowedExtensions() => AllowedExtensions = [];

        /// <summary>Gets or sets whether the picture or initials of the sender are shown beside a message.</summary>
        [Category("Appearance"), DefaultValue(true), Description("Whether the picture or initials of the sender are shown.")]
        public bool ShowAvatars
        {
            get => _showAvatars;
            set
            {
                if (_showAvatars != value)
                {
                    _showAvatars = value;
                    _list.UpdateView();
                }
            }
        }

        /// <summary>Gets or sets whether a line with the date separates the messages of different days.</summary>
        [Category("Appearance"), DefaultValue(true), Description("Whether a line with the date separates days.")]
        public bool ShowDays
        {
            get => _showDays;
            set
            {
                if (_showDays != value)
                {
                    _showDays = value;
                    _list.UpdateView();
                }
            }
        }

        /// <summary>Gets or sets the format of the time of a message. The default is <c>t</c>, the short time of the culture.</summary>
        [Category("Appearance"), DefaultValue("t"), Description("The format of the time of a message.")]
        public string TimeFormat
        {
            get => _timeFormat;
            set
            {
                if (_timeFormat != value)
                {
                    _timeFormat = value;
                    _list.UpdateView();
                }
            }
        }

        /// <summary>Gets or sets the corner radius of the control.</summary>
        [Category("Appearance"), DefaultValue(10), Description("The corner radius of the control.")]
        public int CornerRadius
        {
            get => _cornerRadius;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                if (_cornerRadius != value)
                {
                    _cornerRadius = value;
                    PerformLayout();
                    Invalidate(true);
                }
            }
        }

        /// <summary>Gets or sets the corner radius of message bubbles, the input and the suggestions.</summary>
        [Category("Appearance"), DefaultValue(10), Description("The corner radius of message bubbles, the input and the suggestions.")]
        public int BubbleRadius
        {
            get => _bubbleRadius;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                if (_bubbleRadius != value)
                {
                    _bubbleRadius = value;
                    _list.UpdateView();
                    Invalidate(true);
                }
            }
        }

        /// <summary>Gets or sets a CSS style sheet for the text of messages, or null (see <see cref="MarkupControl.StyleSheet"/>).</summary>
        [Category("Appearance"), DefaultValue(null), Description("CSS of the application for the text of messages.")]
        [Editor($"System.ComponentModel.Design.MultilineStringEditor, {Assemblies.SystemDesign}", typeof(System.Drawing.Design.UITypeEditor))]
        public string StyleSheet { get => _list.StyleSheet; set => _list.StyleSheet = value; }

        /// <summary>Gets the text selected in the messages, or an empty string.</summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string SelectedText => _list.SelectedText;

        #endregion

        #region Methods

        /// <summary>
        /// Sends what the user has written, as the send button does: <see cref="MessageSending"/>, the new message in
        /// <see cref="Messages"/>, then <see cref="MessageSent"/>.
        /// </summary>
        /// <returns>The message, or null when there was nothing to send, it was canceled, <see cref="IsBusy"/> is true or an attachment is not ready.</returns>
        public ChatBoxMessage Send()
        {
            if (!AttachmentsReady)
            {
                return null;
            }

            string text = (InputText ?? string.Empty).Trim();
            ChatBoxAttachmentPart[] files = Attachments.ToArray();
            ChatBoxMessage message = Send(text, files);
            if (message is not null)
            {
                InputText = string.Empty;
                foreach (ChatBoxAttachmentPart file in files)
                {
                    Attachments.Remove(file);
                }

                Sent(message);
            }

            return message;
        }

        /// <summary>Sends a text of the user, as a suggestion does. What is written in the input stays.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The message, or null when there was nothing to send, it was canceled or <see cref="IsBusy"/> is true.</returns>
        public ChatBoxMessage Send(string text)
        {
            ChatBoxMessage message = Send(text?.Trim(), Array.Empty<ChatBoxAttachmentPart>());
            if (message is not null)
            {
                Sent(message);
            }

            return message;
        }

        private ChatBoxMessage Send(string text, ChatBoxAttachmentPart[] files)
        {
            if (IsBusy || (string.IsNullOrEmpty(text) && files.Length == 0))
            {
                return null;
            }

            var message = new ChatBoxMessage(User);
            foreach (ChatBoxAttachmentPart file in files)
            {
                message.Parts.Add(file);
            }

            if (!string.IsNullOrEmpty(text))
            {
                message.Parts.Add(new ChatBoxTextPart(text, InputFormat));
            }

            var e = new ChatBoxMessageSendingEventArgs(message);
            OnMessageSending(e);
            return e.Cancel ? null : message;
        }

        private void Sent(ChatBoxMessage message)
        {
            Messages?.Add(message);
            OnMessageSent(new ChatBoxMessageEventArgs(message));
        }

        /// <summary>Shows the last message, and follows the end again.</summary>
        public void ScrollToEnd() => _list.ScrollToEnd();

        /// <summary>Scrolls to a message.</summary>
        /// <param name="message">The message.</param>
        public void ScrollIntoView(ChatBoxMessage message)
        {
            ArgumentNullException.ThrowIfNull(message);
            _list.ScrollTo(message);
        }

        /// <summary>Moves the keyboard to the input.</summary>
        /// <returns>Whether the input has it.</returns>
        public bool FocusInput() => _input.Visible && _input.Focus();

        /// <summary>Gets the text a message shows, without the markup.</summary>
        /// <param name="message">The message.</param>
        /// <returns>The text.</returns>
        public string GetPlainText(ChatBoxMessage message)
        {
            ArgumentNullException.ThrowIfNull(message);
            return _list.PlainText(message);
        }

        /// <summary>Shows an image that was not there when <see cref="ImageLoading"/> occurred (see <see cref="MarkupControl.SetImage"/>).</summary>
        /// <param name="source">The source, as the event gave it.</param>
        /// <param name="image">The image, or null to show the alternative text.</param>
        public void SetImage(string source, Image image) => _list.SetImage(source, image);

        #endregion

        internal ChatBoxMessageList List => _list;

        internal void RaiseLoadOlder() => OnLoadOlder(EventArgs.Empty);

        internal void ClickTool(ChatBoxTool tool, ChatBoxMessage message) => OnToolClick(new ChatBoxToolEventArgs(tool, message));

        internal void ClickAttachment(ChatBoxAttachmentPart attachment, ChatBoxMessage message) => OnAttachmentClick(new ChatBoxAttachmentEventArgs(attachment, message));

        private void MessagesCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => UpdateEmpty();

        private void TypingUsersCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => _list.UpdateView();

        private void SuggestionsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) => UpdateSuggestions();

        private void OnToolsChanged()
        {
            _list.ToolsChanged();
            UpdateTools();
        }
    }
}
