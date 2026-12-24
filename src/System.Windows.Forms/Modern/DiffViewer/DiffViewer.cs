// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace System.Windows.Forms
{

    /// <summary>
    /// Compares named fields of two records and displays their old and new values.
    /// </summary>
    /// <remarks>
    /// Supports string-keyed IDictionary records, generic string/object dictionaries and readable
    /// component-model properties. Names use ordinal, case-sensitive matching. Empty Fields discovers
    /// the sorted union of both records' browsable properties or keys; explicit Fields preserves order.
    /// Equality uses object.Equals without coercion or recursive comparison. Missing differs from null.
    /// Objects are application-owned and are not observed; call RefreshComparison after in-place edits.
    /// Property getter or format errors propagate to the caller. Only formatted text is sent to the browser.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var viewer = new DiffViewer {
    ///        OldValue = new { Stage = "Proposal", Amount = 212000m },
    ///        NewValue = new { Stage = "Negotiation", Amount = 248000m },
    ///        AllowRevert = true
    ///    };
    ///    viewer.Fields.Add(new DiffField { Name = "Amount", Format = "{0:C0}" });
    ///    viewer.RevertClick += (sender, e) => Console.WriteLine(e.Field.Name);
    ///    this.Controls.Add(viewer);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true)]
    [DefaultProperty(nameof(Fields)), DefaultEvent(nameof(FieldClick))]
    [Description("Compares fields of two record versions.")]
    [Category("Modern")]
    public partial class DiffViewer : Control
    {
        private static readonly object s_fieldClickEvent = new();
        private static readonly object s_revertClickEvent = new();

        #region Constructors

        /// <summary>
        /// Creates a comparison with automatic fields and unchanged rows visible.
        /// </summary>
        public DiffViewer()
        {
            Fields.Changed += FieldsChanged;
            InitializeView();
        }

        #endregion

        #region Events

        /// <summary>
        /// Occurs when a displayed field is activated by mouse or keyboard.
        /// </summary>
        [Category("Action"), Description("Occurs when a displayed field is activated.")]
        public event EventHandler<DiffFieldEventArgs> FieldClick
        {
            add => Events.AddHandler(s_fieldClickEvent, value);
            remove => Events.RemoveHandler(s_fieldClickEvent, value);
        }

        /// <summary>
        /// Raises FieldClick.
        /// </summary>
        /// <param name="e">The rendered field comparison.</param>
        protected virtual void OnFieldClick(DiffFieldEventArgs e) =>
            ((EventHandler<DiffFieldEventArgs>)Events[s_fieldClickEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when a changed field requests a revert; neither record is modified.
        /// </summary>
        [Category("Action"), Description("Requests a field revert without modifying either record.")]
        public event EventHandler<DiffFieldEventArgs> RevertClick
        {
            add => Events.AddHandler(s_revertClickEvent, value);
            remove => Events.RemoveHandler(s_revertClickEvent, value);
        }

        /// <summary>
        /// Raises RevertClick.
        /// </summary>
        /// <param name="e">The rendered field comparison.</param>
        protected virtual void OnRevertClick(DiffFieldEventArgs e) =>
            ((EventHandler<DiffFieldEventArgs>)Events[s_revertClickEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets or sets the old application-owned record. Null has no fields.
        /// </summary>
        [DefaultValue(null), Bindable(true), Category("Data"), Description("The old record.")]
        public object OldValue
        {
            get => oldValue;
            set
            {
                if (ReferenceEquals(oldValue, value)) return;
                oldValue = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the new application-owned record. Null has no fields.
        /// </summary>
        [DefaultValue(null), Bindable(true), Category("Data"), Description("The new record.")]
        public object NewValue
        {
            get => newValue;
            set
            {
                if (ReferenceEquals(newValue, value)) return;
                newValue = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets whether unchanged fields are visible. The footer can toggle this property.
        /// </summary>
        [DefaultValue(true), Bindable(true), Category("Appearance"), Description("Whether unchanged fields are visible.")]
        public bool ShowUnchanged
        {
            get => showUnchanged;
            set
            {
                if (showUnchanged == value) return;
                showUnchanged = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets whether changed fields offer a revert request button.
        /// </summary>
        [DefaultValue(false), Bindable(true), Category("Behavior"), Description("Whether changed fields offer revert requests.")]
        public bool AllowRevert
        {
            get => allowRevert;
            set
            {
                if (allowRevert == value) return;
                allowRevert = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the plain-text footer caption, for example the editor and timestamp.
        /// </summary>
        [DefaultValue(""), Bindable(true), Category("Appearance"), Description("The plain-text audit caption in the footer.")]
        public string Caption
        {
            get => caption;
            set
            {
                value ??= "";
                if (caption == value) return;
                caption = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets the ordered field descriptors. Empty enables automatic discovery.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        [Category("Data"), Description("Ordered fields; empty discovers fields automatically.")]
        [Design.DesignerActionList]
        public DiffFieldCollection Fields { get; } = new DiffFieldCollection();

        /// <summary>
        /// Gets or sets the value layout. The default is SideBySide.
        /// </summary>
        [DefaultValue(DiffViewerMode.SideBySide)]
        [Category("Appearance"), Description("The arrangement of old and new values.")]
        public DiffViewerMode Mode
        {
            get => mode;
            set
            {
                if (!value.IsDefined()) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DiffViewerMode));
                if (mode == value) return;
                mode = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets exact field names excluded from both automatic and explicit fields.
        /// </summary>
        /// <remarks>
        /// The array is copied on assignment and retrieval. Null resets to an empty array.
        /// </remarks>
        [Category("Data"), Description("Exact field names excluded from comparison.")]
        public string[] IgnoreFields
        {
            get => (string[])ignoreFields.Clone();
            set { ignoreFields = value?.Where(x => x != null).Distinct(StringComparer.Ordinal).ToArray() ?? Array.Empty<string>(); RefreshComparison(); }
        }

        /// <summary>
        /// Gets or sets the text displayed for an absent field.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides MissingText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string MissingText
        {
            get => missingText;
            set
            {
                if (missingText == value) return;
                missingText = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the text displayed for a null field value.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides NullText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string NullText
        {
            get => nullText;
            set
            {
                if (nullText == value) return;
                nullText = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the revert button tooltip.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides RevertText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string RevertText
        {
            get => revertText;
            set
            {
                if (revertText == value) return;
                revertText = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the caption for an unchanged field.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides UnchangedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string UnchangedText
        {
            get => unchangedText;
            set
            {
                if (unchangedText == value) return;
                unchangedText = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the composite format for the changed-field count.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// The composite format placeholder <c>{0}</c> is the number of changed, nonignored fields.
        /// Formatting uses <see cref="CultureInfo.CurrentCulture" />; translation selection uses
        /// <see cref="CultureInfo.CurrentUICulture" />. Literal braces must be escaped as <c>{{</c> and <c>}}</c>.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    var control = new DiffViewer();
        ///    control.ChangesText = "{0} modified fields";
        ///    control.ChangesText = null; // Restore the built-in localized text.
        /// ]]>
        /// </code>
        /// </example>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides ChangesText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string ChangesText
        {
            get => changesText;
            set
            {
                if (changesText == value) return;
                changesText = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the composite format for the show-unchanged button caption.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// The composite format placeholder <c>{0}</c> is the number of unchanged, nonignored fields.
        /// Formatting uses <see cref="CultureInfo.CurrentCulture" />. Literal braces must be escaped as <c>{{</c> and <c>}}</c>.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides ShowText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string ShowText
        {
            get => showText;
            set
            {
                if (showText == value) return;
                showText = value;
                RefreshComparison();
            }
        }

        /// <summary>
        /// Gets or sets the composite format for the hide-unchanged button caption.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// The composite format placeholder <c>{0}</c> is the number of unchanged, nonignored fields.
        /// Formatting uses <see cref="CultureInfo.CurrentCulture" />. Literal braces must be escaped as <c>{{</c> and <c>}}</c>.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides HideText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string HideText
        {
            get => hideText;
            set
            {
                if (hideText == value) return;
                hideText = value;
                RefreshComparison();
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Invalidates the rendered comparison after in-place changes to either record.
        /// </summary>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    newRecord["Stage"] = "Approved";
        ///    viewer.RefreshComparison();
        /// ]]>
        /// </code>
        /// </example>
        public void RefreshComparison()
        {
            unchecked { revision++; }
            snapshot = Array.Empty<DiffFieldEventArgs>();
            UpdateView();
        }

        /// <summary>
        /// Releases field observers without disposing either application-owned record.
        /// </summary>
        /// <param name="disposing">Whether managed resources can be released.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Fields.Changed -= FieldsChanged; Fields.Release(); }
            base.Dispose(disposing);
        }

        #endregion

        #region Implementation

        private string missingText;
        private string nullText;
        private string revertText;
        private string unchangedText;
        private string changesText;
        private string showText;
        private string hideText;

        private object oldValue;
        private object newValue;
        private bool showUnchanged = true;
        private bool allowRevert;
        private string caption = "";
        private DiffViewerMode mode;
        private string[] ignoreFields = Array.Empty<string>();
        private int revision;
        private DiffFieldEventArgs[] snapshot = Array.Empty<DiffFieldEventArgs>();

        /// <summary>
        /// Gets the initial comparison surface size.
        /// </summary>
        protected override Size DefaultSize => new Size(560, 300);

        private bool ShouldSerializeFields() => Fields.Count > 0;

        private bool ShouldSerializeIgnoreFields() => ignoreFields.Length > 0;

        private void ResetIgnoreFields() => IgnoreFields = null;

        private void FieldsChanged(object sender, EventArgs e) => RefreshComparison();

        private string Localize(string key) => ControlText.Get("DiffViewerDefault" + key,
            key switch
            {
                "MissingText" => MissingText,
                "NullText" => NullText,
                "RevertText" => RevertText,
                "UnchangedText" => UnchangedText,
                "ChangesText" => ChangesText,
                "ShowText" => ShowText,
                "HideText" => HideText,
                _ => null
            });

        private static IEnumerable<string> Names(object record)
        {
            if (record == null) return Array.Empty<string>();
            if (record is IDictionary dictionary) return dictionary.Keys.Cast<object>().OfType<string>();
            if (record is IDictionary<string, object> generic) return generic.Keys;
            return TypeDescriptor.GetProperties(record).Cast<PropertyDescriptor>().Where(p => p.IsBrowsable &&
                !(record.GetType().GetProperty(p.Name)?.GetIndexParameters().Length > 0)).Select(p => p.Name);
        }

        private static bool Read(object record, string name, out object value)
        {
            value = null;
            if (record == null) return false;
            if (record is IDictionary dictionary)
            {
                foreach (var key in dictionary.Keys)
                    if (key is string text && string.Equals(text, name, StringComparison.Ordinal)) { value = dictionary[key]; return true; }
                return false;
            }
            if (record is IDictionary<string, object> generic)
            {
                foreach (var pair in generic)
                    if (string.Equals(pair.Key, name, StringComparison.Ordinal)) { value = pair.Value; return true; }
                return false;
            }
            var property = TypeDescriptor.GetProperties(record).Find(name, false);
            if (property == null || record.GetType().GetProperty(name)?.GetIndexParameters().Length > 0) return false;
            value = property.GetValue(record);
            return true;
        }

        private DiffFieldEventArgs[] BuildComparison()
        {
            IEnumerable<DiffField> fields = Fields.Count > 0 ? Fields : Names(OldValue).Concat(Names(NewValue))
                .Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).Select(n => new DiffField { Name = n });
            return fields.Where(f => !string.IsNullOrEmpty(f.Name) && !ignoreFields.Contains(f.Name, StringComparer.Ordinal))
                .Select(f => {
                    bool hasOld = Read(OldValue, f.Name, out object old);
                    bool hasNew = Read(NewValue, f.Name, out object current);
                    return new DiffFieldEventArgs(f, old, current, hasOld, hasNew);
                }).ToArray();
        }

        private string FormatValue(object value, bool present, string format)
        {
            if (!present) return Localize("MissingText");
            if (value == null) return Localize("NullText");
            return string.IsNullOrEmpty(format) ? Convert.ToString(value, CultureInfo.CurrentCulture) :
                string.Format(CultureInfo.CurrentCulture, format, value);
        }

        // The web widget sends the row index with its events; the painted rows pass it directly.
        private DiffFieldEventArgs ReadField(int index)
        {
            if (!Enabled || index < 0 || index >= snapshot.Length) return null;
            var field = snapshot[index];
            return ShowUnchanged || field.IsChanged ? field : null;
        }

        private void ProcessFieldClick(int index)
        {
            var field = ReadField(index);
            if (field != null) OnFieldClick(field);
        }

        private void ProcessRevertClick(int index)
        {
            var field = ReadField(index);
            if (field != null && field.IsChanged && AllowRevert && field.Field.AllowRevert) OnRevertClick(field);
        }

        private void ProcessToggleUnchanged()
        {
            if (!Enabled) return;
            ShowUnchanged = !ShowUnchanged;
        }

        #endregion


    }
}
