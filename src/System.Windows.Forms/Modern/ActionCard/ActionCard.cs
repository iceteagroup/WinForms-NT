// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace System.Windows.Forms
{

    /// <summary>
    /// Displays an actionable card with plain-text details, icon, badge, commands, and optional hosted content.
    /// </summary>
    /// <remarks>
    /// Clicking the card header raises Click and toggles Selected when Selectable is true. Actions and hosted
    /// controls have independent input and never invoke the card header. All text is literal, not HTML.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var card = new ActionCard
    ///    {
    ///        Title = "Rotate TLS certificates", Description = "12 gateways in Europe and Africa",
    ///        Badge = "Due in 3 days", BadgeTone = ActionCardTone.Warning, Selectable = true
    ///    };
    ///    card.Actions.Add(new CardAction { Name = "snooze", Text = "Snooze" });
    ///    card.Actions.Add(new CardAction { Name = "run", Text = "Run now", Primary = true });
    ///    card.ActionClick += (sender, e) => MessageBox.Show(e.Action.Name);
    ///    this.Controls.Add(card);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true)]
    [DefaultProperty(nameof(Title)), DefaultEvent(nameof(Click)), DefaultBindingProperty(nameof(Title))]
    [Description("Displays a card with details, commands, and optional hosted content.")]
    [Category("Modern")]
    public partial class ActionCard : Control
    {
        private static readonly object s_actionClickEvent = new();
        private static readonly object s_selectedChangedEvent = new();

        #region Constructors

        /// <summary>
        /// Initializes a flat card without commands or hosted content.
        /// </summary>
        public ActionCard()
        {
            Actions = new CardActionCollection();
            Actions.Changed += ActionsChanged;
            InitializeView();
        }

        #endregion

        #region Events

        /// <summary>
        /// Occurs when an enabled command is invoked by pointer or keyboard.
        /// </summary>
        [Category("Action"), Description("Occurs when an enabled command is invoked.")]
        public event EventHandler<CardActionEventArgs> ActionClick
        {
            add => Events.AddHandler(s_actionClickEvent, value);
            remove => Events.RemoveHandler(s_actionClickEvent, value);
        }

        /// <summary>
        /// Occurs after Selected changes through user interaction or code.
        /// </summary>
        [Category("Property Changed"), Description("Occurs after Selected changes.")]
        public event EventHandler SelectedChanged
        {
            add => Events.AddHandler(s_selectedChangedEvent, value);
            remove => Events.RemoveHandler(s_selectedChangedEvent, value);
        }

        /// <summary>
        /// Raises ActionClick.
        /// </summary>
        /// <param name="e">Invoked command.</param>
        protected virtual void OnActionClick(CardActionEventArgs e) => ((EventHandler<CardActionEventArgs>)Events[s_actionClickEvent])?.Invoke(this, e);

        /// <summary>
        /// Raises SelectedChanged.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnSelectedChanged(EventArgs e) => ((EventHandler)Events[s_selectedChangedEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets or sets the plain-text title. The default is empty.
        /// </summary>
        [Category("Appearance"), DefaultValue(""), Localizable(true)]
        [Description("The plain-text card title.")]
        [Design.DesignerActionList]
        public string Title { get => title; set => SetText(ref title, value); }

        /// <summary>
        /// Gets or sets the plain-text description. The default is empty.
        /// </summary>
        [Category("Appearance"), DefaultValue(""), Localizable(true)]
        [Description("The plain-text card description.")]
        [Design.DesignerActionList]
        public string Description { get => description; set => SetText(ref description, value); }

        /// <summary>
        /// Gets or sets the plain-text metadata line. The default is empty.
        /// </summary>
        [Category("Appearance"), DefaultValue(""), Localizable(true)]
        [Description("The plain-text metadata line.")]
        public string Meta { get => meta; set => SetText(ref meta, value); }

        /// <summary>
        /// Gets or sets the icon source URL or Wisej theme image name. The default is empty.
        /// </summary>
        [Category("Appearance"), DefaultValue("")]
        [Description("The icon source URL or theme image name.")]
        public string Icon { get => icon; set => SetText(ref icon, value); }

        /// <summary>
        /// Gets or sets the plain-text badge label. The default is empty.
        /// </summary>
        [Category("Appearance"), DefaultValue(""), Localizable(true)]
        [Description("The plain-text badge label.")]
        public string Badge { get => badge; set => SetText(ref badge, value); }

        /// <summary>
        /// Gets or sets the icon's semantic color. The default is Primary.
        /// </summary>
        [Category("Appearance"), DefaultValue(ActionCardTone.Primary)]
        [Description("The semantic icon color.")]
        public ActionCardTone IconTone
        {
            get => iconTone;
            set { ValidateEnum(value); if (iconTone == value) return; iconTone = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets the badge's semantic color. The default is Neutral.
        /// </summary>
        [Category("Appearance"), DefaultValue(ActionCardTone.Neutral)]
        [Description("The semantic badge color.")]
        public ActionCardTone BadgeTone
        {
            get => badgeTone;
            set { ValidateEnum(value); if (badgeTone == value) return; badgeTone = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets the ordered command collection. Edits update the card automatically.
        /// </summary>
        [Category("Data"), MergableProperty(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        [Description("The ordered card commands.")]
        public CardActionCollection Actions { get; }

        /// <summary>
        /// Gets or sets whether header activation toggles Selected. The default is false.
        /// </summary>
        /// <remarks>
        /// Click is raised even when Selectable is false. Changing Selectable does not reset an existing selection.
        /// This member hides Control.Selectable, which controls browser text selection rather than card selection.
        /// </remarks>
        [Category("Behavior"), DefaultValue(false)]
        [Description("Whether header activation toggles Selected.")]
        public new bool Selectable
        {
            get => selectable;
            set { if (selectable == value) return; selectable = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets the selected state. The default is false.
        /// </summary>
        /// <remarks>
        /// Code can set Selected regardless of Selectable. Each actual change raises SelectedChanged.
        /// </remarks>
        [Category("Behavior"), DefaultValue(false), Bindable(true)]
        [Description("Whether the card is selected.")]
        public bool Selected
        {
            get => selected;
            set { if (selected == value) return; selected = value; ViewChanged(); OnSelectedChanged(EventArgs.Empty); }
        }

        /// <summary>
        /// Gets or sets the themed surface elevation. The default is Flat.
        /// </summary>
        [Category("Appearance"), DefaultValue(ActionCardElevation.Flat)]
        [Description("The flat or raised card surface.")]
        public ActionCardElevation Elevation
        {
            get => elevation;
            set { ValidateEnum(value); if (elevation == value) return; elevation = value; ViewChanged(); }
        }

        /// <summary>
        /// Gets or sets the optional Wisej control displayed below the header.
        /// </summary>
        /// <remarks>
        /// Content must be unparented and cannot contain the card. The card owns attached content and disposes it
        /// with the card. Replacing or clearing Content detaches the old control without disposing it.
        /// Content fills the card width and retains its Height; choose a card height large enough to contain it.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    card.Content = new TextBox { Watermark = "Deployment notes", Height = 32 };
        ///    var reusable = card.Content;
        ///    card.Content = null; // The control remains alive for reuse.
        /// ]]>
        /// </code>
        /// </example>
        [Category("Behavior"), DefaultValue(null)]
        [Description("The optional Wisej control hosted below the header.")]
        public Control Content
        {
            get => content;
            set
            {
                if (ReferenceEquals(content, value)) return;
                if (value != null && (value.IsDisposed || ReferenceEquals(value, this) || value.Contains(this) ||
                    (value.Parent != null && !ReferenceEquals(value.Parent, this))))
                    throw new ArgumentException("Content must be an available control without another parent or an ownership cycle.", nameof(value));
                if (content != null) { content.Disposed -= ContentDisposed; Controls.Remove(content); }
                content = value;
                if (content != null) { Controls.Add(content); content.Disposed += ContentDisposed; }
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets the default card size.
        /// </summary>
        protected override Size DefaultSize => new Size(480, 108);

        #endregion

        #region Methods

        /// <summary>
        /// Releases command subscriptions and disposes currently attached content through the base control.
        /// </summary>
        /// <param name="disposing">Whether managed resources should be released.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Actions.Changed -= ActionsChanged;
                Actions.Release();
                ReleaseCommands();
                if (content != null) content.Disposed -= ContentDisposed;
            }
            base.Dispose(disposing);
        }

        #endregion

        #region Implementation

        private string title = "", description = "", meta = "", icon = "", badge = "";
        private ActionCardTone iconTone = ActionCardTone.Primary, badgeTone;
        private ActionCardElevation elevation;
        private bool selectable, selected;
        private Control content;
        private int revision;

        private void SetText(ref string field, string value) { value ??= ""; if (field == value) return; field = value; ViewChanged(); }
        private void ViewChanged() { unchecked { revision++; } UpdateView(); }
        private void ActionsChanged(object sender, EventArgs e) => ViewChanged();
        private bool ShouldSerializeActions() => Actions.Count != 0;
        private void ContentDisposed(object sender, EventArgs e) { if (ReferenceEquals(sender, content)) { content = null; ViewChanged(); } }
        private static void ValidateEnum<T>(T value) where T : struct, Enum
        {
            if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), Convert.ToInt32(value), typeof(T));
        }

        // The web widget's "execute" event: the header was clicked or activated with Enter/Space.
        private void ProcessExecute()
        {
            if (!Enabled || IsDisposed) return;
            if (Selectable) Selected = !Selected;
            OnClick(EventArgs.Empty);
        }

        // The web widget's "actionClick" event.
        private void ProcessActionClick(CardAction action)
        {
            if (!Enabled || IsDisposed) return;
            for (int i = 0; i < Actions.Count; i++)
                if (ReferenceEquals(Actions[i], action) && IsActionEnabled(action))
                {
                    object item = CommandItem;
                    OnActionClick(new CardActionEventArgs(action, i));
                    ExecuteCommand(action, item);
                    return;
                }
        }

        #endregion


    }
}
