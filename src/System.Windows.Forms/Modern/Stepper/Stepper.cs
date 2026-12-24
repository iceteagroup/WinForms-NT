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
    /// Displays a wizard header or process tracker with observable steps and validated navigation.
    /// </summary>
    /// <remarks>
    /// ActiveIndex overlays the active visual state without erasing stored Step.State values.
    /// Navigation through Next, Previous, or a step click raises Validating. Direct ActiveIndex assignment
    /// bypasses navigation validation and Linear restrictions, for application-controlled state restoration.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var stepper = new Stepper { Appearance = StepperAppearance.Numbers, AllowStepClick = true };
    ///    stepper.Steps.Add(new Step { Text = "Account", Description = "Company and contacts" });
    ///    stepper.Steps.Add(new Step { Text = "Review", Description = "Sign and submit" });
    ///    stepper.ActiveIndex = 0;
    ///    stepper.Validating += (sender, e) => e.Cancel = e.Step?.State == StepState.Error;
    ///    this.Controls.Add(stepper);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true)]
    [DefaultProperty(nameof(Steps)), DefaultEvent(nameof(ActiveIndexChanged))]
    [Description("Displays a wizard header or process tracker with validated navigation.")]
    [Category("Modern")]
    public partial class Stepper : Control
    {
        private static readonly object s_activeIndexChangedEvent = new();
        private static readonly object s_stepClickEvent = new();
        private static readonly object s_stepperValidatingEvent = new();

        #region Constructors

        /// <summary>
        /// Initializes an empty horizontal stepper with linear navigation.
        /// </summary>
        public Stepper()
        {
            Steps = new StepCollection();
            Steps.Changed += StepsChanged;
            InitializeView();
        }

        #endregion

        #region Events

        /// <summary>
        /// Occurs after the active index changes, including changes caused by collection edits.
        /// </summary>
        [Category("Property Changed"), Description("Occurs after the selected step index changes.")]
        public event EventHandler ActiveIndexChanged
        {
            add => Events.AddHandler(s_activeIndexChangedEvent, value);
            remove => Events.RemoveHandler(s_activeIndexChangedEvent, value);
        }

        /// <summary>
        /// Occurs before a clicked eligible step is selected.
        /// </summary>
        /// <remarks>
        /// Linear-blocked clicks do not raise this event. Changing the collection or ActiveIndex in a handler
        /// cancels the pending automatic navigation. Clicking the selected step raises StepClick only.
        /// </remarks>
        [Category("Action"), Description("Occurs when an eligible step header is activated.")]
        public event EventHandler<StepEventArgs> StepClick
        {
            add => Events.AddHandler(s_stepClickEvent, value);
            remove => Events.RemoveHandler(s_stepClickEvent, value);
        }

        /// <summary>
        /// Occurs before navigation and allows the proposed move to be canceled.
        /// </summary>
        /// <remarks>
        /// This typed navigation event hides Control.Validating. It is independent of focus validation;
        /// access the inherited focus-validation event through a Control reference when needed.
        /// Both forward and backward navigation validate; ActiveIndex assignment does not.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    stepper.Validating += (sender, e) =>
        ///    {
        ///        if (e.TargetIndex > e.Index && e.Step?.State == StepState.Error)
        ///            e.Cancel = true;
        ///    };
        /// ]]>
        /// </code>
        /// </example>
        [Category("Action"), Description("Occurs before navigation and allows the move to be canceled.")]
        public new event EventHandler<StepCancelEventArgs> Validating
        {
            add => Events.AddHandler(s_stepperValidatingEvent, value);
            remove => Events.RemoveHandler(s_stepperValidatingEvent, value);
        }

        /// <summary>
        /// Raises ActiveIndexChanged.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnActiveIndexChanged(EventArgs e) => ((EventHandler)Events[s_activeIndexChangedEvent])?.Invoke(this, e);

        /// <summary>
        /// Raises StepClick.
        /// </summary>
        /// <param name="e">Clicked step information.</param>
        protected virtual void OnStepClick(StepEventArgs e) => ((EventHandler<StepEventArgs>)Events[s_stepClickEvent])?.Invoke(this, e);

        /// <summary>
        /// Raises navigation Validating independently of inherited focus validation.
        /// </summary>
        /// <param name="e">The proposed move and cancellation flag.</param>
        protected virtual void OnValidating(StepCancelEventArgs e) => ((EventHandler<StepCancelEventArgs>)Events[s_stepperValidatingEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets the ordered steps. Item edits update the client automatically.
        /// </summary>
        [Category("Data"), Description("The ordered collection of steps."), MergableProperty(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        [Design.DesignerActionList]
        public StepCollection Steps { get; }

        /// <summary>
        /// Gets or sets the selected step index, or -1 for no selection.
        /// </summary>
        /// <remarks>
        /// Direct assignment bypasses Validating and Linear. The selected step is preserved by identity
        /// when steps are inserted or removed before it; removing the selection resets the index to -1.
        /// </remarks>
        [DefaultValue(-1), Category("Behavior"), Description("The selected step index, or -1 for no selection.")]
        public int ActiveIndex
        {
            get => activeIndex;
            set
            {
                if (value < -1 || value >= Steps.Count) throw new ArgumentOutOfRangeException(nameof(value));
                if (activeIndex == value) return;
                activeIndex = value;
                activeStep = value < 0 ? null : Steps[value];
                ViewChanged();
                OnActiveIndexChanged(EventArgs.Empty);
            }
        }

        /// <summary>
        /// Gets or sets the arrangement of steps.
        /// </summary>
        [DefaultValue(Orientation.Horizontal), Category("Appearance"), Description("The horizontal or vertical arrangement of steps.")]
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
        /// Gets or sets the marker presentation. AppearanceKey still selects the theme appearance.
        /// </summary>
        [DefaultValue(StepperAppearance.Numbers), Category("Appearance"), Description("The marker presentation: dots, numbers, or bars.")]
        public StepperAppearance Appearance
        {
            get => appearance;
            set
            {
                if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(StepperAppearance));
                if (appearance == value) return;
                appearance = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets whether step headers can be activated with pointer or keyboard.
        /// </summary>
        [DefaultValue(false), Category("Behavior"), Description("Whether step headers support pointer and keyboard activation.")]
        public bool AllowStepClick
        {
            get => allowStepClick;
            set
            {
                if (allowStepClick == value) return;
                allowStepClick = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets or sets whether forward navigation must visit incomplete required steps in order.
        /// </summary>
        [DefaultValue(true), Category("Behavior"), Description("Whether forward navigation must visit incomplete required steps in order.")]
        public bool Linear
        {
            get => linear;
            set
            {
                if (linear == value) return;
                linear = value;
                ViewChanged();
            }
        }

        /// <summary>
        /// Gets the default stepper size.
        /// </summary>
        protected override Size DefaultSize => new Size(520, 90);

        /// <summary>
        /// Gets or sets the localized override for the "optional" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “optional”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string OptionalText
        {
            get => optionalText;
            set
            {
                if (optionalText == value) return;
                optionalText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "pending" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “pending”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string PendingText
        {
            get => pendingText;
            set
            {
                if (pendingText == value) return;
                pendingText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "active" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “active”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string ActiveText
        {
            get => activeText;
            set
            {
                if (activeText == value) return;
                activeText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Completed" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Completed”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string CompletedText
        {
            get => completedText;
            set
            {
                if (completedText == value) return;
                completedText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "error" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “error”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string ErrorText
        {
            get => errorText;
            set
            {
                if (errorText == value) return;
                errorText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "skipped" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “skipped”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string SkippedText
        {
            get => skippedText;
            set
            {
                if (skippedText == value) return;
                skippedText = value;
                UpdateView();
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Validates and selects the next step, starting at zero when nothing is selected.
        /// </summary>
        /// <returns>True when selection changed; false at the end, when disabled, or when validation canceled.</returns>
        /// <remarks>
        /// A successfully departed Pending or Active step becomes Completed. Error and Skipped states
        /// are retained. The last step is not completed automatically because there is no next step.
        /// </remarks>
        public bool Next() => Navigate(ActiveIndex + 1, true);

        /// <summary>
        /// Validates and selects the previous step without changing completion states.
        /// </summary>
        /// <returns>True when selection changed; false at the beginning or when validation canceled.</returns>
        public bool Previous() => Navigate(ActiveIndex - 1, false);

        /// <summary>
        /// Releases collection observers.
        /// </summary>
        /// <param name="disposing">True when managed resources may be released.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Steps.Changed -= StepsChanged; Steps.Release(); }
            base.Dispose(disposing);
        }

        #endregion

        #region Implementation

        private string optionalText;
        private string pendingText;
        private string activeText;
        private string completedText;
        private string errorText;
        private string skippedText;

        private int activeIndex = -1;
        private Step activeStep;
        private int revision;
        private bool navigating;
        private Orientation orientation = Orientation.Horizontal;
        private StepperAppearance appearance = StepperAppearance.Numbers;
        private bool allowStepClick = false;
        private bool linear = true;
        private bool ShouldSerializeSteps() => Steps.Count > 0;
        private void ViewChanged() { unchecked { revision++; } UpdateView(); }
        private void StepsChanged(object sender, EventArgs e)
        {
            int next = activeStep == null ? -1 : Steps.IndexOf(activeStep);
            bool changed = next != activeIndex;
            activeIndex = next;
            if (next < 0) activeStep = null;
            ViewChanged();
            if (changed) OnActiveIndexChanged(EventArgs.Empty);
        }
        private bool CanNavigate(int target)
        {
            if (target < 0 || target >= Steps.Count) return false;
            if (!Linear || target <= ActiveIndex + 1) return true;
            for (int i = Math.Max(0, ActiveIndex + 1); i < target; i++)
                if (!Steps[i].Optional && Steps[i].State != StepState.Completed && Steps[i].State != StepState.Skipped) return false;
            return true;
        }
        private bool Navigate(int target, bool complete)
        {
            if (!Enabled || navigating || target == ActiveIndex || !CanNavigate(target)) return false;
            int version = revision;
            var departing = activeStep;
            var destination = Steps[target];
            var args = new StepCancelEventArgs(departing, ActiveIndex, target);
            navigating = true;
            try
            {
                OnValidating(args);
                // A handler may intentionally change selection or collection; never overwrite that change.
                if (args.Cancel || revision != version || !Enabled || Steps.IndexOf(destination) != target) return false;
                if (complete && departing != null && (departing.State == StepState.Pending || departing.State == StepState.Active))
                {
                    int expectedRevision = unchecked(revision + 1);
                    departing.State = StepState.Completed;
                    // The state setter raises external PropertyChanged handlers as well as our observer.
                    if (revision != expectedRevision || !Enabled || !ReferenceEquals(activeStep, departing) ||
                        Steps.IndexOf(destination) != target) return false;
                }
                ActiveIndex = target;
                return true;
            }
            finally { navigating = false; }
        }
        // The web widget sends "stepClick" with the step key; here the painted header calls this directly.
        private void ProcessStepClick(int index)
        {
            int version = revision;
            if (!Enabled || !AllowStepClick || !CanNavigate(index)) return;
            OnStepClick(new StepEventArgs(Steps[index], index));
            if (revision == version) Navigate(index, index > ActiveIndex);
        }

        #endregion


    }
}
