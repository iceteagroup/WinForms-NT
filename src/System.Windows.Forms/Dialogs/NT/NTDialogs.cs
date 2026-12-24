// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>The look the managed dialogs follow, chosen by the theme's chrome metrics.</summary>
internal enum NTDialogStyle
{
    /// <summary>Windows 10/11: white content area, gray button band, buttons on the right.</summary>
    Windows,

    /// <summary>Windows 2000 classic: one gray surface, centered buttons.</summary>
    Classic,

    /// <summary>macOS (Aqua): one surface, buttons on the right with the default (OK) button rightmost.</summary>
    Mac,

    /// <summary>GNOME (libadwaita): centered text, buttons of equal width across the dialog.</summary>
    Gnome,
}

/// <summary>Shared helpers of the managed dialogs (message box, task dialog, common dialogs).</summary>
internal static class NTDialogs
{
    /// <summary>
    ///  Runs a system dialog (a file dialog, a message box of the platform) while the windows of the application are
    ///  disabled, as by a modal form.
    /// </summary>
    internal static async Task<T> RunSystemDialogAsync<T>(Func<Task<T>> show)
    {
        List<NTTopLevelWindow> blocked = [];
        foreach (NTTopLevelWindow window in NTWindowManager.Windows)
        {
            if (!window.ModalBlocked)
            {
                window.ModalBlocked = true;
                blocked.Add(window);
            }
        }

        try
        {
            return await show().ConfigureAwait(true);
        }
        finally
        {
            foreach (NTTopLevelWindow window in blocked)
            {
                window.ModalBlocked = false;
            }
        }
    }

    /// <summary>Screens narrower than this (logical pixels) get the compact (phone) layout.</summary>
    internal const int CompactScreenWidth = 600;

    /// <summary>
    ///  Makes the controls of a managed dialog measure and draw their text with GDI (<see cref="TextRenderer"/>), as the
    ///  native dialogs they replace, whatever the application's <see cref="Application.SetCompatibleTextRenderingDefault"/>:
    ///  <paramref name="root"/>, its children and the controls added to them later. Called at the start of the dialog's
    ///  constructor. With GDI+ (the default of the applications that do not call SetCompatibleTextRenderingDefault(false))
    ///  an AutoSize label is the GDI+ line plus 3 pixels (Everett's compatibility), 21 pixels with Segoe UI 9 pt, and the
    ///  labels of the font dialog, 18 pixels above their boxes and in front of them, covered their top border.
    /// </summary>
    internal static void UseGdiText(Control root)
    {
        switch (root)
        {
            case Label label:
                label.UseCompatibleTextRendering = false;
                break;
            case ButtonBase button:
                button.UseCompatibleTextRendering = false;
                break;
            case GroupBox group:
                group.UseCompatibleTextRendering = false;
                break;
            default:
                root.UseCompatibleTextRenderingInternal = false;
                break;
        }

        root.ControlAdded -= OnControlAddedToDialog;
        root.ControlAdded += OnControlAddedToDialog;
        foreach (Control child in root.Controls)
        {
            UseGdiText(child);
        }
    }

    private static void OnControlAddedToDialog(object? sender, ControlEventArgs e)
    {
        if (e.Control is { } control)
        {
            UseGdiText(control);
        }
    }

    /// <summary>The side margin of a dialog card on a phone.</summary>
    internal const int CompactMargin = 16;

    /// <summary>
    ///  The dialog style: the theme metric "Dialog.Style" (1 Windows, 2 classic, 3 macOS, 4 GNOME), or else the style
    ///  that goes with the chrome (the Material chrome uses the macOS layout: actions on the right, the default last).
    /// </summary>
    internal static NTDialogStyle Style
        => NTTheme.GetMetric("Dialog.Style", 0) switch
        {
            1 => NTDialogStyle.Windows,
            2 => NTDialogStyle.Classic,
            3 => NTDialogStyle.Mac,
            4 => NTDialogStyle.Gnome,
            _ => NTFormChrome.IsClassic ? NTDialogStyle.Classic
                : NTFormChrome.IsMac || NTFormChrome.IsMaterial ? NTDialogStyle.Mac
                : NTFormChrome.IsGnome ? NTDialogStyle.Gnome
                : NTDialogStyle.Windows,
        };

    /// <summary>The working area of the screen the dialog will be shown on (the owner's screen).</summary>
    internal static Rectangle GetWorkingArea(Control? owner)
    {
        if (owner is not null && !owner.IsDisposed && owner.IsHandleCreated)
        {
            return Screen.FromControl(owner).WorkingArea;
        }

        return Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
    }

    /// <summary>
    ///  Whether dialogs shown on <paramref name="workingArea"/> use the phone layout (a card over a scrim): on narrow
    ///  screens, and on the mobile platforms, which show every dialog full screen (a tablet too).
    /// </summary>
    internal static bool IsCompact(Rectangle workingArea)
        => workingArea.Width < CompactScreenWidth || (NTPlatform.IsInitialized && NTPlatform.Current.Name is "Android" or "iOS");

    /// <summary>The background of the content area (the white part of a Windows 10/11 dialog).</summary>
    internal static Color ContentBack
        => Style switch
        {
            NTDialogStyle.Windows => NTTheme.IsDark ? NTTheme.Get(KnownColor.Control) : NTTheme.Get(KnownColor.Window),
            _ => NTTheme.Get(KnownColor.Control),
        };

    /// <summary>The background of the button band (the gray part of a Windows 10/11 dialog).</summary>
    internal static Color BandBack
    {
        get
        {
            if (Style != NTDialogStyle.Windows)
            {
                return NTTheme.Get(KnownColor.Control);
            }

            Color control = NTTheme.Get(KnownColor.Control);
            if (!NTTheme.IsDark)
            {
                return control;
            }

            Color window = NTTheme.Get(KnownColor.Window);
            return Color.FromArgb((control.R + window.R) / 2, (control.G + window.G) / 2, (control.B + window.B) / 2);
        }
    }

    /// <summary>The text color of the content area.</summary>
    internal static Color ContentText => NTTheme.Get(Style == NTDialogStyle.Windows && !NTTheme.IsDark ? KnownColor.WindowText : KnownColor.ControlText);

    /// <summary>The color of a separator line between parts of a dialog.</summary>
    internal static Color Separator => NTTheme.Get(NTTheme.IsDark ? KnownColor.ControlDarkDark : KnownColor.ControlLight);

    /// <summary>Whether the dialogs are drawn flat: in every theme but the classic one, with its 3D edges.</summary>
    internal static bool IsFlat => Style != NTDialogStyle.Classic;

    /// <summary>The size grip of a dialog that can be sized: the classic theme's; the flat windows are sized by their borders.</summary>
    internal static SizeGripStyle SizeGrip => IsFlat ? SizeGripStyle.Hide : SizeGripStyle.Show;

    /// <summary>The thin line of the flat dialogs, around a color or a sample and after a group's caption.</summary>
    internal static Color SoftLine
        => SystemInformation.HighContrast ? NTTheme.Get(KnownColor.ControlText) : Color.FromArgb(NTTheme.IsDark ? 80 : 60, NTTheme.Get(KnownColor.ControlText));

    /// <summary>Draws a color of a flat dialog: a rounded box with a thin line around it.</summary>
    internal static void DrawSwatch(Graphics g, Rectangle bounds, Color color, int radius)
    {
        // A system color is the theme's.
        using SolidBrush brush = new(color.IsSystemColor ? NTTheme.Get(color.ToKnownColor()) : color);
        DrawRounded(g, bounds, radius, brush, SoftLine);
    }

    /// <summary>Draws the ring around the color that is chosen (in the accent color) or that has the focus.</summary>
    internal static void DrawSwatchRing(Graphics g, Rectangle bounds, int radius, Color color, int width)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using Pen pen = new(color, width);
        float half = width / 2f;
        g.DrawRoundedRectangle(pen, new RectangleF(bounds.X + half - 0.5f, bounds.Y + half - 0.5f, bounds.Width - width, bounds.Height - width), new SizeF(2 * radius, 2 * radius));
        g.SmoothingMode = smoothing;
    }

    /// <summary>Draws a rounded box: its inside, if any, and its line of one pixel.</summary>
    internal static void DrawRounded(Graphics g, Rectangle bounds, int radius, Brush? fill, Color line)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle box = new(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        Size corner = new(2 * radius, 2 * radius);
        if (fill is not null)
        {
            g.FillRoundedRectangle(fill, box, corner);
        }

        using Pen pen = new(line);
        g.DrawRoundedRectangle(pen, box, corner);
        g.SmoothingMode = smoothing;
    }

    /// <summary>The color of the scrim behind a dialog card on a phone.</summary>
    internal static Color Scrim => Color.FromArgb(NTTheme.IsDark ? 140 : 100, 0, 0, 0);

    /// <summary>The image of a message box icon (SystemIcons) at <paramref name="size"/>, or <see langword="null"/>.</summary>
    internal static Bitmap? GetMessageIcon(MessageBoxIcon icon, int size)
    {
        Icon? source = icon switch
        {
            MessageBoxIcon.Hand => SystemIcons.Error,
            MessageBoxIcon.Question => SystemIcons.Question,
            MessageBoxIcon.Exclamation => SystemIcons.Warning,
            MessageBoxIcon.Asterisk => SystemIcons.Information,
            _ => null,
        };

        if (source is null)
        {
            return null;
        }

        using Icon sized = new(source, size, size);
        Bitmap bitmap = sized.ToBitmap();
        if (bitmap.Width != size || bitmap.Height != size)
        {
            Bitmap scaled = new(bitmap, size, size);
            bitmap.Dispose();
            bitmap = scaled;
        }

        return bitmap;
    }

    /// <summary>Resolves the owner of a dialog: a control's top-level control, a window handle, or the active form.</summary>
    internal static Control? ResolveOwner(IWin32Window? owner)
    {
        Control? control = owner as Control;
        if (control is null && owner is not null)
        {
#pragma warning disable WFNT0001 // Handles are managed identifiers in WinForms-NT.
            control = Control.FromHandle(owner.Handle);
#pragma warning restore WFNT0001
        }

        control ??= Form.ActiveForm;
        return control is null || control.IsDisposed ? null : control.TopLevelControlInternal ?? control;
    }

    /// <summary>Removes the mnemonic ampersands of a button text (single '&amp;' removed, '&amp;&amp;' kept as one).</summary>
    internal static string StripMnemonic(string text)
    {
        System.Text.StringBuilder builder = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '&')
            {
                if (i + 1 < text.Length && text[i + 1] == '&')
                {
                    builder.Append('&');
                    i++;
                }

                continue;
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }

    /// <summary>Paints a text with the theme colors through TextRenderer.</summary>
    internal static void DrawText(Graphics g, string text, Font font, Rectangle bounds, Color color, TextFormatFlags flags)
        => TextRenderer.DrawText(g, text, font, bounds, color, flags);
}
