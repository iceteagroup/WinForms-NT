// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  The managed non-client area of forms: border, caption, icon, title and caption buttons, drawn with the
///  Windows 10/11 look and the Windows 10/11 metrics (so that the relation between <see cref="Form.Size"/> and
///  <see cref="Form.ClientSize"/> is the same as on Windows). Like Windows, sizable forms have an invisible resize
///  margin outside their 1 pixel visible border: the platform surface is transparent there.
/// </summary>
internal static class NTFormChrome
{
    private static Font? s_captionFont;
    private static Font? s_boldCaptionFont;

    /// <summary>
    ///  Whether the theme asks for the classic chrome (metric "Window.Classic"): a raised 3D frame painted over the
    ///  whole window (the resize margin is visible), a gradient caption bar and 3D caption buttons. The metrics stay
    ///  those of Windows 10, so <see cref="Form.ClientSize"/> does not depend on the theme.
    /// </summary>
    internal static bool IsClassic => NTTheme.GetMetric("Window.Classic", 0) != 0;

    /// <summary>
    ///  Whether the theme asks for the macOS chrome (metric "Window.Mac"): traffic light buttons on the left
    ///  (close, minimize, zoom), a centered title, no icon and rounded window corners ("Window.CornerRadius").
    ///  The metrics stay those of Windows 10.
    /// </summary>
    internal static bool IsMac => NTTheme.GetMetric("Window.Mac", 0) != 0;

    /// <summary>
    ///  Whether the theme asks for the GNOME (libadwaita) chrome (metric "Window.Gnome"): round gray buttons on the
    ///  right, a centered bold title, no icon. The metrics stay those of Windows 10.
    /// </summary>
    internal static bool IsGnome => NTTheme.GetMetric("Window.Gnome", 0) != 0;

    /// <summary>
    ///  Whether the theme asks for the Material Design 3 chrome (metric "Window.Material"): a flat surface caption
    ///  with the title on the left (no icon) and round icon buttons on the right whose state layer (palette names
    ///  <c>Window.Material.*</c>) only shows on hover and press. The metrics stay those of Windows 10.
    /// </summary>
    internal static bool IsMaterial => NTTheme.GetMetric("Window.Material", 0) != 0;

    private const int GnomeButtonDiameter = 24;
    private const int GnomeButtonPitch = 34;

    private const int MaterialButtonDiameter = 26;
    private const int MaterialButtonPitch = 32;

    private const int MacButtonDiameter = 12;
    private const int MacButtonPitch = 20;

    /// <summary>The default caption button width (theme metric "Window.CaptionButtonWidth").</summary>
    internal const int CaptionButtonWidth = 46;

    /// <summary>The default caption button width of tool windows (theme metric "Window.ToolCaptionButtonWidth").</summary>
    internal const int ToolCaptionButtonWidth = 30;

    // ---------------------------------------------------------------------------------------------------------
    // Metrics: theme data (NTTheme.GetMetric), with the Windows 10 values as defaults. See docs/THEMES.md.
    // ---------------------------------------------------------------------------------------------------------

    private static int Metric(string name, int fallback) => NTTheme.GetMetric(name, fallback);

    /// <summary>The width of the visible border (metric "Window.BorderWidth", 1).</summary>
    internal static int GetBorderWidth(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        return form.NTFrameStyle == FormBorderStyle.None ? 0 : Math.Max(0, Metric("Window.BorderWidth", 1));
    }

    /// <summary>
    ///  The caption button width (metrics "Window.CaptionButtonWidth" 46, "Window.ToolCaptionButtonWidth" 30,
    ///  "Window.MinimizedCaptionButtonWidth" 28: the three buttons of a minimized MDI child leave room for its icon and
    ///  a few letters of its title in 160 pixels).
    /// </summary>
    internal static int GetCaptionButtonWidth(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        return IsToolWindow(form) ? Metric("Window.ToolCaptionButtonWidth", ToolCaptionButtonWidth)
            : IsMinimizedMdiChild(form) ? Metric("Window.MinimizedCaptionButtonWidth", 28)
            : Metric("Window.CaptionButtonWidth", CaptionButtonWidth);
    }

    /// <summary>
    ///  Whether the form is a minimized MDI child of the Windows mode: a caption bar without client area or resize
    ///  margin (<see cref="GetMinimizedMdiChildSize"/>), placed by <see cref="MdiClient.NTArrangeMinimized"/>.
    /// </summary>
    internal static bool IsMinimizedMdiChild(Form form)
        => form.WindowState == FormWindowState.Minimized && !form.TopLevel && form.IsMdiChild && !form.NTIsMdiTab;

    /// <summary>
    ///  The size of a minimized MDI child: <see cref="SystemInformation.MinimizedWindowSize"/> wide (160), the caption
    ///  and its border high (32 with the windows11 metrics, as the minimized MDI children of Windows show the caption).
    /// </summary>
    internal static Size GetMinimizedMdiChildSize(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        int border = form.NTFrameStyle == FormBorderStyle.None ? 0 : Math.Max(0, Metric("Window.BorderWidth", 1));
        int caption = Math.Max(0, IsToolWindow(form) ? Metric("Window.ToolCaptionHeight", Metric("Window.CaptionHeight", 30)) : Metric("Window.MdiChildCaptionHeight", Metric("Window.CaptionHeight", 30)));
        if (IsClassic)
        {
            // The classic chrome: the caption inside a 3D frame of 2 pixels (GetCaptionRectangle).
            border = Math.Max(border, 2);
        }

        return new Size(SystemInformation.MinimizedWindowSize.Width, caption + 2 * border);
    }

    /// <summary>The glyph of the minimize button: restore on a minimized MDI child.</summary>
    private static CaptionButton MinimizeGlyph(Form form) => IsMinimizedMdiChild(form) ? CaptionButton.Restore : CaptionButton.Minimize;

    /// <summary>The size of the caption button glyphs (metrics "Window.CaptionButtonGlyphSize" 10, "Window.ToolCaptionButtonGlyphSize" 8).</summary>
    internal static int GetCaptionGlyphSize(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        return IsToolWindow(form) ? Metric("Window.ToolCaptionButtonGlyphSize", 8) : Metric("Window.CaptionButtonGlyphSize", 10);
    }

    private static readonly Dictionary<string, Font> s_titleFonts = [];

    /// <summary>
    ///  The title font: the theme font "Window.Title" ("Family, 9pt[, Bold]"; "Segoe UI" falls back to Selawik), or the
    ///  caption font of the platform (Segoe UI 9 pt).
    /// </summary>
    internal static Font GetTitleFont(bool bold = false)
    {
        string? spec = NTTheme.Current.GetFontSpec("Window.Title");
        if (string.IsNullOrWhiteSpace(spec))
        {
            return bold ? s_boldCaptionFont ??= new Font(s_captionFont ??= NTFonts.CreateCaptionFont(), FontStyle.Bold) : s_captionFont ??= NTFonts.CreateCaptionFont();
        }

        string key = bold ? spec + "|bold" : spec;
        lock (s_titleFonts)
        {
            if (s_titleFonts.TryGetValue(key, out Font? cached))
            {
                return cached;
            }

            Font font;
            try
            {
                string[] parts = spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                float points = 9f;
                FontStyle style = bold ? FontStyle.Bold : FontStyle.Regular;
                foreach (string part in parts.AsSpan(1))
                {
                    if (part.EndsWith("px", StringComparison.OrdinalIgnoreCase))
                    {
                        points = float.Parse(part[..^2], Globalization.CultureInfo.InvariantCulture) * 72f / 96f;
                    }
                    else if (part.EndsWith("pt", StringComparison.OrdinalIgnoreCase))
                    {
                        points = float.Parse(part[..^2], Globalization.CultureInfo.InvariantCulture);
                    }
                    else if (Enum.TryParse(part, true, out FontStyle s))
                    {
                        style |= s;
                    }
                }

                font = NTFonts.Substitute(new Font(parts.Length > 0 ? parts[0] : "Segoe UI", points, style, GraphicsUnit.Point));
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
            {
                font = s_captionFont ??= NTFonts.CreateCaptionFont();
            }

            s_titleFonts[key] = font;
            return font;
        }
    }

    internal enum Part
    {
        None,
        Caption,
        Icon,
        Close,
        Maximize,
        Minimize,
        Help,
    }

    /// <summary>The invisible resize margin outside the visible border, per border style.</summary>
    /// <remarks>
    ///  Metrics "Window.ResizeMargin" (7), "Window.ResizeMarginMaximized" (8: the border Windows places outside the
    ///  monitor) and "Window.FixedMargin" (2, fixed borders).
    /// </remarks>
    internal static int GetInvisibleMargin(Form form) => GetInvisibleMargin(form, IsMaximizedTopLevel(form));

    private static int GetInvisibleMargin(Form form, bool maximized)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        return IsMinimizedMdiChild(form) ? 0 : Math.Max(0, form.NTFrameStyle switch
        {
            FormBorderStyle.None => 0,
            FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow => maximized
                ? Metric("Window.ResizeMarginMaximized", 8)
                : Metric("Window.ResizeMargin", 7),
            _ => Metric("Window.FixedMargin", 2),
        });
    }

    /// <summary>
    ///  The invisible margin of a top-level form in device pixels of its surface at <paramref name="scale"/>, the form
    ///  having <paramref name="size"/> logical units and being <paramref name="maximized"/> or not (its theme as it is):
    ///  the bands between the edges of the surface and the visible frame, exactly the transparent pixels
    ///  <see cref="PaintOverlay"/> and the chrome overlay clear (<see cref="GetFrameDevice(Form, NTPixelGrid, bool, Size, bool)"/>;
    ///  at 1.25, 1.5 and 1.75 the right and bottom bands depend on the size by a pixel), and for a maximized window the
    ///  margin outside the monitor on the four sides (painted by the classic chrome). Platforms whose windows must cover
    ///  the visible frame only (Win32: what Windows reports as the window, for captures, Snap and thumbnails) place them
    ///  with it; the state is theirs (the native window of a form shown maximized is normal until it is shown). Empty
    ///  without a margin: no border, the classic chrome of a window that is not maximized (it paints its margin), forms
    ///  that are not top-level.
    /// </summary>
    internal static Padding GetInvisibleMarginDevice(Form form, Size size, float scale, bool maximized)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (!form.TopLevel || form.NTFrameStyle == FormBorderStyle.None || IsMinimizedMdiChild(form) || IsClassic && !maximized)
        {
            return Padding.Empty;
        }

        scale = float.IsFinite(scale) && scale > 0.01f ? scale : 1f;
        size = new Size(Math.Max(1, size.Width), Math.Max(1, size.Height));
        Rectangle frame = GetFrameDevice(form, NTPixelGrid.ForScale(scale), mirrored: ChromeOf(form) is not null && form.NTIsMirrored, size, maximized);
        Size device = NTTopLevelWindow.ToDeviceSize(size, scale);
        if (frame.Width <= 0 || frame.Height <= 0)
        {
            return Padding.Empty;
        }

        return new Padding(
            Math.Clamp(frame.Left, 0, device.Width),
            Math.Clamp(frame.Top, 0, device.Height),
            Math.Clamp(device.Width - frame.Right, 0, device.Width),
            Math.Clamp(device.Height - frame.Bottom, 0, device.Height));
    }

    internal static bool HasCaption(Form form)
        => form.NTFrameStyle != FormBorderStyle.None && (form.ControlBox || !string.IsNullOrEmpty(form.Text) || form.IsMdiChild);

    internal static bool IsToolWindow(Form form) => form.NTFrameStyle is FormBorderStyle.FixedToolWindow or FormBorderStyle.SizableToolWindow;

    internal static int GetCaptionHeight(Form form) => HasCaption(form) ? GetThemeCaptionHeight(form) : 0;

    /// <summary>The caption height of the theme for the form, whether it has a caption or not (a chrome draws its buttons there).</summary>
    internal static int GetThemeCaptionHeight(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        // Windows 10: SM_CYCAPTION (23) + SM_CYSIZEFRAME (4) + SM_CXPADDEDBORDER (4) - 1 visible border pixel.
        int caption = Metric("Window.CaptionHeight", 23 + 7);
        if (IsToolWindow(form))
        {
            caption = Metric("Window.ToolCaptionHeight", caption);
        }
        else if (!form.TopLevel && form.IsMdiChild)
        {
            caption = Metric("Window.MdiChildCaptionHeight", caption);
        }
        else if (form.WindowState == FormWindowState.Maximized && form.TopLevel)
        {
            caption = MaximizedWindowsCaption(form, Metric("Window.MaximizedCaptionHeight", caption));
        }

        return Math.Max(0, caption);
    }

    /// <summary>
    ///  The caption of a maximized form whose theme's title bar is Windows' (<c>Window.WindowsCaptionScaling</c>: 1) at
    ///  the form's scale. Windows rounds the parts of its title bar to device pixels one by one (SM_CYCAPTION =
    ///  round(22 s) + 1, SM_CYSIZEFRAME = 3 + round(s), SM_CXPADDEDBORDER = round(4 s), halves up), and places a maximized
    ///  window its frame above the working area: at 125 % the client area starts 29 device pixels below the top of the
    ///  working area, which the theme's caption scaled put at 30. At 100 % it is the theme's caption.
    ///  A normal window keeps the theme's caption at every scale: its client size must not change when it moves to a
    ///  monitor of another scale (DpiChangeTests), and Windows' heights are not whole logical pixels there (38 device
    ///  pixels are 30.4 at 125 %). A maximized window's size is the monitor's anyway.
    /// </summary>
    private static int MaximizedWindowsCaption(Form form, int caption)
    {
        float s = form.NTOwnWindow?.DeviceScale ?? 1f;
        if (s == 1f || Metric("Window.WindowsCaptionScaling", 0) == 0)
        {
            return caption;
        }

        static int Round(float value) => (int)MathF.Floor(value + 0.5f);
        int title = Round(22 * s) + 1;
        int frame = 3 + Round(s) + Round(4 * s);

        // The surface starts the frame above the working area (9 device pixels at 125 %, not the theme's margin of 8
        // scaled): the caption puts the client area SM_CYCAPTION below the working area.
        int top = (int)MathF.Round((frame + title) / s);
        return Math.Max(0, top - GetBorderWidth(form) - GetInvisibleMargin(form, maximized: true));
    }

    /// <summary>The whole non-client area of the form (except scroll bars): with a <see cref="WindowChrome"/>, only what it keeps.</summary>
    internal static Padding GetPadding(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        return ChromeOf(form) is { } chrome ? GetChromePadding(form, chrome) : GetThemePadding(form);
    }

    /// <summary>The non-client area of the themed frame (caption and borders).</summary>
    internal static Padding GetThemePadding(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (form.NTFrameStyle == FormBorderStyle.None)
        {
            return Padding.Empty;
        }

        if (IsMinimizedMdiChild(form) && HasCaption(form))
        {
            // A caption bar: the caption between borders, no client area (GetMinimizedMdiChildSize).
            int edge = (GetMinimizedMdiChildSize(form).Height - GetCaptionHeight(form)) / 2;
            return new Padding(edge, GetCaptionHeight(form) + edge, edge, edge);
        }

        int margin = GetInvisibleMargin(form);
        int width = GetBorderWidth(form);
        int border = margin + width;
        int top = HasCaption(form) ? GetCaptionHeight(form) + width : border;
        if (form.WindowState == FormWindowState.Maximized && form.TopLevel)
        {
            top += margin;
        }

        return new Padding(border, top, border, border);
    }

    /// <summary>The visible frame: the bounds minus the invisible margin.</summary>
    internal static Rectangle GetFrame(Form form) => GetFrame(form, form.Size, IsMaximizedTopLevel(form));

    /// <summary>The visible frame of <paramref name="form"/> if it had <paramref name="size"/> and were <paramref name="maximized"/> or not (its theme as it is).</summary>
    internal static Rectangle GetFrame(Form form, Size size, bool maximized)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        int margin = GetInvisibleMargin(form, maximized);
        Rectangle frame = new(margin, 0, size.Width - 2 * margin, size.Height - margin);
        if (maximized)
        {
            frame.Y = margin;
            frame.Height -= margin;
        }

        return frame;
    }

    internal static Rectangle GetCaptionRectangle(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        Rectangle frame = GetFrame(form);
        if (IsClassic && HasCaption(form))
        {
            // The caption bar inside the 3D frame, down to one pixel above the client area.
            Padding nc = GetThemePadding(form);
            int inset = Math.Clamp(nc.Left - 1, 2, 4);
            int y = Math.Max(inset, frame.Y + 1);
            return new Rectangle(inset, y, form.Width - 2 * inset, Math.Max(0, nc.Top - 1 - y));
        }

        int width = GetBorderWidth(form);
        return new Rectangle(frame.X + width, frame.Y + width, frame.Width - 2 * width, ChromeOf(form) is null ? GetCaptionHeight(form) : GetThemeCaptionHeight(form));
    }

    /// <summary>
    ///  The visible frame (<see cref="GetFrame"/>) on whole device pixels of <paramref name="grid"/>. The themed frame,
    ///  and the edges a chrome keeps non-client (<see cref="WindowChrome.NonClientFrameEdges"/>), round each edge to the
    ///  nearest pixel boundary: the border then touches the client area inside it. An edge the content of a chrome
    ///  covers is snapped as the clip of the client area is (the pixels whose centers are inside,
    ///  <see cref="NTPixelGrid.ToDeviceByCenters"/>): the frame interior is exactly the pixels the content paints, so at
    ///  1.25, 1.5 and 1.75 the content does not leak one pixel outside the border (an edge at 10.5 device pixels was
    ///  rounded to 11 while the client clip covered pixel 10) and the border drawn over it is not clipped away.
    ///  <paramref name="mirrored"/>: <paramref name="grid"/> is the physical surface of a right-to-left form (the kept
    ///  left edge is on the right).
    /// </summary>
    internal static Rectangle GetFrameDevice(Form form, NTPixelGrid grid, bool mirrored) => GetFrameDevice(form, grid, mirrored, form.Size, IsMaximizedTopLevel(form));

    /// <summary><see cref="GetFrameDevice(Form, NTPixelGrid, bool)"/> for the form at <paramref name="size"/>, <paramref name="maximized"/> or not.</summary>
    internal static Rectangle GetFrameDevice(Form form, NTPixelGrid grid, bool mirrored, Size size, bool maximized)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        Rectangle frame = GetFrame(form, size, maximized);
        Rectangle round = grid.ToDevice(grid.Snap(frame));
        if (ChromeOf(form) is not { } chrome || form.NTFrameStyle == FormBorderStyle.None || IsMinimizedMdiChild(form))
        {
            return round;
        }

        Rectangle centers = grid.ToDeviceByCenters(frame);
        NonClientFrameEdges kept = chrome.NonClientFrameEdges;
        bool Kept(NonClientFrameEdges edge) => (kept & edge) != 0;
        bool keptLeft = Kept(mirrored ? NonClientFrameEdges.Right : NonClientFrameEdges.Left);
        bool keptRight = Kept(mirrored ? NonClientFrameEdges.Left : NonClientFrameEdges.Right);
        return Rectangle.FromLTRB(
            keptLeft ? round.Left : centers.Left,
            Kept(NonClientFrameEdges.Top) ? round.Top : centers.Top,
            keptRight ? round.Right : centers.Right,
            Kept(NonClientFrameEdges.Bottom) ? round.Bottom : centers.Bottom);
    }

    /// <summary>Makes the device pixels of <paramref name="windowDevice"/> outside <paramref name="frameDevice"/> transparent (the invisible margin).</summary>
    private static void ClearOutsideFrame(Graphics g, NTPixelGrid grid, RectangleF windowDevice, RectangleF frameDevice)
    {
        if (frameDevice == windowDevice)
        {
            return;
        }

        CompositingMode compositing = g.CompositingMode;
        g.CompositingMode = CompositingMode.SourceCopy;
        using (SolidBrush clear = new(Color.FromArgb(0, 0, 0, 0)))
        {
            grid.FillDevice(g, clear, RectangleF.FromLTRB(windowDevice.Left, windowDevice.Top, windowDevice.Right, frameDevice.Top));
            grid.FillDevice(g, clear, RectangleF.FromLTRB(windowDevice.Left, frameDevice.Bottom, windowDevice.Right, windowDevice.Bottom));
            grid.FillDevice(g, clear, RectangleF.FromLTRB(windowDevice.Left, frameDevice.Top, frameDevice.Left, frameDevice.Bottom));
            grid.FillDevice(g, clear, RectangleF.FromLTRB(frameDevice.Right, frameDevice.Top, windowDevice.Right, frameDevice.Bottom));
        }

        g.CompositingMode = compositing;
    }

    private static bool ShowsMinMax(Form form)
        => form.ControlBox && !IsToolWindow(form) && (form.MinimizeBox || form.MaximizeBox);

    /// <summary>The caption buttons from right to left, with their bounds.</summary>
    internal static List<(Part Part, Rectangle Bounds)> GetButtons(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        List<(Part, Rectangle)> buttons = [];
        if (ChromeOf(form) is { } chrome ? !ShowsChromeButtons(form, chrome) : !HasCaption(form) || !form.ControlBox)
        {
            return buttons;
        }

        Rectangle caption = GetCaptionRectangle(form);
        if (IsMac)
        {
            // Left to right: close, minimize, zoom. The hit area is the pitch, the whole caption height.
            int left = caption.X + 8 + MacButtonDiameter / 2 - MacButtonPitch / 2;
            buttons.Add((Part.Close, new Rectangle(left, caption.Y, MacButtonPitch, caption.Height)));
            if (ShowsMinMax(form))
            {
                buttons.Add((Part.Minimize, new Rectangle(left + MacButtonPitch, caption.Y, MacButtonPitch, caption.Height)));
                buttons.Add((Part.Maximize, new Rectangle(left + 2 * MacButtonPitch, caption.Y, MacButtonPitch, caption.Height)));
            }

            return buttons;
        }

        if (IsGnome || IsMaterial)
        {
            // Right to left: close, maximize, minimize.
            int pitch = IsMaterial ? MaterialButtonPitch : GnomeButtonPitch;
            int right = caption.Right - 4;
            void AddGnome(Part part)
            {
                right -= pitch;
                buttons.Add((part, new Rectangle(right, caption.Y, pitch, caption.Height)));
            }

            AddGnome(Part.Close);
            if (ShowsMinMax(form))
            {
                AddGnome(Part.Maximize);
                AddGnome(Part.Minimize);
            }

            return buttons;
        }

        bool classic = IsClassic;
        int width = classic ? NTTheme.GetMetric("Window.CaptionButtonWidth", 16) - (IsToolWindow(form) ? 4 : 0)
            : GetCaptionButtonWidth(form);

        // Metric "Window.CaptionButtonHeight": 0 (default) fills the caption; the classic chrome centers its own.
        int height = classic ? caption.Height : Metric("Window.CaptionButtonHeight", 0) is > 0 and var h ? Math.Min(h, caption.Height) : caption.Height;
        int x = classic ? caption.Right - 2 : caption.Right;
        void Add(Part part)
        {
            x -= width;
            buttons.Add((part, new Rectangle(x, caption.Y, width, height)));
        }

        Add(Part.Close);
        if (classic)
        {
            // Classic: a gap between the close button and the others.
            x -= 2;
        }

        if (ShowsMinMax(form))
        {
            Add(Part.Maximize);
            Add(Part.Minimize);
        }
        else if (form.HelpButton && !IsToolWindow(form))
        {
            Add(Part.Help);
        }

        return buttons;
    }

    internal static Rectangle GetIconRectangle(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (!HasCaption(form) || !form.ControlBox || !form.ShowIcon || IsToolWindow(form) || form.Icon is null || IsMac || IsGnome || IsMaterial
            || ChromeOf(form) is not null)
        {
            return Rectangle.Empty;
        }

        // Metrics "Window.CaptionIconSize" (16) and "Window.CaptionIconLeft" (8).
        Rectangle caption = GetCaptionRectangle(form);
        int size = IsClassic ? 16 : Math.Max(1, Metric("Window.CaptionIconSize", 16));
        return new Rectangle(caption.X + (IsClassic ? 2 : Metric("Window.CaptionIconLeft", 8)), caption.Y + (caption.Height - size) / 2, size, size);
    }

    internal static Part HitTestPart(Form form, Point windowPoint)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (ChromeOf(form) is not null)
        {
            return HitTestChrome(form, windowPoint).Part;
        }

        foreach ((Part part, Rectangle bounds) in GetButtons(form))
        {
            if (bounds.Contains(windowPoint))
            {
                return part;
            }
        }

        if (GetIconRectangle(form).Contains(windowPoint))
        {
            return Part.Icon;
        }

        return HasCaption(form) && GetCaptionRectangle(form).Contains(windowPoint) ? Part.Caption : Part.None;
    }

    /// <summary>Which part of the window a point is in, for platform moving and resizing.</summary>
    internal static PlatformHitTest HitTest(Form form, Point p)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (ChromeOf(form) is not null)
        {
            return HitTestChrome(form, p).Platform;
        }

        if (form.NTFrameStyle == FormBorderStyle.None)
        {
            return PlatformHitTest.Client;
        }

        Rectangle frame = GetFrame(form);
        bool sizable = form.NTFrameStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow
            && form.WindowState == FormWindowState.Normal;
        if (!frame.Contains(p))
        {
            if (!sizable)
            {
                // The classic chrome paints the margin: it is part of the border.
                return IsClassic ? PlatformHitTest.Client : PlatformHitTest.Transparent;
            }
        }

        if (sizable)
        {
            const int grip = 8;
            bool left = p.X < frame.X + 1 && p.X >= frame.X - grip;
            bool right = p.X >= frame.Right - 1 && p.X < frame.Right + grip;
            bool top = p.Y < frame.Y + 4;
            bool bottom = p.Y >= frame.Bottom - 1 && p.Y < frame.Bottom + grip;
            if (top && left || p.X < frame.X + grip && p.Y < frame.Y + 4)
            {
                return p.X < frame.X + grip ? PlatformHitTest.TopLeft : PlatformHitTest.Top;
            }

            if (top && right || p.X >= frame.Right - grip && p.Y < frame.Y + 4)
            {
                return p.X >= frame.Right - grip ? PlatformHitTest.TopRight : PlatformHitTest.Top;
            }

            if (bottom)
            {
                return p.X < frame.X + grip ? PlatformHitTest.BottomLeft
                    : p.X >= frame.Right - grip ? PlatformHitTest.BottomRight
                    : PlatformHitTest.Bottom;
            }

            if (left)
            {
                return PlatformHitTest.Left;
            }

            if (right)
            {
                return PlatformHitTest.Right;
            }

            if (top)
            {
                return PlatformHitTest.Top;
            }

            if (!frame.Contains(p))
            {
                return PlatformHitTest.Transparent;
            }
        }

        return HitTestPart(form, p) switch
        {
            Part.Caption => PlatformHitTest.Caption,

            // HTMAXBUTTON: Windows 11 shows its snap layouts over the (managed) maximize button of a top-level form.
            Part.Maximize when form.MaximizeBox && form.TopLevel => PlatformHitTest.MaximizeButton,
            _ => PlatformHitTest.Client,
        };
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    internal static void Paint(Form form, Graphics g, Part hot, Part pressed)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (form.NTFrameStyle == FormBorderStyle.None)
        {
            return;
        }

        bool active = form.Active || !form.TopLevel && form.IsMdiChild && form.MdiParent?.ActiveMdiChildInternal == form;
        if (IsClassic)
        {
            PaintClassic(form, g, hot, pressed, active);
            return;
        }

        // Everything on whole device pixels (NTPixelGrid): at 1.25, 1.5, 1.75 a 1 pixel border at an integer logical
        // position covered a row and a half, drawn blurred, missing or 2 pixels wide depending on the position.
        NTPixelGrid grid = NTPixelGrid.Of(g);
        RectangleF frameDevice = GetFrameDevice(form, grid, mirrored: false);
        RectangleF windowDevice = grid.ToDevice(grid.Snap(new RectangleF(0, 0, form.Width, form.Height)));

        // The invisible margin of a top-level form: transparent pixels of its surface (the platform shows what is
        // behind the window there). A child form (MDI child, TopLevel = false) leaves its margin unpainted: what is
        // below it (the MDI client, the other children) was painted first and shows through. Clearing it there punched
        // holes through the whole top-level window, down to the desktop.
        if (form.TopLevel)
        {
            ClearOutsideFrame(g, grid, windowDevice, frameDevice);
        }

        // The inside of the frame in the caption color (the client area paints over its part), then the border: the
        // accent color of Windows 10 when active, gray otherwise ("Window.Border.Active"/"Inactive").
        int stroke = GetBorderWidth(form) > 0 ? grid.StrokePixels(GetBorderWidth(form)) : 0;
        using (SolidBrush frameBrush = new(CaptionBackColor(active)))
        {
            grid.FillDevice(g, frameBrush, RectangleF.Inflate(frameDevice, -stroke, -stroke));
        }

        if (stroke > 0)
        {
            using SolidBrush border = new(NTTheme.Get(active ? "Window.Border.Active" : "Window.Border.Inactive"));
            grid.DrawFrameDevice(g, border, frameDevice, stroke);
        }

        if (!HasCaption(form) || ChromeOf(form) is not null)
        {
            // A chrome: the content paints the title bar, the buttons and the border are drawn over it (PaintChromeOverlay).
            return;
        }

        if (IsMac)
        {
            PaintMacCaption(form, g, hot, pressed, active);
            return;
        }

        if (IsGnome)
        {
            PaintGnomeCaption(form, g, hot, pressed, active);
            return;
        }

        if (IsMaterial)
        {
            PaintMaterialCaption(form, g, hot, pressed, active);
            return;
        }

        Rectangle caption = GetCaptionRectangle(form);
        Rectangle icon = GetIconRectangle(form);
        if (!icon.IsEmpty)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using NTMirror.Scope mirror = NTMirror.CounterMirror(g, icon);
            g.DrawIcon(form.Icon!, icon);
        }

        List<(Part Part, Rectangle Bounds)> buttons = GetButtons(form);

        // Metrics "Window.CaptionTitleLeft" (8, without an icon), "Window.CaptionTitleGap" (6, after the icon) and
        // "Window.TitleAlignment" (0 left, 1 centered on the window, clear of the icon and the buttons).
        int textLeft = icon.IsEmpty ? caption.X + Metric("Window.CaptionTitleLeft", 8) : icon.Right + Metric("Window.CaptionTitleGap", 6);
        int textRight = buttons.Count > 0 ? buttons[^1].Bounds.X - 4 : caption.Right - 4;
        if (Metric("Window.TitleAlignment", 0) == 1)
        {
            int clear = Math.Max(textLeft - caption.X, caption.Right - textRight);
            PaintCenteredTitle(form, g, caption, clear, active, bold: false);
        }
        else if (textRight > textLeft)
        {
            Color textColor = NTTheme.Get(active ? "Window.Caption.Text" : "Window.Caption.TextInactive");
            TextRenderer.DrawText(
                g,
                form.Text,
                GetTitleFont(),
                new Rectangle(textLeft, caption.Y, textRight - textLeft, caption.Height),
                textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | CaptionReadingOrder(form));
        }

        foreach ((Part part, Rectangle bounds) in buttons)
        {
            PaintButton(form, g, part, bounds, active, hot == part, pressed == part);
        }
    }

    /// <summary>The classic chrome (Windows 2000): see <see cref="IsClassic"/>.</summary>
    private static void PaintClassic(Form form, Graphics g, Part hot, Part pressed, bool active)
    {
        Padding nc = GetPadding(form);
        Rectangle outer = new(Point.Empty, form.Size);
        Rectangle client = new(nc.Left, nc.Top, form.Width - nc.Horizontal, form.Height - nc.Vertical);
        g.CompositingMode = CompositingMode.SourceCopy;
        using (Region frameRegion = new(outer))
        {
            frameRegion.Exclude(client);
            g.FillRegion(NTThemeBrushes.Brush(SystemColors.Control), frameRegion);
        }

        g.CompositingMode = CompositingMode.SourceOver;
        NTClassic.DrawEdge(g, outer, 0x5 /* EDGE_RAISED */, 0xF /* BF_RECT */);

        if (!HasCaption(form) || ChromeOf(form) is not null)
        {
            return;
        }

        Rectangle caption = GetCaptionRectangle(form);
        if (caption.Width <= 0 || caption.Height <= 0)
        {
            return;
        }

        Color start = NTTheme.Get(active ? "Window.Caption.Back" : "Window.Caption.BackInactive");
        Color end = NTTheme.Current.GetColor(active ? "Window.Caption.BackEnd" : "Window.Caption.BackInactiveEnd", start);
        using (LinearGradientBrush brush = new(new Rectangle(caption.X - 1, caption.Y, caption.Width + 2, caption.Height), start, end, LinearGradientMode.Horizontal))
        {
            g.FillRectangle(brush, caption);
        }

        Rectangle icon = GetIconRectangle(form);
        if (!icon.IsEmpty)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using NTMirror.Scope mirror = NTMirror.CounterMirror(g, icon);
            g.DrawIcon(form.Icon!, icon);
        }

        List<(Part Part, Rectangle Bounds)> buttons = GetButtons(form);
        int textLeft = icon.IsEmpty ? caption.X + 3 : icon.Right + 3;
        int textRight = buttons.Count > 0 ? buttons[^1].Bounds.X - 2 : caption.Right - 2;
        if (textRight > textLeft)
        {
            Font font = GetTitleFont(bold: true);
            TextRenderer.DrawText(
                g,
                form.Text,
                font,
                new Rectangle(textLeft, caption.Y, textRight - textLeft, caption.Height),
                NTTheme.Get(active ? "Window.Caption.Text" : "Window.Caption.TextInactive"),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | CaptionReadingOrder(form));
        }

        PaintClassicButtons(form, g, buttons, caption.Height, hot, pressed);
    }

    /// <summary>The 3D caption buttons of the classic chrome.</summary>
    private static void PaintClassicButtons(Form form, Graphics g, List<(Part Part, Rectangle Bounds)> buttons, int captionHeight, Part hot, Part pressed)
    {
        int height = Math.Min(captionHeight - 2, NTTheme.GetMetric("Window.CaptionButtonHeight", 14) - (IsToolWindow(form) ? 2 : 0));
        foreach ((Part part, Rectangle bounds) in buttons)
        {
            bool enabled = part switch
            {
                Part.Maximize => form.MaximizeBox,
                Part.Minimize => form.MinimizeBox,
                _ => true,
            };

            bool down = enabled && pressed == part && hot == part;
            Rectangle box = new(bounds.X, bounds.Y + (bounds.Height - height) / 2, bounds.Width, height);
            g.FillRectangle(NTThemeBrushes.Brush(SystemColors.Control), box);
            NTClassic.DrawEdge(g, box, down ? 0xA /* EDGE_SUNKEN */ : 0x5 /* EDGE_RAISED */, 0xF);

            int size = Math.Min(box.Width, box.Height) - 6;
            Rectangle glyph = new(box.X + (box.Width - size) / 2 + (down ? 1 : 0), box.Y + (box.Height - size) / 2 + (down ? 1 : 0), size, size);
            CaptionButton button = part switch
            {
                Part.Close => CaptionButton.Close,
                Part.Minimize => MinimizeGlyph(form),
                Part.Help => CaptionButton.Help,
                _ => form.WindowState == FormWindowState.Maximized ? CaptionButton.Restore : CaptionButton.Maximize,
            };

            NTClassic.DrawCaptionGlyph(g, glyph, button, NTTheme.Get(enabled ? "Window.Button.Glyph" : "Window.Button.GlyphDisabled"), 1.5f);
        }
    }

    internal static Color CaptionBackColor(bool active)
        => active ? NTTheme.Get("Window.Caption.Back")
            : NTTheme.Current.GetColor("Window.Caption.BackInactive", NTTheme.Get("Window.Caption.Back"));

    /// <summary>A bold title centered on the window, clear of the buttons on both sides.</summary>
    private static void PaintCenteredTitle(Form form, Graphics g, Rectangle caption, int margin, bool active, bool bold = true)
    {
        if (caption.Width <= 2 * margin)
        {
            return;
        }

        Font font = GetTitleFont(bold);
        TextRenderer.DrawText(
            g,
            form.Text,
            font,
            new Rectangle(caption.X + margin, caption.Y, caption.Width - 2 * margin, caption.Height),
            NTTheme.Get(active ? "Window.Caption.Text" : "Window.Caption.TextInactive"),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | CaptionReadingOrder(form));
    }

    /// <summary>The caption reads right to left for RightToLeft.Yes (WS_EX_RTLREADING).</summary>
    private static TextFormatFlags CaptionReadingOrder(Form form)
        => form.RightToLeft == RightToLeft.Yes ? TextFormatFlags.RightToLeft : TextFormatFlags.Default;

    /// <summary>The GNOME caption: see <see cref="IsGnome"/>.</summary>
    private static void PaintGnomeCaption(Form form, Graphics g, Part hot, Part pressed, bool active)
    {
        Rectangle caption = GetCaptionRectangle(form);
        List<(Part Part, Rectangle Bounds)> buttons = GetButtons(form);
        int margin = buttons.Count > 0 ? caption.Right - buttons[^1].Bounds.X + 8 : 8;
        PaintCenteredTitle(form, g, caption, margin, active);
        PaintGnomeButtons(form, g, buttons, hot, pressed, active);
    }

    /// <summary>The round buttons of the GNOME chrome.</summary>
    private static void PaintGnomeButtons(Form form, Graphics g, List<(Part Part, Rectangle Bounds)> buttons, Part hot, Part pressed, bool active)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        foreach ((Part part, Rectangle bounds) in buttons)
        {
            bool enabled = part switch
            {
                Part.Maximize => form.MaximizeBox,
                Part.Minimize => form.MinimizeBox,
                _ => true,
            };

            string face = !active ? "Window.Gnome.ButtonFaceInactive"
                : enabled && pressed == part && hot == part ? "Window.Gnome.ButtonPressed"
                : enabled && hot == part ? "Window.Gnome.ButtonHot"
                : "Window.Gnome.ButtonFace";
            RectangleF circle = new(
                bounds.X + (bounds.Width - GnomeButtonDiameter) / 2f,
                bounds.Y + (bounds.Height - GnomeButtonDiameter) / 2f,
                GnomeButtonDiameter,
                GnomeButtonDiameter);

            // Themes with soft shadows raise the buttons (the shadows of the WINDOW close button part, by state).
            int state = !enabled ? 4 : pressed == part && hot == part ? 3 : hot == part ? 2 : 1;
            IReadOnlyList<NTShadow>? shadows = NTVisualStyles.GetStyle("WINDOW", 18, state).Shadows;
            Rectangle shape = Rectangle.Round(circle);
            if (shadows is { Count: > 0 })
            {
                NTSoftShadow.Draw(g, NTTheme.Current, shadows, shape, GnomeButtonDiameter / 2f, inner: false);
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush brush = new(NTTheme.Get(face)))
            {
                g.FillEllipse(brush, circle);
            }

            g.SmoothingMode = smoothing;
            if (shadows is { Count: > 0 })
            {
                NTSoftShadow.Draw(g, NTTheme.Current, shadows, shape, GnomeButtonDiameter / 2f, inner: true);
            }

            Color glyph = GlyphColor(enabled, active);
            const int size = 8;
            Rectangle box = new((int)(circle.X + (GnomeButtonDiameter - size) / 2f), (int)(circle.Y + (GnomeButtonDiameter - size) / 2f), size, size);
            CaptionButton button = part switch
            {
                Part.Close => CaptionButton.Close,
                Part.Minimize => MinimizeGlyph(form),
                _ => form.WindowState == FormWindowState.Maximized ? CaptionButton.Restore : CaptionButton.Maximize,
            };

            NTClassic.DrawCaptionGlyph(g, box, button, glyph, 1.5f);
        }
    }

    /// <summary>The Material Design 3 caption: see <see cref="IsMaterial"/>.</summary>
    private static void PaintMaterialCaption(Form form, Graphics g, Part hot, Part pressed, bool active)
    {
        Rectangle caption = GetCaptionRectangle(form);
        List<(Part Part, Rectangle Bounds)> buttons = GetButtons(form);
        int textLeft = caption.X + 16;
        int textRight = buttons.Count > 0 ? buttons[^1].Bounds.X - 4 : caption.Right - 16;
        if (textRight > textLeft)
        {
            Font font = GetTitleFont();
            TextRenderer.DrawText(
                g,
                form.Text,
                font,
                new Rectangle(textLeft, caption.Y, textRight - textLeft, caption.Height),
                NTTheme.Get(active ? "Window.Caption.Text" : "Window.Caption.TextInactive"),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | CaptionReadingOrder(form));
        }

        PaintMaterialButtons(form, g, buttons, hot, pressed, active);
    }

    /// <summary>The icon buttons of the Material chrome (a state layer on hover and press).</summary>
    private static void PaintMaterialButtons(Form form, Graphics g, List<(Part Part, Rectangle Bounds)> buttons, Part hot, Part pressed, bool active)
    {
        SmoothingMode smoothing = g.SmoothingMode;
        foreach ((Part part, Rectangle bounds) in buttons)
        {
            bool enabled = part switch
            {
                Part.Maximize => form.MaximizeBox,
                Part.Minimize => form.MinimizeBox,
                _ => true,
            };

            RectangleF circle = new(
                bounds.X + (bounds.Width - MaterialButtonDiameter) / 2f,
                bounds.Y + (bounds.Height - MaterialButtonDiameter) / 2f,
                MaterialButtonDiameter,
                MaterialButtonDiameter);
            if (enabled && hot == part)
            {
                // The state layer of an icon button: hovered, or pressed.
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using SolidBrush brush = new(HoverFace(pressed == part ? "Window.Material.ButtonPressed" : "Window.Material.ButtonHot", pressed == part));
                g.FillEllipse(brush, circle);
                g.SmoothingMode = smoothing;
            }

            Color glyph = GlyphColor(enabled, active);
            const int size = 10;
            Rectangle box = new((int)(circle.X + (MaterialButtonDiameter - size) / 2f), (int)(circle.Y + (MaterialButtonDiameter - size) / 2f), size, size);
            CaptionButton button = part switch
            {
                Part.Close => CaptionButton.Close,
                Part.Minimize => MinimizeGlyph(form),
                _ => form.WindowState == FormWindowState.Maximized ? CaptionButton.Restore : CaptionButton.Maximize,
            };

            NTClassic.DrawCaptionGlyph(g, box, button, glyph, 1.5f);
        }
    }

    /// <summary>The macOS caption: see <see cref="IsMac"/>.</summary>
    private static void PaintMacCaption(Form form, Graphics g, Part hot, Part pressed, bool active)
    {
        Rectangle caption = GetCaptionRectangle(form);
        List<(Part Part, Rectangle Bounds)> buttons = GetButtons(form);

        // The title is centered on the window, clear of the buttons.
        int margin = (buttons.Count > 0 ? buttons[^1].Bounds.Right : caption.X) - caption.X + 8;
        PaintCenteredTitle(form, g, caption, margin, active);
        PaintMacButtons(form, g, buttons, hot, pressed, active);
    }

    /// <summary>The traffic lights of the macOS chrome.</summary>
    private static void PaintMacButtons(Form form, Graphics g, List<(Part Part, Rectangle Bounds)> buttons, Part hot, Part pressed, bool active)
    {
        // The traffic lights show their glyphs while the mouse is over any of them.
        bool hover = buttons.Exists(b => b.Part == hot);
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach ((Part part, Rectangle bounds) in buttons)
        {
            bool enabled = part switch
            {
                Part.Maximize => form.MaximizeBox,
                Part.Minimize => form.MinimizeBox,
                _ => true,
            };

            string name = part switch
            {
                Part.Close => "Close",
                Part.Minimize => "Minimize",
                _ => "Zoom",
            };

            bool lit = enabled && (active || hover);
            Color fill = NTTheme.Get(lit ? $"Window.Mac.{name}" : "Window.Mac.Inactive");
            Color border = NTTheme.Get(lit ? $"Window.Mac.{name}Border" : "Window.Mac.InactiveBorder");
            if (lit && pressed == part && hot == part)
            {
                fill = Color.FromArgb(fill.A, fill.R * 4 / 5, fill.G * 4 / 5, fill.B * 4 / 5);
            }

            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;
            RectangleF circle = new(cx - MacButtonDiameter / 2f, cy - MacButtonDiameter / 2f, MacButtonDiameter, MacButtonDiameter);
            using (SolidBrush brush = new(fill))
            {
                g.FillEllipse(brush, circle);
            }

            using (Pen pen = new(border, 1f))
            {
                g.DrawEllipse(pen, RectangleF.Inflate(circle, -0.5f, -0.5f));
            }

            if (!(hover && enabled))
            {
                continue;
            }

            Color glyphColor = NTTheme.Get("Window.Mac.Glyph");
            using Pen glyph = new(glyphColor, 1.3f);
            using SolidBrush glyphBrush = new(glyphColor);
            switch (part)
            {
                case Part.Close:
                    g.DrawLine(glyph, cx - 2.6f, cy - 2.6f, cx + 2.6f, cy + 2.6f);
                    g.DrawLine(glyph, cx + 2.6f, cy - 2.6f, cx - 2.6f, cy + 2.6f);
                    break;
                case Part.Minimize:
                    g.DrawLine(glyph, cx - 3.2f, cy, cx + 3.2f, cy);
                    break;
                default:
                    // Zoom: two triangles pointing to the corners.
                    g.FillPolygon(glyphBrush, new PointF[] { new(cx - 3.2f, cy - 3.2f), new(cx + 1.3f, cy - 3.2f), new(cx - 3.2f, cy + 1.3f) });
                    g.FillPolygon(glyphBrush, new PointF[] { new(cx + 3.2f, cy + 3.2f), new(cx - 1.3f, cy + 3.2f), new(cx + 3.2f, cy - 1.3f) });
                    break;
            }
        }

        g.SmoothingMode = smoothing;
    }

    /// <summary>
    ///  Rounds the corners of the visible frame (theme metric "Window.CornerRadius"), after the client area was painted:
    ///  the pixels outside the rounded outline become transparent and the border is drawn along it.
    /// </summary>
    /// <summary>
    ///  The areas <see cref="PaintOverlay"/> draws over the content (the rounded corners of the frame), in surface
    ///  coordinates: repainted when the pixels under them move (scrolling).
    /// </summary>
    /// <summary>
    ///  Whether a maximized form has square corners. On Windows (and the Linux desktops) a maximized window fills the
    ///  work area edge to edge and its corners are square; a zoomed macOS window keeps the rounded corners of every
    ///  macOS window, so the corners stay rounded there.
    /// </summary>
    internal static bool SquareWhenMaximized(Form form)
        => form.WindowState == FormWindowState.Maximized && !OperatingSystem.IsMacOS();

    internal static IEnumerable<Rectangle> GetOverlayAreas(Form form)
    {
        if (ChromeOf(form) is { } chrome)
        {
            foreach (Rectangle area in GetChromeOverlayAreas(form, chrome))
            {
                yield return area;
            }

            yield break;
        }

        int radius = NTTheme.GetMetric("Window.CornerRadius", 0);
        if (radius <= 0 || form.NTFrameStyle == FormBorderStyle.None || !form.TopLevel
            || SquareWhenMaximized(form))
        {
            yield break;
        }

        Rectangle frame = GetFrame(form);
        yield return new Rectangle(frame.Left, frame.Top, radius, radius);
        yield return new Rectangle(frame.Right - radius, frame.Top, radius, radius);
        yield return new Rectangle(frame.Left, frame.Bottom - radius, radius, radius);
        yield return new Rectangle(frame.Right - radius, frame.Bottom - radius, radius, radius);
    }

    internal static void PaintOverlay(Form form, Graphics g, Part hot = Part.None, Part pressed = Part.None)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (ChromeOf(form) is not null)
        {
            PaintChromeOverlay(form, g, hot, pressed, surface: true);
            return;
        }

        int radius = NTTheme.GetMetric("Window.CornerRadius", 0);
        if (radius <= 0 || form.NTFrameStyle == FormBorderStyle.None || !form.TopLevel
            || SquareWhenMaximized(form))
        {
            return;
        }

        NTPixelGrid grid = NTPixelGrid.Of(g);
        Rectangle frame = GetFrameDevice(form, grid, mirrored: false);
        if (frame.Width <= 2 * radius * grid.Scale || frame.Height <= 2 * radius * grid.Scale)
        {
            return;
        }

        Color border = NTTheme.Get(form.Active ? "Window.Border.Active" : "Window.Border.Inactive");
        PaintRoundedCorners(g, grid, frame, radius, radius, radius, radius, border, grid.StrokePixels(Math.Max(1, GetBorderWidth(form))));
    }

    /// <summary>
    ///  Rounds the corners of the visible frame <paramref name="frame"/> (device pixels of <paramref name="grid"/>) over
    ///  what was painted, a radius per corner (logical): the pixels outside the outline become transparent and the border
    ///  (<paramref name="strokePixels"/> device pixels; none when <paramref name="border"/> is empty) follows the arcs.
    /// </summary>
    /// <remarks>
    ///  Each pixel of the corner squares gets the part of it inside the outline and inside the inner edge of the border
    ///  (8 x 8 samples): outside, transparent; on the border, the border color with the coverage of the outline as alpha
    ///  (the content under it is replaced); mostly inside the inner edge, the border blended over the content by the
    ///  part outside it. Before, the content was cut by a region of the outline (pixel centers) and an anti-aliased pen
    ///  was drawn over it: the pixels the outer edge of the border crossed kept the content under the partly covering
    ///  pen (a fringe of the content color around the arcs: red, or a line darker than the border around a dark
    ///  custom title bar), and the pen did not line up with the straight edges (a half transparent border pixel where
    ///  the arc meets them).
    /// </remarks>
    private static void PaintRoundedCorners(Graphics g, NTPixelGrid grid, Rectangle frame, int tl, int tr, int br, int bl, Color border, int strokePixels)
    {
        int stroke = border.IsEmpty ? 0 : Math.Max(1, strokePixels);
        float scale = grid.Scale;
        CompositingMode compositing = g.CompositingMode;
        SmoothingMode smoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        using SolidBrush brush = new(Color.Transparent);
        try
        {
            Corner(tl * scale, frame.Left, frame.Top, 1, 1);
            Corner(tr * scale, frame.Right, frame.Top, -1, 1);
            Corner(br * scale, frame.Right, frame.Bottom, -1, -1);
            Corner(bl * scale, frame.Left, frame.Bottom, 1, -1);
        }
        finally
        {
            g.CompositingMode = compositing;
            g.SmoothingMode = smoothing;
        }

        // (x0, y0): the device corner of the frame; (dx, dy): the directions into the frame.
        void Corner(float radius, int x0, int y0, int dx, int dy)
        {
            if (radius <= 0)
            {
                return;
            }

            int size = (int)MathF.Ceiling(radius);
            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    float outer = Coverage(i, j, radius, 0);
                    float inner = stroke > 0 ? Coverage(i, j, radius - stroke, stroke) : outer;
                    Color color;
                    if (outer >= 1 && inner >= 1)
                    {
                        continue;
                    }
                    else if (stroke == 0)
                    {
                        // No border: the content is kept or cut (no partial transparency of the content).
                        if (outer >= 0.5f)
                        {
                            continue;
                        }

                        g.CompositingMode = CompositingMode.SourceCopy;
                        color = Color.FromArgb(0, 0, 0, 0);
                    }
                    else if (inner >= 0.5f)
                    {
                        g.CompositingMode = CompositingMode.SourceOver;
                        color = Color.FromArgb(Alpha(1 - inner), border);
                    }
                    else
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        color = Translucent(border, Alpha(outer));
                    }

                    int x = dx > 0 ? x0 + i : x0 - 1 - i;
                    int y = dy > 0 ? y0 + j : y0 - 1 - j;
                    brush.Color = color;
                    grid.FillDevice(g, brush, new RectangleF(x, y, 1, 1));
                }
            }
        }

        static int Alpha(float coverage) => (int)MathF.Round(Math.Clamp(coverage, 0, 1) * 255);

        // A translucent pixel of the surface as the platforms get it (premultiplied alpha): the straight color that
        // premultiplies and back to itself, so the presented frame and the surface agree pixel for pixel.
        static Color Translucent(Color color, int alpha)
        {
            if (alpha <= 0)
            {
                return Color.FromArgb(0, 0, 0, 0);
            }

            int Channel(int c) => alpha == 255 ? c : Math.Min(255, (int)Math.Round((int)Math.Round(c * alpha / 255.0) * 255.0 / alpha));
            return Color.FromArgb(alpha, Channel(color.R), Channel(color.G), Channel(color.B));
        }

        // The part of the pixel [i, i + 1] x [j, j + 1] (device pixels from the corner, inward) inside a rounded corner
        // of radius r whose straight edges are inset pixels in.
        static float Coverage(int i, int j, float r, float inset)
        {
            const int Samples = 8;
            r = Math.Max(0, r);
            float c = inset + r;
            int inside = 0;
            for (int sy = 0; sy < Samples; sy++)
            {
                float py = j + (sy + 0.5f) / Samples;
                for (int sx = 0; sx < Samples; sx++)
                {
                    float px = i + (sx + 0.5f) / Samples;
                    if (px >= inset && py >= inset && (px >= c || py >= c || (px - c) * (px - c) + (py - c) * (py - c) <= r * r))
                    {
                        inside++;
                    }
                }
            }

            return inside / (float)(Samples * Samples);
        }
    }

    private static void PaintButton(Form form, Graphics g, Part part, Rectangle bounds, bool active, bool hot, bool pressed)
    {
        bool enabled = part switch
        {
            Part.Maximize => form.MaximizeBox,
            Part.Minimize => form.MinimizeBox,
            _ => true,
        };

        Color glyph = GlyphColor(enabled, active);

        NTPixelGrid grid = NTPixelGrid.Of(g);
        if (enabled && (hot || pressed))
        {
            Color back = part == Part.Close
                ? NTTheme.Get(pressed ? "Window.CloseButton.PressedFace" : "Window.CloseButton.HotFace")
                : HoverFace(pressed ? "Window.Button.PressedFace" : "Window.Button.HotFace", pressed);
            using SolidBrush brush = new(back);
            grid.FillDevice(g, brush, grid.ToDevice(grid.Snap(bounds)));
            if (part == Part.Close)
            {
                glyph = NTTheme.Get("Window.CloseButton.HotGlyph");
            }
        }

        CaptionButton button = part switch
        {
            Part.Close => CaptionButton.Close,
            Part.Minimize => MinimizeGlyph(form),
            Part.Help => CaptionButton.Help,
            _ => form.WindowState == FormWindowState.Maximized ? CaptionButton.Restore : CaptionButton.Maximize,
        };

        // Metric "Window.CaptionButtonGlyphRadius" > 0: the Windows 11 glyphs (Segoe Fluent Icons geometry, rounded
        // squares), centered like Windows centers them: in the caption band including the top border.
        if (Metric("Window.CaptionButtonGlyphRadius", 0) > 0)
        {
            int border = GetBorderWidth(form);
            RectangleF band = RectangleF.FromLTRB(bounds.Left, bounds.Top - border, bounds.Right, bounds.Bottom);
            NTFluentCaptionGlyphs.Draw(g, band, button, glyph, GetCaptionGlyphSize(form));
            return;
        }

        NTClassic.DrawCaptionGlyphCrisp(g, bounds, button, glyph, GetCaptionGlyphSize(form), 1f, 0);
    }

    // ---------------------------------------------------------------------------------------------------------
    // WindowChrome (Form.NT.WindowChrome.cs, docs/WINDOWCHROME.md)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The glyph color of a caption button override (<see cref="WindowChrome.CaptionButtonForeColor"/>) while painting a chrome.</summary>
    [ThreadStatic]
    private static Color t_buttonFore;

    /// <summary>The chrome that applies to <paramref name="form"/> now, or <see langword="null"/>.</summary>
    internal static WindowChrome? ChromeOf(Form form) => form.NTActiveWindowChrome;

    private static Color GlyphColor(bool enabled, bool active)
    {
        if (!t_buttonFore.IsEmpty)
        {
            return enabled ? (active ? t_buttonFore : Color.FromArgb(t_buttonFore.A * 3 / 5, t_buttonFore)) : Color.FromArgb(t_buttonFore.A * 2 / 5, t_buttonFore);
        }

        return NTTheme.Get(!enabled ? "Window.Button.GlyphDisabled" : active ? "Window.Button.Glyph" : "Window.Button.GlyphInactive");
    }

    /// <summary>The hover (or pressed) face of a caption button: the override glyph color at 10 % (20 %) with a chrome color.</summary>
    private static Color HoverFace(string themeColor, bool pressed)
        => t_buttonFore.IsEmpty ? NTTheme.Get(themeColor) : Color.FromArgb(pressed ? 0x33 : 0x1A, t_buttonFore);

    private static bool IsSizable(Form form) => form.NTFrameStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow;

    private static bool IsMaximizedTopLevel(Form form) => form.WindowState == FormWindowState.Maximized && form.TopLevel;

    /// <summary>
    ///  Whether a chrome shows the theme caption buttons: <see cref="WindowChrome.UseAeroCaptionButtons"/>, a control
    ///  box and a border (a maximized MDI child merges them into the menu strip of its container, as without chrome).
    /// </summary>
    private static bool ShowsChromeButtons(Form form, WindowChrome chrome)
        => chrome.UseAeroCaptionButtons && form.ControlBox && form.NTFrameStyle != FormBorderStyle.None
            && !(form.IsMdiChild && !form.TopLevel && form.WindowState == FormWindowState.Maximized && form.MdiParent?.MainMenuStrip is not null);

    /// <summary>
    ///  The visible window: the bounds without the invisible margin (<see cref="GetFrame"/>); the classic chrome paints
    ///  its margin, so the whole bounds (but a maximized window keeps its margin outside the monitor).
    /// </summary>
    internal static Rectangle GetVisibleFrame(Form form)
        => IsClassic && !IsMaximizedTopLevel(form) ? new Rectangle(Point.Empty, form.Size) : GetFrame(form);

    /// <summary>
    ///  The non-client area with a chrome: the invisible margin (outside the visible window) and the border of the
    ///  edges in <see cref="WindowChrome.NonClientFrameEdges"/>. The content covers the rest, caption included.
    /// </summary>
    internal static Padding GetChromePadding(Form form, WindowChrome chrome)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (form.NTFrameStyle == FormBorderStyle.None)
        {
            return Padding.Empty;
        }

        int margin = GetInvisibleMargin(form);
        bool maximized = IsMaximizedTopLevel(form);
        Padding padding = IsClassic && !maximized ? Padding.Empty : new Padding(margin, maximized ? margin : 0, margin, margin);
        NonClientFrameEdges kept = chrome.NonClientFrameEdges;
        if (kept != NonClientFrameEdges.None)
        {
            // The border of the theme: 1 pixel, the 3D frame in the classic chrome.
            int edge = IsClassic && !maximized ? GetThemePadding(form).Left : GetBorderWidth(form);
            padding.Left += (kept & NonClientFrameEdges.Left) != 0 ? edge : 0;
            padding.Top += (kept & NonClientFrameEdges.Top) != 0 ? edge : 0;
            padding.Right += (kept & NonClientFrameEdges.Right) != 0 ? edge : 0;
            padding.Bottom += (kept & NonClientFrameEdges.Bottom) != 0 ? edge : 0;
        }

        return padding;
    }

    /// <summary>The height of the caption band, from the top of the client area (-1: the caption and top border of the theme).</summary>
    internal static int GetChromeCaptionHeight(Form form, WindowChrome chrome)
        => chrome.CaptionHeight >= 0 ? chrome.CaptionHeight : GetThemeCaptionHeight(form) + GetBorderWidth(form);

    /// <summary>
    ///  The resize bands from the window edges: <see cref="WindowChrome.ResizeBorderThickness"/>, a negative side being
    ///  the theme's (the invisible margin and one pixel of the border; 4 pixels at the top, as the frame without chrome).
    /// </summary>
    internal static Padding GetChromeResizeBorder(Form form, WindowChrome chrome)
    {
        Padding thickness = chrome.ResizeBorderThickness;
        Rectangle frame = GetFrame(form);
        int inside = Math.Max(1, GetBorderWidth(form));
        return new Padding(
            thickness.Left >= 0 ? thickness.Left : frame.Left + inside,
            thickness.Top >= 0 ? thickness.Top : frame.Top + 4,
            thickness.Right >= 0 ? thickness.Right : form.Width - frame.Right + inside,
            thickness.Bottom >= 0 ? thickness.Bottom : form.Height - frame.Bottom + inside);
    }

    /// <summary>Where the theme caption buttons of a chrome are, in client coordinates (empty without them).</summary>
    internal static Rectangle GetCaptionButtonsBounds(Form form)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (ChromeOf(form) is null)
        {
            return Rectangle.Empty;
        }

        Rectangle union = Rectangle.Empty;
        foreach ((Part _, Rectangle bounds) in GetButtons(form))
        {
            union = union.IsEmpty ? bounds : Rectangle.Union(union, bounds);
        }

        if (union.IsEmpty)
        {
            return union;
        }

        Rectangle client = form.NTClientRectangleInWindow;
        union.Offset(-client.X, -client.Y);
        return union;
    }

    /// <summary>The answer of the chrome hit test.</summary>
    /// <param name="Platform">What the platform does with a press (move, resize, caption buttons on Windows).</param>
    /// <param name="Part">The part of the form (a theme caption button, the caption) for the managed non-client input.</param>
    /// <param name="Target">The control that gets the mouse as client input; <see langword="null"/>: the form takes it as non-client input.</param>
    internal readonly record struct ChromeHit(PlatformHitTest Platform, Part Part, Control? Target);

    /// <summary>
    ///  The hit test of a form with a chrome (<paramref name="p"/> in its window coordinates; <paramref name="deepest"/>:
    ///  the deepest control under it, found when <see langword="null"/>). The order of docs/WINDOWCHROME.md: the theme
    ///  caption buttons, controls with a resize grip direction, controls with a chrome hit test (caption, minimize,
    ///  maximize, close), the resize border, the caption band (unless the control is hit-test visible in the chrome),
    ///  the client area.
    /// </summary>
    internal static ChromeHit HitTestChrome(Form form, Point p, Control? deepest = null)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        WindowChrome chrome = ChromeOf(form)!;
        bool topLevel = form.TopLevel;

        // 1. The caption buttons of the theme.
        foreach ((Part part, Rectangle bounds) in GetButtons(form))
        {
            if (bounds.Contains(p))
            {
                PlatformHitTest platform = !topLevel ? PlatformHitTest.Client : part switch
                {
                    Part.Close => PlatformHitTest.CloseButton,
                    Part.Minimize when form.MinimizeBox => PlatformHitTest.MinimizeButton,
                    Part.Maximize when form.MaximizeBox => PlatformHitTest.MaximizeButton,
                    _ => PlatformHitTest.Client,
                };

                return new ChromeHit(platform, part, null);
            }
        }

        // The attached properties of the controls under the point, the nearest first; a nested form (an MDI child) is
        // the content of this one: it takes its input (its own chrome answers inside it).
        deepest ??= NTTopLevelWindow.HitTestControl(form, p);
        ResizeGripDirection grip = ResizeGripDirection.None;
        WindowChromeHitTest hitTest = WindowChromeHitTest.Default;
        bool decided = false;
        bool visibleInChrome = false;
        for (Control? c = deepest; c is not null && c != form; c = c.ParentInternal)
        {
            if (c is Form)
            {
                visibleInChrome = true;
                break;
            }

            (bool? visible, ResizeGripDirection ownGrip, WindowChromeHitTest ownHitTest) = WindowChrome.GetOwnValues(c);
            if (grip == ResizeGripDirection.None)
            {
                grip = ownGrip;
            }

            if (!decided && ownHitTest != WindowChromeHitTest.Default)
            {
                hitTest = ownHitTest;
                visibleInChrome = ownHitTest == WindowChromeHitTest.Client;
                decided = true;
            }
            else if (!decided && visible is { } v)
            {
                visibleInChrome = v;
                decided = true;
            }
        }

        bool resizable = IsSizable(form) && form.WindowState == FormWindowState.Normal;

        // 2. Resize grips (client when the window cannot be resized now).
        if (grip != ResizeGripDirection.None && resizable)
        {
            return new ChromeHit(grip switch
            {
                ResizeGripDirection.TopLeft => PlatformHitTest.TopLeft,
                ResizeGripDirection.Top => PlatformHitTest.Top,
                ResizeGripDirection.TopRight => PlatformHitTest.TopRight,
                ResizeGripDirection.Right => PlatformHitTest.Right,
                ResizeGripDirection.BottomRight => PlatformHitTest.BottomRight,
                ResizeGripDirection.Bottom => PlatformHitTest.Bottom,
                ResizeGripDirection.BottomLeft => PlatformHitTest.BottomLeft,
                _ => PlatformHitTest.Left,
            }, Part.None, null);
        }

        // 3. Controls that stand for the caption or a caption button.
        switch (hitTest)
        {
            case WindowChromeHitTest.Caption:
                return new ChromeHit(PlatformHitTest.Caption, Part.Caption, null);
            case WindowChromeHitTest.Minimize:
                return new ChromeHit(topLevel ? PlatformHitTest.MinimizeButton : PlatformHitTest.Client, Part.None, deepest);
            case WindowChromeHitTest.Maximize:
                return new ChromeHit(topLevel ? PlatformHitTest.MaximizeButton : PlatformHitTest.Client, Part.None, deepest);
            case WindowChromeHitTest.Close:
                return new ChromeHit(topLevel ? PlatformHitTest.CloseButton : PlatformHitTest.Client, Part.None, deepest);
        }

        // 4. The resize border, from the window edges.
        if (resizable && ResizeEdge(form, chrome, p) is var edge && edge != PlatformHitTest.Client)
        {
            return new ChromeHit(edge, Part.None, null);
        }

        // Outside the visible window (the invisible margin): the input goes through.
        if (!GetVisibleFrame(form).Contains(p))
        {
            return new ChromeHit(PlatformHitTest.Transparent, Part.None, null);
        }

        // 5. The caption band at the top of the client area.
        Rectangle client = form.NTClientRectangleInWindow;
        int band = GetChromeCaptionHeight(form, chrome);
        if (!visibleInChrome && band > 0 && p.Y >= client.Top && p.Y < client.Top + band && p.X >= client.Left && p.X < client.Right)
        {
            return new ChromeHit(PlatformHitTest.Caption, Part.Caption, null);
        }

        // 6. The client area (or the kept border: the non-client area of the form).
        return new ChromeHit(PlatformHitTest.Client, Part.None, deepest);
    }

    /// <summary>The edge or corner of the resize border at <paramref name="p"/>, <see cref="PlatformHitTest.Client"/> elsewhere.</summary>
    private static PlatformHitTest ResizeEdge(Form form, WindowChrome chrome, Point p)
    {
        Padding t = GetChromeResizeBorder(form, chrome);
        int width = form.Width;
        int height = form.Height;
        if (p.X < 0 || p.Y < 0 || p.X >= width || p.Y >= height)
        {
            return PlatformHitTest.Client;
        }

        // The corners reach 8 pixels into the visible window along each edge (as the frame without chrome).
        Rectangle frame = GetFrame(form);
        int cornerLeft = Math.Max(t.Left, frame.Left + 8);
        int cornerRight = Math.Max(t.Right, width - frame.Right + 8);
        int cornerTop = Math.Max(t.Top, frame.Top + 8);
        int cornerBottom = Math.Max(t.Bottom, height - frame.Bottom + 8);
        bool left = p.X < t.Left;
        bool right = p.X >= width - t.Right;
        bool top = p.Y < t.Top;
        bool bottom = p.Y >= height - t.Bottom;
        if (top || bottom)
        {
            bool nearLeft = p.X < cornerLeft;
            bool nearRight = p.X >= width - cornerRight;
            return top
                ? nearLeft ? PlatformHitTest.TopLeft : nearRight ? PlatformHitTest.TopRight : PlatformHitTest.Top
                : nearLeft ? PlatformHitTest.BottomLeft : nearRight ? PlatformHitTest.BottomRight : PlatformHitTest.Bottom;
        }

        if (left || right)
        {
            bool nearTop = p.Y < cornerTop;
            bool nearBottom = p.Y >= height - cornerBottom;
            return left
                ? nearTop ? PlatformHitTest.TopLeft : nearBottom ? PlatformHitTest.BottomLeft : PlatformHitTest.Left
                : nearTop ? PlatformHitTest.TopRight : nearBottom ? PlatformHitTest.BottomRight : PlatformHitTest.Right;
        }

        return PlatformHitTest.Client;
    }

    /// <summary>
    ///  The radius of each corner with a chrome (top left, top right, bottom right, bottom left, physical): a negative
    ///  corner is the theme's (none without a border); square when maximized or for a child form.
    /// </summary>
    internal static (int TopLeft, int TopRight, int BottomRight, int BottomLeft) GetChromeRadii(Form form, WindowChrome chrome)
    {
        if (!form.TopLevel || SquareWhenMaximized(form))
        {
            return default;
        }

        int theme = form.NTFrameStyle == FormBorderStyle.None ? 0 : Math.Max(0, NTTheme.GetMetric("Window.CornerRadius", 0));
        CornerRadius r = chrome.CornerRadius;
        int Of(int value) => value < 0 ? theme : value;
        (int tl, int tr, int br, int bl) = (Of(r.TopLeft), Of(r.TopRight), Of(r.BottomRight), Of(r.BottomLeft));

        // Right to left: the corners follow the mirrored layout.
        return form.NTIsMirrored ? (tr, tl, bl, br) : (tl, tr, br, bl);
    }

    /// <summary>What <see cref="PaintChromeOverlay"/> draws over the content, in surface coordinates (repainted after a scroll).</summary>
    private static IEnumerable<Rectangle> GetChromeOverlayAreas(Form form, WindowChrome chrome)
    {
        if (!form.TopLevel)
        {
            yield break;
        }

        Rectangle visible = GetVisibleFrame(form);
        if (form.NTFrameStyle != FormBorderStyle.None)
        {
            int stroke = IsClassic ? 2 : Math.Max(1, GetBorderWidth(form));
            yield return new Rectangle(visible.Left, visible.Top, visible.Width, stroke);
            yield return new Rectangle(visible.Left, visible.Bottom - stroke, visible.Width, stroke);
            yield return new Rectangle(visible.Left, visible.Top, stroke, visible.Height);
            yield return new Rectangle(visible.Right - stroke, visible.Top, stroke, visible.Height);
        }

        (int tl, int tr, int br, int bl) = GetChromeRadii(form, chrome);
        Rectangle frame = GetFrame(form);
        if (tl > 0)
        {
            yield return new Rectangle(frame.Left, frame.Top, tl, tl);
        }

        if (tr > 0)
        {
            yield return new Rectangle(frame.Right - tr, frame.Top, tr, tr);
        }

        if (br > 0)
        {
            yield return new Rectangle(frame.Right - br, frame.Bottom - br, br, br);
        }

        if (bl > 0)
        {
            yield return new Rectangle(frame.Left, frame.Bottom - bl, bl, bl);
        }

        foreach ((Part _, Rectangle bounds) in GetButtons(form))
        {
            yield return form.NTIsMirrored ? new Rectangle(form.Width - bounds.Right, bounds.Y, bounds.Width, bounds.Height) : bounds;
        }
    }

    /// <summary>
    ///  Draws the chrome over the content: the border of the visible window, the rounded corners (a top-level form:
    ///  the pixels outside them become transparent) and the theme caption buttons. <paramref name="surface"/>: the
    ///  graphics is the top-level surface (physical coordinates, mirrored for a right-to-left layout); otherwise the
    ///  window coordinates of the form (a child form, painted after its children).
    /// </summary>
    internal static void PaintChromeOverlay(Form form, Graphics g, Part hot, Part pressed, bool surface)
    {
        using NTTheme.Scope themeScope = NTTheme.Enter(form);
        if (ChromeOf(form) is not { } chrome)
        {
            return;
        }

        bool active = form.Active || !form.TopLevel && form.IsMdiChild && form.MdiParent?.ActiveMdiChildInternal == form;
        bool mirror = surface && form.NTIsMirrored;

        // The border of the visible window, over the content (the kept edges are non-client and already have it).
        if (form.NTFrameStyle != FormBorderStyle.None)
        {
            if (IsClassic)
            {
                if (!IsMaximizedTopLevel(form))
                {
                    NTClassic.DrawEdge(g, new Rectangle(Point.Empty, form.Size), 0x5 /* EDGE_RAISED */, 0xF /* BF_RECT */);
                }
            }
            else
            {
                NTPixelGrid grid = NTPixelGrid.Of(g);
                RectangleF frameDevice = GetFrameDevice(form, grid, mirror);
                if (surface && form.TopLevel)
                {
                    // Nothing of the content outside the visible window: the mirrored content of a right-to-left form
                    // is flipped in whole device pixels, half a pixel off the frame at an odd device width.
                    ClearOutsideFrame(g, grid, grid.ToDevice(grid.Snap(new RectangleF(0, 0, form.Width, form.Height))), frameDevice);
                }

                if (GetBorderWidth(form) > 0)
                {
                    using SolidBrush border = new(NTTheme.Get(active ? "Window.Border.Active" : "Window.Border.Inactive"));
                    grid.DrawFrameDevice(g, border, frameDevice, grid.StrokePixels(GetBorderWidth(form)));
                }
            }
        }

        if (surface)
        {
            PaintChromeCorners(form, g, chrome, active, mirror);
        }

        // The caption buttons of the theme.
        List<(Part Part, Rectangle Bounds)> buttons = GetButtons(form);
        if (buttons.Count == 0)
        {
            return;
        }

        if (mirror)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                Rectangle r = buttons[i].Bounds;
                buttons[i] = (buttons[i].Part, new Rectangle(form.Width - r.Right, r.Y, r.Width, r.Height));
            }
        }

        Color previousFore = t_buttonFore;
        t_buttonFore = chrome.CaptionButtonForeColor;
        try
        {
            if (IsClassic)
            {
                PaintClassicButtons(form, g, buttons, GetCaptionRectangle(form).Height, hot, pressed);
            }
            else if (IsMac)
            {
                PaintMacButtons(form, g, buttons, hot, pressed, active);
            }
            else if (IsGnome)
            {
                PaintGnomeButtons(form, g, buttons, hot, pressed, active);
            }
            else if (IsMaterial)
            {
                PaintMaterialButtons(form, g, buttons, hot, pressed, active);
            }
            else
            {
                foreach ((Part part, Rectangle bounds) in buttons)
                {
                    PaintButton(form, g, part, bounds, active, hot == part, pressed == part);
                }
            }
        }
        finally
        {
            t_buttonFore = previousFore;
        }
    }

    /// <summary>The rounded corners of a chrome (radius per corner): transparent outside, the border along the arcs.</summary>
    private static void PaintChromeCorners(Form form, Graphics g, WindowChrome chrome, bool active, bool mirror)
    {
        (int tl, int tr, int br, int bl) = GetChromeRadii(form, chrome);
        if (tl <= 0 && tr <= 0 && br <= 0 && bl <= 0)
        {
            return;
        }

        NTPixelGrid grid = NTPixelGrid.Of(g);
        Rectangle frame = GetFrameDevice(form, grid, mirror);
        int largest = Math.Max(Math.Max(tl, tr), Math.Max(br, bl));
        if (frame.Width <= 2 * largest * grid.Scale || frame.Height <= 2 * largest * grid.Scale)
        {
            return;
        }

        Color border = form.NTFrameStyle == FormBorderStyle.None || IsClassic || GetBorderWidth(form) <= 0
            ? Color.Empty
            : NTTheme.Get(active ? "Window.Border.Active" : "Window.Border.Inactive");
        PaintRoundedCorners(g, grid, frame, tl, tr, br, bl, border, grid.StrokePixels(Math.Max(1, GetBorderWidth(form))));
    }

    /// <summary>A rectangle with a radius per corner (a uniform radius: the path of the chrome without WindowChrome).</summary>
    internal static GraphicsPath CreateRoundedPath(RectangleF r, float topLeft, float topRight, float bottomRight, float bottomLeft)
    {
        if (topLeft == topRight && topLeft == bottomRight && topLeft == bottomLeft)
        {
            return NTThemePainter.CreateRoundedRectangle(r, topLeft);
        }

        GraphicsPath path = new();
        float limit = Math.Min(r.Width, r.Height);

        // Clockwise from the top left corner; a square corner is a line through its point.
        float d = Math.Min(topLeft * 2, limit);
        if (topLeft > 0.5f && d >= 1)
        {
            path.AddArc(r.X, r.Y, d, d, 180, 90);
        }
        else
        {
            path.AddLine(r.X, r.Y, r.X, r.Y);
        }

        d = Math.Min(topRight * 2, limit);
        if (topRight > 0.5f && d >= 1)
        {
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        }
        else
        {
            path.AddLine(r.Right, r.Y, r.Right, r.Y);
        }

        d = Math.Min(bottomRight * 2, limit);
        if (bottomRight > 0.5f && d >= 1)
        {
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        }
        else
        {
            path.AddLine(r.Right, r.Bottom, r.Right, r.Bottom);
        }

        d = Math.Min(bottomLeft * 2, limit);
        if (bottomLeft > 0.5f && d >= 1)
        {
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        }
        else
        {
            path.AddLine(r.X, r.Bottom, r.X, r.Bottom);
        }

        path.CloseFigure();
        return path;
    }

    /// <summary>
    ///  The frame material of <see cref="WindowChrome.GlassFrameThickness"/> (the caption color) under the content, in
    ///  the client coordinates of <paramref name="g"/>: the bands from the visible window edges, or all of it.
    /// </summary>
    internal static void PaintGlass(Form form, WindowChrome chrome, Graphics g)
    {
        Padding glass = chrome.GlassFrameThickness;
        bool complete = chrome.IsGlassComplete;
        if (!complete && glass == Padding.Empty)
        {
            return;
        }

        Rectangle client = form.NTClientRectangleInWindow;
        Rectangle visible = GetVisibleFrame(form);
        visible.Offset(-client.X, -client.Y);
        bool active = form.Active || !form.TopLevel && form.IsMdiChild && form.MdiParent?.ActiveMdiChildInternal == form;
        using SolidBrush brush = new(CaptionBackColor(active));
        if (complete)
        {
            g.FillRectangle(brush, visible);
            return;
        }

        Rectangle inner = Rectangle.FromLTRB(visible.Left + glass.Left, visible.Top + glass.Top, visible.Right - glass.Right, visible.Bottom - glass.Bottom);
        using Region region = new(visible);
        if (inner.Width > 0 && inner.Height > 0)
        {
            region.Exclude(inner);
        }

        g.FillRegion(brush, region);
    }
}
