// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// WinForms-NT: MessageBox is the system's own where the platform has one and NativeUI.Dialogs is Native (Windows:
// MessageBoxW; macOS: NSAlert; Android: AlertDialog; iOS: UIAlertController; not with a Help button), else a managed
// form. The form is laid out like the Windows 10/11 message box (icon, wrapped text, the gray button band), follows
// the theme (classic, macOS and GNOME themes get their own arrangement) and fits phones (a card over a scrim).
public partial class MessageBox
{
    // The button texts of user32's message box (MB_* buttons), from the resources (localized).
    internal static string NTTextOK => SR.NTMessageBox_OK;
    internal static string NTTextCancel => SR.NTMessageBox_Cancel;
    internal static string NTTextAbort => SR.NTMessageBox_Abort;
    internal static string NTTextRetry => SR.NTMessageBox_Retry;
    internal static string NTTextIgnore => SR.NTMessageBox_Ignore;
    internal static string NTTextYes => SR.NTMessageBox_Yes;
    internal static string NTTextNo => SR.NTMessageBox_No;
    internal static string NTTextTryAgain => SR.NTMessageBox_TryAgain;
    internal static string NTTextContinue => SR.NTMessageBox_Continue;
    internal static string NTTextHelp => SR.NTMessageBox_Help;

    /// <summary>Raised when a message box is about to be shown (tests drive it from here).</summary>
    internal static event EventHandler<NTMessageBoxForm>? NTShowing;

    /// <summary>The buttons of a button set, in the order of user32's message box: the label and the result of each.</summary>
    internal static (string Text, DialogResult Result)[] NTButtons(MessageBoxButtons buttons) => buttons switch
    {
        MessageBoxButtons.OKCancel => [(NTTextOK, DialogResult.OK), (NTTextCancel, DialogResult.Cancel)],
        MessageBoxButtons.AbortRetryIgnore => [(NTTextAbort, DialogResult.Abort), (NTTextRetry, DialogResult.Retry), (NTTextIgnore, DialogResult.Ignore)],
        MessageBoxButtons.YesNoCancel => [(NTTextYes, DialogResult.Yes), (NTTextNo, DialogResult.No), (NTTextCancel, DialogResult.Cancel)],
        MessageBoxButtons.YesNo => [(NTTextYes, DialogResult.Yes), (NTTextNo, DialogResult.No)],
        MessageBoxButtons.RetryCancel => [(NTTextRetry, DialogResult.Retry), (NTTextCancel, DialogResult.Cancel)],
        MessageBoxButtons.CancelTryContinue => [(NTTextCancel, DialogResult.Cancel), (NTTextTryAgain, DialogResult.TryAgain), (NTTextContinue, DialogResult.Continue)],
        _ => [(NTTextOK, DialogResult.OK)],
    };

    /// <summary>
    ///  The system's message box for this call, or null (WinForms-NT's form): <see cref="NativeUI.Dialogs"/> is
    ///  <see cref="NativeUIMode.Native"/>, no Help button (the system boxes have none), no MCP agent driving the
    ///  application, and the owner's window or the platform has one. <paramref name="window"/> is the owner's window.
    /// </summary>
    private static IPlatformSystemMessageBox? NTSystemMessageBox(IWin32Window? owner, MessageBoxOptions options, bool showHelp, out IPlatformWindow? window)
    {
        window = null;
        if (showHelp || NativeUI.Dialogs != NativeUIMode.Native || !NTPlatform.IsInitialized || McpHost.UsesManagedDialogs)
        {
            return null;
        }

        if ((options & (MessageBoxOptions.ServiceNotification | MessageBoxOptions.DefaultDesktopOnly)) == 0
            && NTDialogs.ResolveOwner(owner) is { IsDisposed: false } ownerControl)
        {
            window = ownerControl.NTTopLevel?.Window;
        }

        return window as IPlatformSystemMessageBox ?? NTPlatform.Current as IPlatformSystemMessageBox;
    }

    /// <summary>The request for the system's message box.</summary>
    private static PlatformMessageBoxRequest NTSystemRequest(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options)
    {
        (string Text, DialogResult Result)[] specs = NTButtons(buttons);
        List<(string, DialogResult)> labels = [.. specs.Select(b => (WithoutMnemonic(b.Text), b.Result))];
        DialogResult? escape = specs.Any(b => b.Result == DialogResult.Cancel) ? DialogResult.Cancel
            : buttons == MessageBoxButtons.OK ? DialogResult.OK
            : null;
        int defaultIndex = defaultButton switch
        {
            MessageBoxDefaultButton.Button2 => 1,
            MessageBoxDefaultButton.Button3 => 2,
            MessageBoxDefaultButton.Button4 => 3,
            _ => 0,
        };

        return new PlatformMessageBoxRequest(
            text ?? string.Empty,
            caption ?? string.Empty,
            icon,
            labels,
            Math.Min(defaultIndex, specs.Length - 1),
            escape,
            (options & MessageBoxOptions.RtlReading) != 0,
            (uint)buttons | (uint)icon | (uint)defaultButton | (uint)options);

        static string WithoutMnemonic(string label)
        {
            StringBuilder builder = new(label.Length);
            for (int i = 0; i < label.Length; i++)
            {
                if (label[i] == '&' && i + 1 < label.Length)
                {
                    i++;
                }

                builder.Append(label[i]);
            }

            return builder.ToString();
        }
    }

    /// <summary>
    ///  Shows the system's message box when there is one (<see cref="NTSystemMessageBox"/>), with the windows of the
    ///  application disabled: the button chosen, or null when it could not be shown. Null: no system message box.
    /// </summary>
    private static Task<DialogResult?>? NTShowSystem(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        bool showHelp)
    {
        if (NTSystemMessageBox(owner, options, showHelp, out IPlatformWindow? window) is not { } system)
        {
            return null;
        }

        PlatformMessageBoxRequest request = NTSystemRequest(text, caption, buttons, icon, defaultButton, options);
        return NTDialogs.RunSystemDialogAsync(() => system.ShowMessageBoxAsync(window, request));
    }

    private static DialogResult NTShow(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        bool showHelp)
    {
        Application.ThrowIfCannotBlock("MessageBox.Show", "await MessageBox.ShowAsync(...)");
        if (NTShowSystem(owner, text, caption, buttons, icon, defaultButton, options, showHelp) is { } system)
        {
            DialogResult? chosen = Devices.NTDeviceTasks.Wait(system);
            if (!system.IsCompleted)
            {
                // Application.Exit ended the modal loop.
                return DialogResult.None;
            }

            if (chosen is { } result)
            {
                return result;
            }
        }

        using NTMessageBoxForm form = NTCreate(owner, text, caption, buttons, icon, defaultButton, options, showHelp, out Control? ownerControl);
        return ownerControl is not null && ownerControl.Visible ? form.ShowDialog(ownerControl) : form.ShowDialog();
    }

    /// <summary>The form of a message box (shared by Show and ShowAsync): NTShowing is raised, the sound of the icon played.</summary>
    private static NTMessageBoxForm NTCreate(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        bool showHelp,
        out Control? ownerControl)
    {
        ownerControl = (options & (MessageBoxOptions.ServiceNotification | MessageBoxOptions.DefaultDesktopOnly)) != 0
            ? null
            : NTDialogs.ResolveOwner(owner);

        // The message box of a part with its own theme (Application.SetTheme(Control, ...)) is laid out and drawn with it.
        Control? themeSource = owner as Control ?? ownerControl;
        NTMessageBoxForm form;
        using (NTTheme.Enter(themeSource))
        {
            form = new(ownerControl, text, caption, buttons, icon, defaultButton, options, showHelp);
        }

        form.NTThemeSource = themeSource;
        NTShowing?.Invoke(null, form);
        if (icon is MessageBoxIcon.Hand or MessageBoxIcon.Exclamation or MessageBoxIcon.Asterisk && NTPlatform.IsInitialized)
        {
            // MessageBeep of the icon type.
            NTPlatform.Current.Beep();
        }

        return form;
    }
}

/// <summary>The managed message box window (MessageBox.Show).</summary>
internal sealed class NTMessageBoxForm : Form
{
    private readonly Control? _owner;
    private readonly string _text;
    private readonly string _caption;
    private readonly MessageBoxIcon _icon;
    private readonly MessageBoxOptions _options;
    private readonly List<(Button Button, DialogResult Result)> _buttons = [];
    private readonly Button? _helpButton;
    private readonly DialogResult? _escapeResult;
    private Bitmap? _iconImage;
    private bool _resultChosen;
    private bool _compact;

    // Layout, in client coordinates.
    private Rectangle _card;
    private Rectangle _iconBounds;
    private Rectangle _textBounds;
    private Rectangle _captionBounds;
    private int _bandTop;
    private NTDialogStyle _style;

    internal NTMessageBoxForm(
        Control? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        bool showHelp)
    {
        _owner = owner;
        _text = text ?? string.Empty;
        _caption = caption ?? string.Empty;
        _icon = icon;
        _options = options;

        SuspendLayout();
        NTDialogs.UseGdiText(this); // GDI text, as the native dialog, whatever the application's default
        Text = _caption;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = owner is null;
        StartPosition = FormStartPosition.Manual;
        TopMost = (options & (MessageBoxOptions.DefaultDesktopOnly | MessageBoxOptions.ServiceNotification)) != 0;
        if ((options & MessageBoxOptions.RtlReading) != 0)
        {
            RightToLeft = RightToLeft.Yes;
        }

        (string Text, DialogResult Result)[] specs = MessageBox.NTButtons(buttons);

        foreach ((string buttonText, DialogResult result) in specs)
        {
            Button button = CreateButton(buttonText);
            button.Click += (s, e) => Choose(result);
            _buttons.Add((button, result));
        }

        if (showHelp)
        {
            _helpButton = CreateButton(MessageBox.NTTextHelp);
            _helpButton.Click += (s, e) => RequestHelp();
        }

        // Escape and the close button: Cancel when there is one, OK for a lone OK button, nothing otherwise
        // (Yes/No and Abort/Retry/Ignore must be answered).
        foreach ((Button button, DialogResult result) in _buttons)
        {
            if (result == DialogResult.Cancel)
            {
                CancelButton = button;
                _escapeResult = result;
            }
        }

        if (_escapeResult is null && buttons == MessageBoxButtons.OK)
        {
            CancelButton = _buttons[0].Button;
            _escapeResult = DialogResult.OK;
        }

        int defaultIndex = defaultButton switch
        {
            MessageBoxDefaultButton.Button2 => 1,
            MessageBoxDefaultButton.Button3 => 2,
            MessageBoxDefaultButton.Button4 => 3,
            _ => 0,
        };

        // Button4 is the Help button when there are three buttons and help (MB_DEFBUTTON4).
        Button defaultControl = defaultIndex < _buttons.Count
            ? _buttons[defaultIndex].Button
            : defaultIndex == _buttons.Count && _helpButton is not null ? _helpButton : _buttons[0].Button;
        AcceptButton = defaultControl;
        ActiveControl = defaultControl;
        ResumeLayout(false);

        PerformDialogLayout(NTDialogs.GetWorkingArea(owner));
    }

    /// <summary>The screen changed its size (a page resized, a phone rotated): laid out again for it.</summary>
    internal override void NTOnScreenResized()
    {
        Rectangle area = NTDialogs.GetWorkingArea(_owner);
        if (_compact || NTDialogs.IsCompact(area))
        {
            PerformDialogLayout(area);
            if (!_compact)
            {
                NTCenterOnScreen();
            }

            Invalidate(true);
            return;
        }

        base.NTOnScreenResized();
    }

    /// <summary>The message box buttons, in display order (tests).</summary>
    internal IReadOnlyList<Button> NTButtons => [.. _buttons.Select(b => b.Button), .. _helpButton is null ? Array.Empty<Button>() : [_helpButton]];

    /// <summary>The message text.</summary>
    internal string NTText => _text;

    /// <summary>The buttons with the result each one gives (the MCP agent describes the message box with them).</summary>
    internal IReadOnlyList<(Button Button, DialogResult Result)> NTButtonResults => _buttons;

    /// <summary>Whether the phone layout (a card over a scrim) is used.</summary>
    internal bool NTCompact => _compact;

    internal Rectangle NTCardBounds => _card;

    internal Rectangle NTIconBounds => _iconBounds;

    internal MessageBoxIcon NTIconForTests => _icon;

    private Button CreateButton(string text)
    {
        Button button = new()
        {
            Text = text,
            UseMnemonic = true,
            TabIndex = Controls.Count,
        };

        Controls.Add(button);
        return button;
    }

    private void Choose(DialogResult result)
    {
        _resultChosen = true;
        DialogResult = result;
    }

    /// <summary>The Help button or F1: WM_HELP to the owner (MB_HELP), with the help file given to MessageBox.Show.</summary>
    private void RequestHelp()
    {
        Control? target = _owner;
        if (MessageBox.HelpInfo is { } hpi)
        {
            switch (hpi.Option)
            {
                case HelpInfo.HelpFileOption:
                    Help.ShowHelp(target, hpi.HelpFilePath);
                    break;
                case HelpInfo.HelpKeywordOption:
                    Help.ShowHelp(target, hpi.HelpFilePath, hpi.Keyword);
                    break;
                case HelpInfo.HelpNavigatorOption:
                    Help.ShowHelp(target, hpi.HelpFilePath, hpi.Navigator);
                    break;
                case HelpInfo.HelpObjectOption:
                    Help.ShowHelp(target, hpi.HelpFilePath, hpi.Navigator, hpi.Param);
                    break;
            }
        }

        target?.NTOnHelpKey();
    }

    protected override void OnHelpRequested(HelpEventArgs hevent)
    {
        // F1 in the message box goes to the owner, like WM_HELP.
        RequestHelp();
        hevent.Handled = true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // The close button and Alt+F4 (a user close without a chosen button; code that sets DialogResult closes).
        if (!_resultChosen && e.CloseReason == CloseReason.UserClosing && DialogResult is DialogResult.Cancel or DialogResult.None)
        {
            if (_escapeResult is { } result)
            {
                DialogResult = result;
            }
            else
            {
                // No Cancel button: the close button and Alt+F4 do nothing, like user32.
                e.Cancel = true;
                CloseReason = CloseReason.None;
            }
        }

        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is (Keys.Control | Keys.C) or (Keys.Control | Keys.Insert))
        {
            Clipboard.SetText(NTGetCopyText());
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>The text user32 puts on the clipboard for Ctrl+C.</summary>
    internal string NTGetCopyText()
    {
        const string Line = "---------------------------";
        StringBuilder builder = new();
        builder.Append(Line).Append("\r\n");
        builder.Append(_caption).Append("\r\n");
        builder.Append(Line).Append("\r\n");
        builder.Append(_text).Append("\r\n");
        builder.Append(Line).Append("\r\n");
        foreach (Button button in NTButtons)
        {
            builder.Append(NTDialogs.StripMnemonic(button.Text)).Append("   ");
        }

        builder.Append("\r\n").Append(Line).Append("\r\n");
        return builder.ToString();
    }

    // -------------------------------------------------------------------------------------------------------------
    // Layout
    // -------------------------------------------------------------------------------------------------------------

    private TextFormatFlags TextFlags
    {
        get
        {
            TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.ExpandTabs
                | TextFormatFlags.TextBoxControl;
            bool rtl = (_options & MessageBoxOptions.RtlReading) != 0;
            if (rtl)
            {
                flags |= TextFormatFlags.RightToLeft;
            }

            if (_style == NTDialogStyle.Gnome)
            {
                flags |= TextFormatFlags.HorizontalCenter;
            }
            else if (((_options & MessageBoxOptions.RightAlign) != 0) ^ rtl)
            {
                flags |= TextFormatFlags.Right;
            }

            return flags;
        }
    }

    private int L(int value) => LogicalToDeviceUnits(value);

    /// <summary>Computes the size of the dialog and the place of its parts for the screen <paramref name="workingArea"/>.</summary>
    internal void PerformDialogLayout(Rectangle workingArea)
    {
        _style = NTDialogs.Style;
        _compact = NTDialogs.IsCompact(workingArea);
        NTDialogStyle style = _style;

        int iconSize = L(style is NTDialogStyle.Mac or NTDialogStyle.Gnome ? 48 : 32);
        _iconImage?.Dispose();
        _iconImage = NTDialogs.GetMessageIcon(_icon, iconSize);
        bool hasIcon = _iconImage is not null;

        // Metrics of each look (logical pixels).
        (int margin, int iconGap, int contentBottom, int buttonHeight, int minButtonWidth, int buttonGap, int bandPadTop, int bandPadBottom) = style switch
        {
            NTDialogStyle.Classic => (12, 12, 16, 23, 75, 6, 0, 12),
            NTDialogStyle.Mac => (20, 16, 20, 26, 80, 12, 0, 20),
            NTDialogStyle.Gnome => (24, 12, 24, 34, 80, 12, 0, 24),
            _ => (hasIcon ? 24 : 12, 10, 24, 26, 88, 8, 12, 11),
        };

        margin = L(margin);
        int textMarginLeft = hasIcon && style is not NTDialogStyle.Gnome ? margin : L(style == NTDialogStyle.Windows ? 12 : 20);
        if (!hasIcon)
        {
            margin = textMarginLeft;
        }

        buttonHeight = L(buttonHeight);
        buttonGap = L(buttonGap);
        int topMargin = style == NTDialogStyle.Windows ? L(hasIcon ? 24 : 26) : margin;

        // Button widths.
        List<Button> buttons = [.. NTButtons];
        if (style == NTDialogStyle.Mac)
        {
            // macOS: the default/affirmative button is rightmost.
            buttons.Reverse();
        }

        int[] widths = new int[buttons.Count];
        for (int i = 0; i < buttons.Count; i++)
        {
            Size textSize = TextRenderer.MeasureText(NTDialogs.StripMnemonic(buttons[i].Text), Font);
            widths[i] = Math.Max(L(minButtonWidth), textSize.Width + L(24));
        }

        int rowWidth = widths.Sum() + buttonGap * (buttons.Count - 1);
        int edge = style == NTDialogStyle.Windows ? L(12) : margin;

        // The width available for the text.
        int textLeft = style == NTDialogStyle.Gnome || !hasIcon ? textMarginLeft : margin + iconSize + L(iconGap);
        int rightMargin = style == NTDialogStyle.Windows ? (hasIcon ? L(24) : L(12)) : margin;
        int captionHeight = 0;
        Font captionFont = _compact ? new Font(Font.FontFamily, Font.SizeInPoints * 1.2f, FontStyle.Bold) : Font;
        try
        {
            int cardWidth;
            int maxTextWidth;
            if (_compact)
            {
                cardWidth = workingArea.Width - 2 * L(NTDialogs.CompactMargin);
                maxTextWidth = cardWidth - (style == NTDialogStyle.Gnome ? 2 * margin : textLeft + rightMargin);
            }
            else
            {
                cardWidth = 0;
                maxTextWidth = Math.Min(L(400), workingArea.Width * 5 / 8);
            }

            TextFormatFlags flags = TextFlags;
            Size textSize = _text.Length == 0 ? Size.Empty : TextRenderer.MeasureText(_text, Font, new Size(maxTextWidth, int.MaxValue), flags);
            if (!_compact)
            {
                // Long texts make the box wider rather than very tall (up to 5/8 of the screen).
                int limit = workingArea.Width * 5 / 8;
                while (textSize.Height > workingArea.Height / 3 && maxTextWidth < limit)
                {
                    maxTextWidth = Math.Min(limit, maxTextWidth + L(100));
                    textSize = TextRenderer.MeasureText(_text, Font, new Size(maxTextWidth, int.MaxValue), flags);
                }
            }

            int textHeightLimit = workingArea.Height - L(200);
            textSize.Height = Math.Min(textSize.Height, Math.Max(L(40), textHeightLimit));

            if (!_compact)
            {
                int contentWidth = style == NTDialogStyle.Gnome
                    ? Math.Max(textSize.Width, hasIcon ? iconSize : 0) + 2 * margin
                    : textLeft + textSize.Width + rightMargin;
                int captionWidth = TextRenderer.MeasureText(_caption, SystemFonts.CaptionFont ?? Font).Width + L(110);
                cardWidth = Math.Max(Math.Max(contentWidth, rowWidth + 2 * edge), Math.Min(captionWidth, workingArea.Width * 5 / 8));
                cardWidth = Math.Max(cardWidth, L(style == NTDialogStyle.Gnome ? 300 : 120));
            }

            // Phone: the caption is drawn in the card (there is no title bar).
            int y = topMargin;
            if (_compact && _caption.Length > 0)
            {
                Size size = TextRenderer.MeasureText(_caption, captionFont, new Size(cardWidth - 2 * margin, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                captionHeight = size.Height;
                _captionBounds = new Rectangle(margin, y, cardWidth - 2 * margin, captionHeight);
                y += captionHeight + L(12);
            }
            else
            {
                _captionBounds = Rectangle.Empty;
            }

            int contentBottomY;
            if (style == NTDialogStyle.Gnome)
            {
                if (hasIcon)
                {
                    _iconBounds = new Rectangle((cardWidth - iconSize) / 2, y, iconSize, iconSize);
                    y += iconSize + L(iconGap);
                }
                else
                {
                    _iconBounds = Rectangle.Empty;
                }

                _textBounds = new Rectangle(margin, y, cardWidth - 2 * margin, textSize.Height);
                contentBottomY = _textBounds.Bottom;
            }
            else
            {
                int textWidth = cardWidth - textLeft - rightMargin;
                if (hasIcon)
                {
                    _iconBounds = new Rectangle(margin, y, iconSize, iconSize);
                    int textTop = textSize.Height < iconSize ? y + (iconSize - textSize.Height) / 2 : y;
                    _textBounds = new Rectangle(textLeft, textTop, textWidth, textSize.Height);
                    contentBottomY = Math.Max(_iconBounds.Bottom, _textBounds.Bottom);
                }
                else
                {
                    _iconBounds = Rectangle.Empty;
                    _textBounds = new Rectangle(textLeft, y, textWidth, textSize.Height);
                    contentBottomY = _textBounds.Bottom;
                }
            }

            _bandTop = contentBottomY + L(contentBottom);

            // Buttons: in a row, or stacked full width on a phone when the row does not fit.
            int buttonsTop = _bandTop + L(bandPadTop);
            int cardHeight;
            bool stacked = _compact && rowWidth + 2 * edge > cardWidth;
            if (stacked)
            {
                int top = buttonsTop;
                int width = cardWidth - 2 * edge;
                foreach (Button button in style == NTDialogStyle.Mac ? Enumerable.Reverse(buttons) : buttons)
                {
                    button.SetBounds(edge, top, width, buttonHeight);
                    top += buttonHeight + L(6);
                }

                cardHeight = top - L(6) + L(bandPadBottom);
            }
            else if (style == NTDialogStyle.Gnome)
            {
                int width = (cardWidth - 2 * edge - buttonGap * (buttons.Count - 1)) / buttons.Count;
                for (int i = 0; i < buttons.Count; i++)
                {
                    buttons[i].SetBounds(edge + i * (width + buttonGap), buttonsTop, width, buttonHeight);
                }

                cardHeight = buttonsTop + buttonHeight + L(bandPadBottom);
            }
            else
            {
                int x = style == NTDialogStyle.Classic ? (cardWidth - rowWidth) / 2 : cardWidth - edge - rowWidth;
                for (int i = 0; i < buttons.Count; i++)
                {
                    buttons[i].SetBounds(x, buttonsTop, widths[i], buttonHeight);
                    x += widths[i] + buttonGap;
                }

                cardHeight = buttonsTop + buttonHeight + L(bandPadBottom);
            }

            // Right-to-left reading mirrors the layout.
            if ((_options & MessageBoxOptions.RtlReading) != 0)
            {
                _iconBounds = Mirror(_iconBounds, cardWidth);
                _textBounds = Mirror(_textBounds, cardWidth);
                _captionBounds = Mirror(_captionBounds, cardWidth);
                foreach (Button button in buttons)
                {
                    button.Bounds = Mirror(button.Bounds, cardWidth);
                }
            }

            if (_compact)
            {
                // A card over a scrim that covers the screen.
                FormBorderStyle = FormBorderStyle.None;
                Bounds = workingArea;
                int cardX = L(NTDialogs.CompactMargin);
                int cardY = Math.Max(L(NTDialogs.CompactMargin), (workingArea.Height - cardHeight) / 2);
                _card = new Rectangle(cardX, cardY, cardWidth, cardHeight);
                Offset(new Size(cardX, cardY), buttons);
            }
            else
            {
                FormBorderStyle = FormBorderStyle.FixedDialog;
                ClientSize = new Size(cardWidth, cardHeight);
                _card = new Rectangle(0, 0, cardWidth, cardHeight);
                Location = GetStartLocation(workingArea);
            }
        }
        finally
        {
            if (_compact)
            {
                captionFont.Dispose();
            }
        }

        Invalidate();
    }

    private void Offset(Size offset, List<Button> buttons)
    {
        _iconBounds.Offset(offset.Width, offset.Height);
        _textBounds.Offset(offset.Width, offset.Height);
        _captionBounds.Offset(offset.Width, offset.Height);
        _bandTop += offset.Height;
        foreach (Button button in buttons)
        {
            button.Location += offset;
        }
    }

    private static Rectangle Mirror(Rectangle r, int width) => r.IsEmpty ? r : new Rectangle(width - r.Right, r.Y, r.Width, r.Height);

    /// <summary>Centered on the owner when it is visible, on the screen otherwise; kept in the working area.</summary>
    private Point GetStartLocation(Rectangle workingArea)
    {
        Size size = Size;
        Rectangle area = _owner is { Visible: true } owner && owner is not Form { WindowState: FormWindowState.Minimized }
            ? owner.Bounds
            : workingArea;
        int x = area.X + (area.Width - size.Width) / 2;
        int y = area.Y + (area.Height - size.Height) / 2;
        x = Math.Max(workingArea.X, Math.Min(x, workingArea.Right - size.Width));
        y = Math.Max(workingArea.Y, Math.Min(y, workingArea.Bottom - size.Height));
        return new Point(x, y);
    }

    // -------------------------------------------------------------------------------------------------------------
    // Painting
    // -------------------------------------------------------------------------------------------------------------

    internal override bool NTIsTransparentSurface => _compact || base.NTIsTransparentSurface;

    private protected override PlatformWindowOptions NTGetWindowOptions()
    {
        PlatformWindowOptions options = base.NTGetWindowOptions();
        if (!_compact)
        {
            return options;
        }

        return new PlatformWindowOptions
        {
            Kind = options.Kind,
            Bounds = options.Bounds,
            Title = options.Title,
            Owner = options.Owner,
            TopMost = options.TopMost,
            ShowInTaskbar = options.ShowInTaskbar,
            Resizable = false,
            MinimumSize = options.MinimumSize,
            MaximumSize = options.MaximumSize,
            Transparent = true,
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color content = NTDialogs.ContentBack;
        Color band = NTDialogs.BandBack;
        if (_compact)
        {
            using (SolidBrush scrim = new(NTDialogs.Scrim))
            {
                g.FillRectangle(scrim, ClientRectangle);
            }

            int radius = L(NTTheme.GetMetric("Dialog.CornerRadius", _style == NTDialogStyle.Gnome ? 12 : 8));
            using GraphicsPath path = new();
            path.AddRoundedRectangle(_card, new Size(radius * 2, radius * 2));
            SmoothingMode smoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPath(NTThemeBrushes.Brush(content), path);
            if (_style == NTDialogStyle.Windows)
            {
                Region clip = g.Clip;
                g.SetClip(path, CombineMode.Intersect);
                g.FillRectangle(NTThemeBrushes.Brush(band), _card.X, _bandTop, _card.Width, _card.Bottom - _bandTop);
                g.Clip = clip;
            }

            g.SmoothingMode = smoothing;
            return;
        }

        g.FillRectangle(NTThemeBrushes.Brush(content), ClientRectangle);
        if (_style == NTDialogStyle.Windows)
        {
            g.FillRectangle(NTThemeBrushes.Brush(band), 0, _bandTop, ClientSize.Width, ClientSize.Height - _bandTop);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color text = NTDialogs.ContentText;
        if (_iconImage is not null)
        {
            g.DrawImage(_iconImage, _iconBounds);
        }

        if (!_captionBounds.IsEmpty)
        {
            using Font captionFont = new(Font.FontFamily, Font.SizeInPoints * 1.2f, FontStyle.Bold);
            TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            if ((_options & MessageBoxOptions.RtlReading) != 0)
            {
                flags |= TextFormatFlags.RightToLeft | TextFormatFlags.Right;
            }

            TextRenderer.DrawText(g, _caption, captionFont, _captionBounds, text, flags);
        }

        TextRenderer.DrawText(g, _text, Font, _textBounds, text, TextFlags);
        base.OnPaint(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconImage?.Dispose();
            _iconImage = null;
        }

        base.Dispose(disposing);
    }
    // Accessibility: the caption and the text are drawn, not labels; screen readers get them as static texts before the
    // buttons, and the form as a dialog named by its caption (the native message box exposed the same).
    protected override AccessibleObject CreateAccessibilityInstance() => new NTMessageBoxAccessibleObject(this);

    private sealed class NTMessageBoxAccessibleObject(NTMessageBoxForm owner) : ControlAccessibleObject(owner)
    {
        private NTStaticTextAccessibleObject[]? _texts;

        private NTStaticTextAccessibleObject[] Texts => _texts ??=
        [
            new(owner, () => owner._caption, () => owner._captionBounds),
            new(owner, () => owner._text, () => owner._textBounds),
        ];

        public override AccessibleRole Role => owner.AccessibleRole == AccessibleRole.Default ? AccessibleRole.Dialog : owner.AccessibleRole;

        private int TextCount => owner._captionBounds.IsEmpty || string.IsNullOrEmpty(owner._caption) ? 1 : 2;

        public override int GetChildCount() => TextCount + Math.Max(0, base.GetChildCount());

        public override AccessibleObject? GetChild(int index)
        {
            int texts = TextCount;
            if (index >= 0 && index < texts)
            {
                return Texts[texts == 2 ? index : 1];
            }

            return base.GetChild(index - texts);
        }
    }

    private sealed class NTStaticTextAccessibleObject(Control owner, Func<string> text, Func<Rectangle> clientBounds) : NTItemAccessibleObject(owner)
    {
        public override string? Name => text();

        public override AccessibleRole Role => AccessibleRole.StaticText;

        public override AccessibleStates State => AccessibleStates.ReadOnly | (OwnerControl.Visible ? AccessibleStates.None : AccessibleStates.Invisible);

        protected override Rectangle ClientBounds => clientBounds();
    }
}
