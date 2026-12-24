// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Design;

/// <summary>
///  What the editors of the library share, so that they look alike: the measures of a dialog (margin, gap, the size
///  of OK and Cancel), its frame, and the colors of a drop-down. All in logical units; the platform scales them.
/// </summary>
internal static class NTEditorUI
{
    /// <summary>The space between a dialog's edge and its content.</summary>
    public const int Margin = 12;

    /// <summary>The space between two controls (Classic's dialogs: 3 around each control).</summary>
    public const int Gap = 6;

    /// <summary>OK, Cancel and the other buttons of a dialog: Classic's 75 by 23.</summary>
    public const int ButtonWidth = 75;
    public const int ButtonHeight = 23;

    /// <summary>The height of a one-line label above a field.</summary>
    public const int LabelHeight = 20;

    /// <summary>The height of a one-line field (a text box, a number box), and of the label on its left.</summary>
    public const int FieldHeight = 23;

    /// <summary>
    ///  The frame of an editor's dialog, as Classic's: a title, a client size, no icon, no task bar button and only
    ///  the close box (a dialog that can be sized has no maximize box either, and no size grip: it is sized by its
    ///  borders), centered on its owner.
    /// </summary>
    public static void Dialog(Form form, string title, Size clientSize, bool sizable = false)
    {
        form.Text = title;
        form.ClientSize = clientSize;
        form.FormBorderStyle = sizable ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog;
        form.MinimizeBox = false;
        form.MaximizeBox = false;
        form.ShowIcon = false;
        form.ShowInTaskbar = false;
        form.StartPosition = FormStartPosition.CenterParent;
        if (sizable)
        {
            form.MinimumSize = form.Size;
            form.SizeGripStyle = SizeGripStyle.Hide;
        }
    }

    /// <summary>
    ///  Adds OK and Cancel at the bottom right of <paramref name="form"/> (anchored there), as the accept and cancel
    ///  buttons. Called last, so that they are last in the tab order.
    /// </summary>
    public static (Button Ok, Button Cancel) OkCancel(Form form)
    {
        Size client = form.ClientSize;
        int top = client.Height - Margin - ButtonHeight;
        Button ok = new()
        {
            Text = SR.NTCollectionEditor_OK,
            Name = "ok",
            DialogResult = DialogResult.OK,
            Bounds = new Rectangle(client.Width - Margin - ButtonWidth - Gap - ButtonWidth, top, ButtonWidth, ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        Button cancel = new()
        {
            Text = SR.NTCollectionEditor_Cancel,
            Name = "cancel",
            DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(client.Width - Margin - ButtonWidth, top, ButtonWidth, ButtonHeight),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        form.Controls.Add(ok);
        form.Controls.Add(cancel);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return (ok, cancel);
    }

    /// <summary>A button of a dialog with a name (for tests and accessibility) and what a click does.</summary>
    public static Button Button(string name, string text, Rectangle bounds, Action click)
    {
        Button button = new() { Name = name, Text = text, Bounds = bounds };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The pictures of the buttons that have no text.</summary>
    public enum Glyph
    {
        Up,
        Down,
        Delete,
        Left,
        Right,
    }

    /// <summary>
    ///  A button with a picture instead of a text (move up, move down, delete, promote, demote), as Classic's dialogs have beside a
    ///  list: a thin line arrow or cross drawn in the color of the text, gray while the button is disabled. Its name for a
    ///  screen reader is <paramref name="accessibleName"/>.
    /// </summary>
    public static Button GlyphButton(string name, Glyph glyph, string accessibleName, Rectangle bounds, Action click)
    {
        Button button = Button(name, "", bounds, click);
        button.AccessibleName = accessibleName;
        button.Paint += (_, e) => DrawGlyph(e.Graphics, glyph, button.ClientRectangle, button.Enabled ? button.ForeColor : SystemColors.GrayText);
        button.EnabledChanged += (_, _) => button.Invalidate();
        return button;
    }

    private static void DrawGlyph(Graphics g, Glyph glyph, Rectangle bounds, Color color)
    {
        float x = bounds.X + bounds.Width / 2f;
        float y = bounds.Y + bounds.Height / 2f;
        System.Drawing.Drawing2D.SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        try
        {
            using Pen pen = new(color, 1.3f)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round,
                LineJoin = System.Drawing.Drawing2D.LineJoin.Round,
            };
            if (glyph == Glyph.Delete)
            {
                g.DrawLine(pen, x - 4, y - 4, x + 4, y + 4);
                g.DrawLine(pen, x - 4, y + 4, x + 4, y - 4);
                return;
            }

            // A thin line arrow in a box of 10: a shaft and an open head, as Visual Studio's and VS Code's icons.
            (float dx, float dy) = glyph switch
            {
                Glyph.Up => (0f, -1f),
                Glyph.Down => (0f, 1f),
                Glyph.Left => (-1f, 0f),
                _ => (1f, 0f),
            };
            PointF tip = new(x + 5 * dx, y + 5 * dy);
            g.DrawLine(pen, new PointF(x - 5 * dx, y - 5 * dy), tip);
            g.DrawLines(pen, [new PointF(x + dx - 4 * dy, y + dy - 4 * dx), tip, new PointF(x + dx + 4 * dy, y + dy + 4 * dx)]);
        }
        finally
        {
            g.SmoothingMode = smoothing;
        }
    }

    /// <summary>A one-line label above a field.</summary>
    public static Label Label(string text, int x, int y, int width)
        => new() { Text = text, Bounds = new Rectangle(x, y, width, LabelHeight), TextAlign = ContentAlignment.MiddleLeft };

    /// <summary>
    ///  A label on the left of a one-line field: as high as the field and centered, so that both texts are on one
    ///  line. Its access key moves the focus to the field, which follows it in the tab order.
    /// </summary>
    public static Label FieldLabel(string text, int x, int y, int width)
        => new() { Text = text, Bounds = new Rectangle(x, y, width, FieldHeight), TextAlign = ContentAlignment.MiddleLeft };

    /// <summary>A text without its access key mark: "&amp;Top" is "Top", "Add(&amp;A)..." is "Add...".</summary>
    public static string Plain(string text)
    {
        int open = text.IndexOf("(&", StringComparison.Ordinal);
        if (open >= 0 && open + 3 < text.Length && text[open + 3] == ')')
        {
            text = text.Remove(open, 4);
        }

        return text.Replace("&&", "\u0001").Replace("&", "").Replace('\u0001', '&');
    }

    /// <summary>
    ///  The window a dialog of an editor is shown over: the one the host names (<see cref="IUIService"/>), else the
    ///  active form.
    /// </summary>
    public static IWin32Window? Owner(IServiceProvider? provider)
        => (provider?.GetService(typeof(IUIService)) as IUIService)?.GetDialogOwnerWindow() ?? Form.ActiveForm;

    /// <summary>
    ///  The width a button needs for <paramref name="text"/>, at least <paramref name="minimum"/>: a translation is
    ///  often longer than the English text the layout was drawn for.
    /// </summary>
    public static int ButtonWidthFor(string text, int minimum = ButtonWidth)
        => Math.Max(minimum, TextRenderer.MeasureText(text, Control.DefaultFont).Width + 24);

    /// <summary>The width the widest of the label texts needs, at least <paramref name="minimum"/>.</summary>
    public static int LabelWidthFor(int minimum, params string[] texts)
        => Math.Max(minimum, texts.Max(text => TextRenderer.MeasureText(text, Control.DefaultFont).Width) + 6);

    /// <summary>The editor service of <paramref name="provider"/>, if it has one.</summary>
    public static IWindowsFormsEditorService? Service(IServiceProvider? provider)
        => provider?.GetService(typeof(IWindowsFormsEditorService)) as IWindowsFormsEditorService;

    /// <summary>
    ///  Draws the frame of the part of a drawn drop-down that has the keyboard focus: a dotted rectangle, only when
    ///  the control is focused.
    /// </summary>
    public static void FocusFrame(Graphics graphics, Control control, Rectangle bounds)
    {
        if (control.Focused)
        {
            ControlPaint.DrawFocusRectangle(graphics, bounds);
        }
    }
}

/// <summary>
///  The base of a drop-down with several inputs (check boxes, a list, a text box): the value is taken when the
///  drop-down closes, Enter closes it, and Escape closes it and marks it canceled, so that the editor keeps the old
///  value. A drop-down of one click (anchor, dock, a list) does not need it.
/// </summary>
internal abstract class NTEditorDropDown : UserControl
{
    private readonly IWindowsFormsEditorService? _service;

    protected NTEditorDropDown(IWindowsFormsEditorService? service)
    {
        _service = service;
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;
        AutoScaleMode = AutoScaleMode.None;
    }

    /// <summary>Escape was pressed: the editor returns the value it was given.</summary>
    public bool Canceled { get; private set; }

    /// <summary>Closes the drop-down and keeps what it shows.</summary>
    internal void Accept()
    {
        Canceled = false;
        _service?.CloseDropDown();
    }

    /// <summary>Closes the drop-down and drops what it shows.</summary>
    internal void Cancel()
    {
        Canceled = true;
        _service?.CloseDropDown();
    }

    /// <summary>
    ///  The focus enters the drop-down: it goes to the control the drop-down chose (<see cref="ContainerControl.ActiveControl"/>:
    ///  the list of keys, the top bar), not to the first one in the tab order.
    /// </summary>
    protected override void Select(bool directed, bool forward)
        => base.Select(directed && ActiveControl is null, forward);

    protected override bool ProcessDialogKey(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                Cancel();
                return true;
            case Keys.Enter when FocusedButton() is { } button:
                // Enter on a button presses it (Reset resets), as in a dialog; it does not close the drop-down.
                button.PerformClick();
                return true;
            case Keys.Enter:
                Accept();
                return true;
        }

        return base.ProcessDialogKey(keyData);
    }

    private Button? FocusedButton()
    {
        Control? control = ActiveControl;
        while (control is ContainerControl { ActiveControl: { } inner })
        {
            control = inner;
        }

        return control as Button is { Focused: true } button ? button : null;
    }
}
