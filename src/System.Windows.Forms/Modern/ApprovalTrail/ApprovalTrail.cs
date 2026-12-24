// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;

namespace System.Windows.Forms
{
    /// <summary>
    /// Displays an approval workflow with participant portraits, decisions, comments, and action requests.
    /// </summary>
    /// <remarks>
    /// Approved and Rejected notify the application of a requested action. The control never changes
    /// workflow states automatically and does not authenticate or authorize the current user.
    /// Actions target the first Pending step in collection order. Applications must validate permissions,
    /// persist the decision, and update the relevant steps. Stale browser interactions are ignored.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var trail = new ApprovalTrail { ShowActions = true };
    ///    trail.Steps.Add(new ApprovalStep { Text = "Leila Costa", State = ApprovalState.Pending });
    ///    trail.Approved += (sender, e) =>
    ///    {
    ///        // Check permissions and persist the decision before changing the display.
    ///        e.Step.State = ApprovalState.Approved;
    ///        e.Step.Date = DateTime.Now;
    ///    };
    ///    this.Controls.Add(trail);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true)]
    [DefaultProperty(nameof(Steps)), DefaultEvent(nameof(Approved))]
    [Description("Displays participants, decisions and comments in an approval workflow.")]
    [Category("Modern")]
    public partial class ApprovalTrail : Control
    {
        private static readonly object s_approvedEvent = new();
        private static readonly object s_rejectedEvent = new();
        private static readonly object s_stepClickEvent = new();
        private static readonly object s_commentClickEvent = new();

        #region Constructors

        /// <summary>
        /// Initializes an empty horizontal trail with comments and actions visible.
        /// </summary>
        public ApprovalTrail()
        {
            Steps = new ApprovalStepCollection();
            Steps.Changed += StepsChanged;
            InitializeView();
        }

        #endregion

        #region Events

        /// <summary>
        /// Occurs when approval is requested for the first Pending step. No state is changed automatically.
        /// </summary>
        [Category("Action"), Description("Raised when approval is requested; the application owns the decision.")]
        public event EventHandler<ApprovalEventArgs> Approved
        {
            add => Events.AddHandler(s_approvedEvent, value);
            remove => Events.RemoveHandler(s_approvedEvent, value);
        }

        /// <summary>
        /// Raises the Approved event.
        /// </summary>
        /// <param name="e">The interaction data.</param>
        protected virtual void OnApproved(ApprovalEventArgs e) => ((EventHandler<ApprovalEventArgs>)Events[s_approvedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when rejection is requested for the first Pending step. No state is changed automatically.
        /// </summary>
        [Category("Action"), Description("Raised when rejection is requested; the application owns the decision.")]
        public event EventHandler<ApprovalEventArgs> Rejected
        {
            add => Events.AddHandler(s_rejectedEvent, value);
            remove => Events.RemoveHandler(s_rejectedEvent, value);
        }

        /// <summary>
        /// Raises the Rejected event.
        /// </summary>
        /// <param name="e">The interaction data.</param>
        protected virtual void OnRejected(ApprovalEventArgs e) => ((EventHandler<ApprovalEventArgs>)Events[s_rejectedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when a participant is activated by mouse or keyboard.
        /// </summary>
        [Category("Action"), Description("Raised when a participant is activated.")]
        public event EventHandler<ApprovalEventArgs> StepClick
        {
            add => Events.AddHandler(s_stepClickEvent, value);
            remove => Events.RemoveHandler(s_stepClickEvent, value);
        }

        /// <summary>
        /// Raises the StepClick event.
        /// </summary>
        /// <param name="e">The interaction data.</param>
        protected virtual void OnStepClick(ApprovalEventArgs e) => ((EventHandler<ApprovalEventArgs>)Events[s_stepClickEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when a visible nonempty comment is activated by mouse or keyboard.
        /// </summary>
        [Category("Action"), Description("Raised when a visible comment is activated.")]
        public event EventHandler<ApprovalEventArgs> CommentClick
        {
            add => Events.AddHandler(s_commentClickEvent, value);
            remove => Events.RemoveHandler(s_commentClickEvent, value);
        }

        /// <summary>
        /// Raises the CommentClick event.
        /// </summary>
        /// <param name="e">The interaction data.</param>
        protected virtual void OnCommentClick(ApprovalEventArgs e) => ((EventHandler<ApprovalEventArgs>)Events[s_commentClickEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets the ordered steps. Collection and item changes update the client automatically.
        /// </summary>
        [Category("Data"), Description("The ordered approval steps."), MergableProperty(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        [Design.DesignerActionList]
        public ApprovalStepCollection Steps { get; }

        /// <summary>
        /// Gets or sets the direction of the participant chain.
        /// </summary>
        [DefaultValue(Orientation.Horizontal), Category("Appearance"), Description("The direction of the participant chain.")]
        public Orientation Orientation
        {
            get => orientation;
            set
            {
                if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(Orientation));
                if (orientation == value) return;
                orientation = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets whether actions for the first Pending step are visible.
        /// </summary>
        /// <remarks>
        /// When several steps are Pending, actions target only the first one. Hiding actions also rejects
        /// queued action requests. Visibility is not an authorization check; validate permissions in handlers.
        /// </remarks>
        [DefaultValue(true), Category("Appearance"), Description("Shows actions for the first Pending step.")]
        public bool ShowActions
        {
            get => showActions;
            set
            {
                if (showActions == value) return;
                showActions = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets whether nonempty participant comments are displayed.
        /// </summary>
        [DefaultValue(true), Category("Appearance"), Description("Shows nonempty participant comments.")]
        public bool ShowComments
        {
            get => showComments;
            set
            {
                if (showComments == value) return;
                showComments = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets the approve button caption.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    var control = new ApprovalTrail();
        ///    control.ApproveText = "Accept";
        ///    control.ApproveText = null; // Restore the built-in localized text.
        /// ]]>
        /// </code>
        /// </example>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides ApproveText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string ApproveText
        {
            get => approveText;
            set
            {
                if (approveText == value) return;
                approveText = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets the reject button caption.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides RejectText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string RejectText
        {
            get => rejectText;
            set
            {
                if (rejectText == value) return;
                rejectText = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets the caption for the approved approval state.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides ApprovedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string ApprovedText
        {
            get => stateApproved;
            set
            {
                if (stateApproved == value) return;
                stateApproved = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets the caption for the pending approval state.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides PendingText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string PendingText
        {
            get => statePending;
            set
            {
                if (statePending == value) return;
                statePending = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets the caption for the waiting approval state.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides WaitingText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string WaitingText
        {
            get => stateWaiting;
            set
            {
                if (stateWaiting == value) return;
                stateWaiting = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets the caption for the rejected approval state.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides RejectedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string RejectedText
        {
            get => stateRejected;
            set
            {
                if (stateRejected == value) return;
                stateRejected = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets the caption for the skipped approval state.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides SkippedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string SkippedText
        {
            get => stateSkipped;
            set
            {
                if (stateSkipped == value) return;
                stateSkipped = value;
                ViewChanged();
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Detaches collection observers without disposing application-owned portraits.
        /// </summary>
        /// <param name="disposing">Whether managed resources can be released.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Steps.Changed -= StepsChanged; Steps.Release(); }
            base.Dispose(disposing);
        }

        #endregion

        #region Implementation

        private string approveText;
        private string rejectText;
        private string stateApproved;
        private string statePending;
        private string stateWaiting;
        private string stateRejected;
        private string stateSkipped;

        private int revision;
        private Orientation orientation = Orientation.Horizontal;
        private bool showActions = true;
        private bool showComments = true;

        /// <summary>
        /// Gets the default size of the approval trail.
        /// </summary>
        protected override Size DefaultSize => new Size(600, 260);

        private bool ShouldSerializeSteps() => Steps.Count > 0;

        private void ViewChanged() { unchecked { revision++; } UpdateView(); }

        private void StepsChanged(object sender, EventArgs e) => ViewChanged();

        private string Localize(string key) => ControlText.Get("ApprovalTrailDefault" + key,
            key switch
            {
                "ApproveText" => ApproveText,
                "RejectText" => RejectText,
                "StateApproved" => ApprovedText,
                "StatePending" => PendingText,
                "StateWaiting" => WaitingText,
                "StateRejected" => RejectedText,
                "StateSkipped" => SkippedText,
                _ => null
            });

        // The web widget sends the step key with its events; the painted parts pass the step itself.
        private ApprovalEventArgs ReadStep(ApprovalStep step)
        {
            if (!Enabled || step == null) return null;
            int index = Steps.IndexOf(step);
            return index < 0 ? null : new ApprovalEventArgs(step, index);
        }

        private bool CanAct(ApprovalEventArgs args) => args != null && ShowActions &&
            ReferenceEquals(Steps.FirstOrDefault(s => s.State == ApprovalState.Pending), args.Step);

        private void ProcessApproved(ApprovalStep step)
        {
            var args = ReadStep(step);
            if (CanAct(args)) OnApproved(args);
        }

        private void ProcessRejected(ApprovalStep step)
        {
            var args = ReadStep(step);
            if (CanAct(args)) OnRejected(args);
        }

        private void ProcessStepClick(ApprovalStep step)
        {
            var args = ReadStep(step);
            if (args != null) OnStepClick(args);
        }

        private void ProcessCommentClick(ApprovalStep step)
        {
            var args = ReadStep(step);
            if (args != null && ShowComments && !string.IsNullOrWhiteSpace(args.Step.Comment)) OnCommentClick(args);
        }

        #endregion


    }
}
