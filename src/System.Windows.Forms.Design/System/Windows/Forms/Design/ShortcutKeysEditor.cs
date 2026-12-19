// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Design;
using System.Globalization;

namespace System.Windows.Forms.Design;

/// <summary>
///  Edits a key with its modifiers (<see cref="Keys"/>, as <see cref="ToolStripMenuItem.ShortcutKeys"/>) in a
///  drop-down laid out as Classic's: a check box per modifier, the list of keys, and Reset. Enter or a click
///  outside accepts; Escape cancels. The editor belongs to the <see cref="Keys"/> type, so it edits every
///  property of that type: a property of a <see cref="ToolStripMenuItem"/> is a menu shortcut, where a combination
///  that is none (a letter alone, Shift and a letter, Enter: <see cref="ToolStripManager.IsValidShortcut"/>) is
///  shown with what it lacks and is not returned, so that the value stays; any other property (the key of a
///  control of the application) takes every key, with or without modifiers. WinForms-NT: written for this assembly.
/// </summary>
public class ShortcutKeysEditor : UITypeEditor
{
    public override UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.DropDown;

    public override object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: false).GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => NTEditValue(context, provider, value, nonBlocking: true);

    private static async Task<object?> NTEditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value, bool nonBlocking)
    {
        if (NTEditorUI.Service(provider) is not { } service || value is not Keys keys)
        {
            return value;
        }

        using ShortcutDropDown ui = new(keys, service, NTIsMenuShortcut(context));
        await NTEditorAsync.DropDown(service, ui, nonBlocking).ConfigureAwait(true);
        return ui.Canceled || !ui.IsValid || ui.Value == keys ? value : ui.Value;
    }

    /// <summary>
    ///  Whether the property edited is the shortcut of a menu item (of one, or of each of several selected), which
    ///  must be a combination the menu accepts; a <see cref="Keys"/> property of anything else is a plain key.
    /// </summary>
    internal static bool NTIsMenuShortcut(ITypeDescriptorContext? context) => context?.Instance switch
    {
        ToolStripMenuItem => true,
        object[] { Length: > 0 } items => items.All(item => item is ToolStripMenuItem),
        _ => false,
    };

    /// <summary>
    ///  The drop-down, laid out as Classic's: "Modifiers:" over the three check boxes in a row, "Key:" over the list
    ///  of keys (a drop-down list) with Reset beside it, on the color of a control. For a menu shortcut a line below
    ///  says what an invalid combination lacks.
    /// </summary>
    internal sealed class ShortcutDropDown : NTEditorDropDown
    {
        // Classic's measures: 4 around, the rows of the labels 20 high, the row of the check boxes 24; the check
        // boxes and the list are indented by 12.
        private const int Pad = 4;
        private const int Indent = 12;
        private const int LabelRow = 20;
        private const int CheckRow = 24;
        private const int Space = 6;

        // One per drop-down: a converter keeps the names of the keys in the language it first used.
        private readonly KeysConverter _converter = new();
        private readonly CheckBox _control;
        private readonly CheckBox _shift;
        private readonly CheckBox _alt;
        private readonly ComboBox _keys;
        private readonly Label? _hint;
        private readonly string _lacks;
        private readonly List<Keys> _codes = [];
        private readonly bool _menuShortcut;

        // Enter was pressed in the open list of keys: once the list has taken the key, the drop-down accepts.
        private bool _acceptWhenClosed;

        /// <param name="value">The combination to start with.</param>
        /// <param name="service">The service whose drop-down this is.</param>
        /// <param name="menuShortcut">The value is a menu shortcut: only what a menu item accepts is valid.</param>
        public ShortcutDropDown(Keys value, IWindowsFormsEditorService? service, bool menuShortcut = false)
            : base(service)
        {
            _menuShortcut = menuShortcut;
            BackColor = SystemColors.Control;
            ForeColor = SystemColors.ControlText;

            // The modifiers in a row, each as wide as its name in the language shown ("Umschalttaste"); the
            // drop-down is as wide as they need...
            int next = Pad + Indent;
            int checksTop = Pad + LabelRow;
            _control = Modifier("Control", SR.toStringControl);
            _shift = Modifier("Shift", SR.toStringShift);
            _alt = Modifier("Alt", SR.toStringAlt);

            // ...and as the list with Reset, and as the line that says what an invalid combination lacks.
            _lacks = string.Format(CultureInfo.CurrentCulture, SR.NTShortcutKeysEditor_Invalid, SR.toStringControl, SR.toStringAlt);
            int resetWidth = NTEditorUI.ButtonWidthFor(SR.NTShortcutKeysEditor_Reset, 41);
            int width = Math.Max(Math.Max(189, next - Space + Pad), Pad + Indent + 100 + Space + resetWidth + Pad);
            if (menuShortcut)
            {
                width = Math.Max(width, TextRenderer.MeasureText(_lacks, Font).Width + 2 * Pad + 16);
            }

            int keyTop = checksTop + CheckRow;
            int listTop = keyTop + LabelRow + 4;
            Size = new Size(width, listTop + NTEditorUI.FieldHeight + 3 + Pad + (menuShortcut ? LabelRow : 0));
            Label modifiers = NTEditorUI.Label(SR.NTShortcutKeysEditor_Modifiers, Pad, Pad, width - 2 * Pad);
            Label key = NTEditorUI.Label(SR.NTShortcutKeysEditor_Key, Pad, keyTop, width - 2 * Pad);
            _keys = new ComboBox
            {
                Name = "keys",
                DropDownStyle = ComboBoxStyle.DropDownList,
                Bounds = new Rectangle(Pad + Indent, listTop, width - 2 * Pad - Indent - Space - resetWidth, NTEditorUI.FieldHeight),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                MaxDropDownItems = 12,
            };
            Button reset = NTEditorUI.Button(
                "reset",
                SR.NTShortcutKeysEditor_Reset,
                new Rectangle(width - Pad - resetWidth, listTop, resetWidth, NTEditorUI.FieldHeight),
                () => Value = Keys.None);
            reset.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            // The label of the keys is followed by the list in the tab order: its access key goes there.
            Controls.AddRange([modifiers, _control, _shift, _alt, key, _keys, reset]);
            if (menuShortcut)
            {
                // What an invalid combination lacks, under the list; empty while the shortcut is valid.
                _hint = new Label
                {
                    Name = "hint",
                    Bounds = new Rectangle(Pad, listTop + NTEditorUI.FieldHeight + 3, width - 2 * Pad, LabelRow),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true,
                    UseMnemonic = false,
                    ForeColor = SystemColors.GrayText,
                };
                Controls.Add(_hint);
            }

            foreach (Keys code in KeyCodes())
            {
                AddKey(code);
            }

            Value = value;
            _keys.SelectedIndexChanged += (_, _) => ShowShortcut();
            _keys.DropDownClosed += (_, _) =>
            {
                if (_acceptWhenClosed)
                {
                    _acceptWhenClosed = false;
                    Accept();
                }
            };

            // The focus starts in the list of keys: typing a letter selects its key.
            ActiveControl = _keys;

            CheckBox Modifier(string name, string text)
            {
                int boxWidth = TextRenderer.MeasureText(text, Font).Width + 24;
                CheckBox box = new() { Name = name, Text = text, UseMnemonic = false, Bounds = new Rectangle(next, checksTop, boxWidth, CheckRow) };
                next += boxWidth + Space;
                box.CheckedChanged += (_, _) => ShowShortcut();
                return box;
            }
        }

        /// <summary>What the line under the list says: what an invalid menu shortcut lacks, or nothing.</summary>
        internal string Hint => _hint?.Text ?? "";

        /// <summary>The combination chosen: <see cref="Keys.None"/> without a key, whatever the modifiers.</summary>
        public Keys Value
        {
            get
            {
                Keys code = _keys.SelectedIndex >= 0 ? _codes[_keys.SelectedIndex] : Keys.None;
                if (code == Keys.None)
                {
                    return Keys.None;
                }

                return code
                    | (_control.Checked ? Keys.Control : Keys.None)
                    | (_shift.Checked ? Keys.Shift : Keys.None)
                    | (_alt.Checked ? Keys.Alt : Keys.None);
            }
            internal set
            {
                Keys code = value & Keys.KeyCode;
                if (!_codes.Contains(code))
                {
                    // A key the list does not offer (set in code): kept, so that it is not lost on accept.
                    AddKey(code);
                }

                _control.Checked = (value & Keys.Control) != 0;
                _shift.Checked = (value & Keys.Shift) != 0;
                _alt.Checked = (value & Keys.Alt) != 0;
                _keys.SelectedIndex = _codes.IndexOf(code);
                ShowShortcut();
            }
        }

        /// <summary>
        ///  Whether the editor returns <see cref="Value"/>: always for a plain key; for a menu shortcut when it is
        ///  none or a combination a menu item accepts (the editor returns the value it was given otherwise).
        /// </summary>
        public bool IsValid => !_menuShortcut || Value == Keys.None || ToolStripManager.IsValidShortcut(Value);

        /// <summary>The keys offered: none, the letters, the digits, the function keys and the editing and navigation keys.</summary>
        internal static IEnumerable<Keys> KeyCodes()
        {
            yield return Keys.None;
            for (Keys key = Keys.A; key <= Keys.Z; key++)
            {
                yield return key;
            }

            for (Keys key = Keys.D0; key <= Keys.D9; key++)
            {
                yield return key;
            }

            for (Keys key = Keys.F1; key <= Keys.F24; key++)
            {
                yield return key;
            }

            Keys[] others =
            [
                Keys.Insert, Keys.Delete, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown,
                Keys.Left, Keys.Right, Keys.Up, Keys.Down,
                Keys.Enter, Keys.Space, Keys.Tab, Keys.Back, Keys.Escape,
                Keys.Oemplus, Keys.OemMinus, Keys.Oemcomma, Keys.OemPeriod,
            ];
            foreach (Keys key in others)
            {
                yield return key;
            }
        }

        private void AddKey(Keys code)
        {
            _codes.Add(code);
            _keys.Items.Add(code == Keys.None ? SR.toStringNone : _converter.ConvertToString(code) ?? code.ToString());
        }

        private void ShowShortcut()
        {
            if (_hint is not null)
            {
                _hint.Text = IsValid ? "" : _lacks;
            }
        }

        /// <summary>
        ///  Escape while the list of keys is open closes the list alone (its selection goes back), not the drop-down
        ///  with it. The list takes Escape as an input key, so it is caught here, before the list sees it. Enter while
        ///  the list is open picks the key there and then accepts, as Enter does with the list closed.
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && _keys.DroppedDown)
            {
                _keys.DroppedDown = false;
                return true;
            }

            if (keyData == Keys.Enter && _keys.DroppedDown)
            {
                _acceptWhenClosed = true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
