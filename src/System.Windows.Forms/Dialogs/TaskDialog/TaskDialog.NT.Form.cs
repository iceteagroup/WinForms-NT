// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;

namespace System.Windows.Forms;

/// <summary>
///  The managed task dialog window: the content area (icon, heading, text, expanded information, radio buttons,
///  progress bar, command links), the button band (expander, verification check box, buttons) and the footnote,
///  laid out like the comctl32 v6 task dialog of Windows 10/11.
/// </summary>
internal sealed partial class NTTaskDialogForm : Form
{
    private const int CommandLinkStartId = 100;

    private static (TaskDialogResult Result, string Text)[] StandardOrder =>
    [
        (TaskDialogResult.OK, MessageBox.NTTextOK),
        (TaskDialogResult.Yes, MessageBox.NTTextYes),
        (TaskDialogResult.No, MessageBox.NTTextNo),
        (TaskDialogResult.Abort, MessageBox.NTTextAbort),
        (TaskDialogResult.Retry, MessageBox.NTTextRetry),
        (TaskDialogResult.Ignore, MessageBox.NTTextIgnore),
        (TaskDialogResult.TryAgain, MessageBox.NTTextTryAgain),
        (TaskDialogResult.Continue, MessageBox.NTTextContinue),
        (TaskDialogResult.Cancel, MessageBox.NTTextCancel),
        (TaskDialogResult.Close, SR.NTMessageBox_Close),
        (TaskDialogResult.Help, MessageBox.NTTextHelp),
    ];

    private readonly TaskDialog _dialog;
    private readonly Control? _owner;
    private readonly TaskDialogStartupLocation _startupLocation;
    private readonly NTTaskDialogCard _card;
    private TaskDialogPage? _page;
    private bool _closing;
    private bool _positioned;
    private bool _compact;
    private bool _expanded;
    private bool _building;

    // Parts of the bound page.
    private Label? _heading;
    private Label? _text;
    private Label? _expandedText;
    private Label? _footnote;
    private Bitmap? _mainIcon;
    private Bitmap? _footnoteIcon;
    private Color? _iconBar;
    private readonly List<(int Id, Button Button)> _buttons = [];
    private readonly List<(int Id, RadioButton Radio)> _radios = [];
    private ProgressBar? _progress;
    private CheckBox? _verification;
    private NTTaskDialogExpanderButton? _expander;

    internal NTTaskDialogForm(TaskDialog dialog, Control? owner, TaskDialogStartupLocation startupLocation)
    {
        _dialog = dialog;
        _owner = owner;
        _startupLocation = startupLocation;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = owner is null;
        StartPosition = FormStartPosition.Manual;
        _card = new NTTaskDialogCard(this) { Location = Point.Empty };
        Controls.Add(_card);
    }

    // Test accessors.
    internal IReadOnlyList<Button> NTButtons => [.. _buttons.Select(b => b.Button)];

    internal IReadOnlyList<RadioButton> NTRadioButtons => [.. _radios.Select(r => r.Radio)];

    internal CheckBox? NTVerification => _verification;

    internal Button? NTExpanderButton => _expander;

    internal Label? NTExpandedText => _expandedText;

    internal ProgressBar? NTProgressBar => _progress;

    internal Label? NTHeading => _heading;

    internal Label? NTTextLabel => _text;

    internal Label? NTFootnote => _footnote;

    internal Button? NTGetButton(int id) => _buttons.FirstOrDefault(b => b.Id == id).Button;

    private int L(int value) => LogicalToDeviceUnits(value);

    private static bool IsWindowsTheme => NTTheme.Current.Name.StartsWith("windows11", StringComparison.OrdinalIgnoreCase);

    /// <summary>The color of the main instruction (heading).</summary>
    private static Color HeadingColor
        => IsWindowsTheme
            ? NTTheme.IsDark ? Color.FromArgb(0x99, 0xCC, 0xFF) : Color.FromArgb(0x00, 0x33, 0x99)
            : NTDialogs.ContentText;

    // -------------------------------------------------------------------------------------------------------------
    // Building the page
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Creates the controls of <paramref name="page"/> (on show and on navigation).</summary>
    internal void Build(TaskDialogPage page)
    {
        _building = true;
        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        _card.SuspendLayout();
        try
        {
            _page = page;
            ClearPage();
            Text = TaskDialog.GetCaption(page.Caption);
            RightToLeft = page.RightToLeftLayout ? RightToLeft.Yes : RightToLeft.No;
            MinimizeBox = page.AllowMinimize;

            // Content.
            _mainIcon = page.Icon?.NTGetImage(L(32));
            _iconBar = TaskDialog.NTGetIconBarColor(page.Icon);
            if (!TaskDialogPage.IsNativeStringNullOrEmpty(page.Heading))
            {
                bool bold = !IsWindowsTheme;
                _heading = CreateLabel(page.Heading, new Font(Font.FontFamily, bold ? 11f : 12f, bold ? FontStyle.Bold : FontStyle.Regular), links: false);
                _heading.ForeColor = _iconBar is not null ? Color.White : HeadingColor;
            }

            if (!TaskDialogPage.IsNativeStringNullOrEmpty(page.Text))
            {
                _text = CreateLabel(page.Text, null, page.EnableLinks);
            }

            TaskDialogExpander? expander = page.Expander;
            if (expander?.IsCreated == true)
            {
                _expanded = expander.Expanded;
                _expandedText = CreateLabel(expander.Text, null, page.EnableLinks);
                _expander = new NTTaskDialogExpanderButton
                {
                    CollapsedText = string.IsNullOrEmpty(expander.CollapsedButtonText) ? SR.NTTaskDialog_SeeDetails : expander.CollapsedButtonText,
                    ExpandedText = string.IsNullOrEmpty(expander.ExpandedButtonText) ? SR.NTTaskDialog_HideDetails : expander.ExpandedButtonText,
                    Expanded = _expanded,
                };
                _expander.Click += (s, e) => ToggleExpanded();
                _card.Controls.Add(_expander);
            }

            int radioId = 1;
            foreach (TaskDialogRadioButton radioButton in page.RadioButtons)
            {
                int id = radioId++;
                if (!radioButton.IsCreated)
                {
                    continue;
                }

                RadioButton radio = new()
                {
                    Text = radioButton.Text,
                    Checked = radioButton.Checked,
                    AutoCheck = true,
                    UseMnemonic = true,
                    BackColor = Color.Transparent,
                };
                radio.CheckedChanged += (s, e) =>
                {
                    if (radio.Checked && !_building)
                    {
                        _dialog.OnRadioButtonClicked(id);
                    }
                };
                _radios.Add((id, radio));
                _card.Controls.Add(radio);
            }

            if (page.ProgressBar?.IsCreated == true)
            {
                _progress = new ProgressBar { Minimum = 0, Maximum = 100 };
                TaskDialogProgressBar bar = page.ProgressBar;
                if (bar.State is TaskDialogProgressBarState.Marquee or TaskDialogProgressBarState.MarqueePaused)
                {
                    _progress.Style = ProgressBarStyle.Marquee;
                    _progress.MarqueeAnimationSpeed = bar.State == TaskDialogProgressBarState.Marquee ? Math.Max(1, bar.MarqueeSpeed) : 0;
                }

                _card.Controls.Add(_progress);
            }

            // Buttons: command links (custom buttons of a page with command links) in the content area, the custom and
            // standard buttons in the band.
            int customId = CommandLinkStartId;
            Button? defaultButton = null;
            foreach (TaskDialogButton button in page.Buttons.Where(b => !b.IsStandardButton))
            {
                int id = customId++;
                if (!button.IsCreated)
                {
                    continue;
                }

                Button control = button is TaskDialogCommandLinkButton link
                    ? new NTCommandLinkButton { Text = button.Text ?? string.Empty, Description = link.DescriptionText }
                    : new Button { Text = button.Text ?? string.Empty, UseMnemonic = true };
                AddButton(id, control, button);
                if (page.DefaultButton is not null && ReferenceEquals(page.Buttons[page.Buttons.IndexOf(page.DefaultButton)], button))
                {
                    defaultButton = control;
                }
            }

            foreach ((TaskDialogResult result, string text) in StandardOrder)
            {
                TaskDialogButton? button = page.GetBoundButtonByID((int)result);
                if (button is null || !button.IsCreated)
                {
                    continue;
                }

                Button control = new() { Text = text, UseMnemonic = true };
                AddButton((int)result, control, button);
                if (page.DefaultButton is not null && page.DefaultButton.Equals(button))
                {
                    defaultButton = control;
                }
            }

            if (_buttons.Count == 0)
            {
                // Like comctl32: a page without buttons gets an OK button.
                Button ok = new() { Text = MessageBox.NTTextOK, UseMnemonic = true };
                ok.Click += (s, e) => _dialog.OnButtonClicked((int)TaskDialogResult.OK);
                _buttons.Add(((int)TaskDialogResult.OK, ok));
                _card.Controls.Add(ok);
            }

            if (page.Verification?.IsCreated == true)
            {
                _verification = new CheckBox
                {
                    Text = page.Verification.Text,
                    Checked = page.Verification.Checked,
                    UseMnemonic = true,
                    BackColor = Color.Transparent,
                };
                _verification.CheckedChanged += (s, e) =>
                {
                    if (!_building)
                    {
                        _dialog.OnVerificationClicked(_verification.Checked);
                    }
                };
                _card.Controls.Add(_verification);
            }

            if (page.Footnote?.IsCreated == true)
            {
                _footnote = CreateLabel(page.Footnote.Text, null, page.EnableLinks);
                _footnoteIcon = page.Footnote.Icon?.NTGetImage(L(16));
            }

            // Tab order: radio buttons, command links, expander, verification, buttons.
            int tab = 0;
            foreach ((_, RadioButton radio) in _radios)
            {
                radio.TabIndex = tab++;
            }

            foreach ((_, Button b) in _buttons.Where(b => b.Button is NTCommandLinkButton))
            {
                b.TabIndex = tab++;
            }

            if (_expander is not null)
            {
                _expander.TabIndex = tab++;
            }

            if (_verification is not null)
            {
                _verification.TabIndex = tab++;
            }

            foreach ((_, Button b) in _buttons.Where(b => b.Button is not NTCommandLinkButton))
            {
                b.TabIndex = tab++;
            }

            defaultButton ??= _buttons.FirstOrDefault(b => b.Button is not NTCommandLinkButton).Button ?? _buttons[0].Button;
            AcceptButton = defaultButton;
            ActiveControl = defaultButton;
        }
        finally
        {
            _card.ResumeLayout(false);
            ResumeLayout(false);
            _building = false;
        }

        PerformDialogLayout();
    }

    private void AddButton(int id, Button control, TaskDialogButton button)
    {
        control.Enabled = button.Enabled;
        if (button.ShowShieldIcon)
        {
            SetShield(control, true);
        }

        control.Click += (s, e) => _dialog.OnButtonClicked(id);
        _buttons.Add((id, control));
        _card.Controls.Add(control);
    }

    private void ClearPage()
    {
        AcceptButton = null;
        foreach (Control control in _card.Controls.Cast<Control>().ToArray())
        {
            control.Dispose();
        }

        _card.Controls.Clear();
        _buttons.Clear();
        _radios.Clear();
        _heading = _text = _expandedText = _footnote = null;
        _progress = null;
        _verification = null;
        _expander = null;
        _mainIcon?.Dispose();
        _mainIcon = null;
        _footnoteIcon?.Dispose();
        _footnoteIcon = null;
        _iconBar = null;
    }

    private static readonly Regex s_link = new("<a(?:\\s+href\\s*=\\s*\"(?<href>[^\"]*)\")?\\s*>(?<text>.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline);

    /// <summary>A label (or a link label for text with &lt;a href="..."&gt; links when links are enabled).</summary>
    private Label CreateLabel(string? text, Font? font, bool links)
    {
        text ??= string.Empty;
        Label label;
        if (links && s_link.IsMatch(text))
        {
            LinkLabel linkLabel = new() { LinkBehavior = LinkBehavior.HoverUnderline };
            System.Text.StringBuilder plain = new();
            List<(int Start, int Length, string Href)> areas = [];
            int last = 0;
            foreach (Match match in s_link.Matches(text))
            {
                plain.Append(text, last, match.Index - last);
                string linkText = match.Groups["text"].Value;
                string href = match.Groups["href"].Success ? match.Groups["href"].Value : linkText;
                areas.Add((plain.Length, linkText.Length, href));
                plain.Append(linkText);
                last = match.Index + match.Length;
            }

            plain.Append(text, last, text.Length - last);
            linkLabel.Text = plain.ToString();
            linkLabel.Links.Clear();
            foreach ((int start, int length, string href) in areas)
            {
                linkLabel.Links.Add(start, length, href);
            }

            linkLabel.LinkClicked += (s, e) => _dialog.OnLinkClicked((string)e.Link!.LinkData!);
            label = linkLabel;
        }
        else
        {
            label = new Label { Text = text };
        }

        label.UseMnemonic = false;
        label.AutoSize = false;
        label.BackColor = Color.Transparent;
        label.ForeColor = NTDialogs.ContentText;
        if (font is not null)
        {
            label.Font = font;
        }

        _card.Controls.Add(label);
        return label;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Updates (TDM_* messages)
    // -------------------------------------------------------------------------------------------------------------

    internal void UpdateText(TASKDIALOG_ELEMENTS element, string text)
    {
        Label? label = element switch
        {
            TASKDIALOG_ELEMENTS.TDE_MAIN_INSTRUCTION => _heading,
            TASKDIALOG_ELEMENTS.TDE_CONTENT => _text,
            TASKDIALOG_ELEMENTS.TDE_EXPANDED_INFORMATION => _expandedText,
            TASKDIALOG_ELEMENTS.TDE_FOOTER => _footnote,
            _ => null,
        };

        if (label is null)
        {
            // An element that was empty when the page was bound: rebuild the page to create it.
            if (element is TASKDIALOG_ELEMENTS.TDE_MAIN_INSTRUCTION or TASKDIALOG_ELEMENTS.TDE_CONTENT && text.Length > 0 && _page is not null)
            {
                BeginInvoke(() => RebuildKeepingState());
            }

            return;
        }

        label.Text = text;
        PerformDialogLayout();
    }

    private void RebuildKeepingState()
    {
        if (_page is null || IsDisposed)
        {
            return;
        }

        Build(_page);
    }

    internal void UpdateIcon(TASKDIALOG_ICON_ELEMENTS element, TaskDialogIcon? icon)
    {
        if (element == TASKDIALOG_ICON_ELEMENTS.TDIE_ICON_MAIN)
        {
            _mainIcon?.Dispose();
            _mainIcon = icon?.NTGetImage(L(32));
            _iconBar = TaskDialog.NTGetIconBarColor(icon);
            if (_heading is not null)
            {
                _heading.ForeColor = _iconBar is not null ? Color.White : HeadingColor;
            }
        }
        else
        {
            _footnoteIcon?.Dispose();
            _footnoteIcon = icon?.NTGetImage(L(16));
        }

        PerformDialogLayout();
    }

    internal void SetButtonEnabled(int id, bool enabled)
    {
        if (NTGetButton(id) is { } button)
        {
            button.Enabled = enabled;
        }
    }

    internal void SetButtonShield(int id, bool shield)
    {
        if (NTGetButton(id) is { } button)
        {
            SetShield(button, shield);
            PerformDialogLayout();
        }
    }

    private void SetShield(Button button, bool shield)
    {
        if (button is NTCommandLinkButton link)
        {
            link.ShowShield = shield;
            return;
        }

        button.Image?.Dispose();
        button.Image = shield ? TaskDialog.NTGetStandardIconImage(TaskDialogStandardIcon.Shield, L(16)) : null;
        button.ImageAlign = ContentAlignment.MiddleLeft;
        button.TextImageRelation = shield ? TextImageRelation.ImageBeforeText : TextImageRelation.Overlay;
    }

    internal void SetRadioButtonEnabled(int id, bool enabled)
    {
        foreach ((int radioId, RadioButton radio) in _radios)
        {
            if (radioId == id)
            {
                radio.Enabled = enabled;
            }
        }
    }

    /// <summary>TDM_CLICK_RADIO_BUTTON.</summary>
    internal void CheckRadioButton(int id)
    {
        foreach ((int radioId, RadioButton radio) in _radios)
        {
            if (radioId == id)
            {
                radio.Checked = true;
            }
        }
    }

    /// <summary>TDM_CLICK_VERIFICATION.</summary>
    internal void ClickCheckBox(bool isChecked, bool focus)
    {
        if (_verification is null)
        {
            return;
        }

        _verification.Checked = isChecked;
        if (focus)
        {
            _verification.Focus();
        }
    }

    internal void SetProgressMarqueeMode(bool marquee)
    {
        if (_progress is not null)
        {
            _progress.Style = marquee ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        }
    }

    internal void SetProgressMarquee(bool enable, int speed)
    {
        if (_progress is not null)
        {
            _progress.Style = ProgressBarStyle.Marquee;
            _progress.MarqueeAnimationSpeed = enable ? Math.Max(1, speed == 0 ? 30 : speed) : 0;
        }
    }

    internal void SetProgressRange(int min, int max)
    {
        if (_progress is not null)
        {
            _progress.Minimum = Math.Min(min, max);
            _progress.Maximum = Math.Max(min, max);
        }
    }

    internal void SetProgressPosition(int position)
    {
        if (_progress is not null)
        {
            _progress.Value = Math.Clamp(position, _progress.Minimum, _progress.Maximum);
        }
    }

    internal void SetProgressState(int state)
    {
        if (_progress is not null)
        {
            _progress.NTFillState = state;
        }
    }

    private void ToggleExpanded()
    {
        _expanded = !_expanded;
        _expander!.Expanded = _expanded;
        PerformDialogLayout();
        _dialog.OnExpandoButtonClicked(_expanded);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Closing and keys
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Whether Escape, Alt+F4 and the close button cancel the dialog (AllowCancel or a Cancel button).</summary>
    private bool CanCancel => _page is not null && (_page.AllowCancel || _page.GetBoundButtonByID((int)TaskDialogResult.Cancel)?.IsCreated == true);

    internal void CloseWithResult()
    {
        _closing = true;
        DialogResult = DialogResult.OK;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_closing && e.CloseReason == CloseReason.UserClosing && DialogResult is DialogResult.Cancel or DialogResult.None)
        {
            // The close button and Alt+F4: the Cancel notification, which closes the dialog if it is allowed.
            e.Cancel = true;
            CloseReason = CloseReason.None;
            if (CanCancel)
            {
                BeginInvoke(() => _dialog.OnButtonClicked((int)TaskDialogResult.Cancel));
            }
        }

        base.OnFormClosing(e);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (CanCancel)
            {
                _dialog.OnButtonClicked((int)TaskDialogResult.Cancel);
            }

            return true;
        }

        return base.ProcessDialogKey(keyData);
    }

    protected override void OnHelpRequested(HelpEventArgs hevent)
    {
        _dialog.OnHelp();
        hevent.Handled = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _mainIcon?.Dispose();
            _footnoteIcon?.Dispose();
        }

        base.Dispose(disposing);
    }
}
