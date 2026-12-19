// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms.VisualStyles;

/// <summary>
///  This class provides full feature parity with UxTheme API.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT has no uxtheme: the calls are answered by the managed theme engine (<see cref="NTVisualStyles"/>)
///   from the current theme. Methods take a <see cref="Graphics"/> where Windows Forms takes an
///   <c>IDeviceContext</c>. Values the theme does not define are returned as zero/empty with
///   <see cref="LastHResult"/> set to E_PROP_ID_UNSUPPORTED, like uxtheme.
///  </para>
/// </remarks>
public sealed partial class VisualStyleRenderer
{
    private const int S_OK = 0;
    private static readonly Dictionary<string, nint> s_handles = new(StringComparer.OrdinalIgnoreCase);
    private int _lastHResult;

    /// <summary>
    ///  Check if visual styles is supported for client area.
    /// </summary>
    private static bool AreClientAreaVisualStylesSupported
        => VisualStyleInformation.IsEnabledByUser
            && (Application.VisualStyleState & VisualStyleState.ClientAreaEnabled) == VisualStyleState.ClientAreaEnabled;

    /// <summary>
    ///  Returns true if visual styles are 1) supported by the OS 2) enabled in the client area
    ///  and 3) currently applied to this application. Otherwise, it returns false. Note that
    ///  if it returns false, attempting to instantiate/use objects of this class
    ///  will result in exceptions being thrown.
    /// </summary>
    public static bool IsSupported => AreClientAreaVisualStylesSupported;

    /// <summary>
    ///  Returns true if the element is defined by the current visual style, else false.
    ///  Note:
    ///  1) Throws an exception if IsSupported is false, since it is illegal to call it in that case.
    ///  2) The underlying API does not validate states. So if you pass in invalid state values,
    ///   we might still return true. When you use an invalid state to render, you get the default
    ///   state instead.
    /// </summary>
    public static bool IsElementDefined(VisualStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        return IsCombinationDefined(element.ClassName, element.Part);
    }

    internal static bool IsCombinationDefined(string className, int part)
    {
        if (!IsSupported)
        {
            throw new InvalidOperationException(VisualStyleInformation.IsEnabledByUser
                ? SR.VisualStylesDisabledInClientArea
                : SR.VisualStyleNotActive);
        }

        // Elements of the VisualStyleElement catalog are always defined (the theme draws an approximation of the
        // ones it does not describe); other class/part combinations must be described by the theme.
        return NTPartKey.IsKnown(className, part) || NTVisualStyles.IsPartDefined(className, part);
    }

    /// <summary>
    ///  Constructor takes a VisualStyleElement.
    /// </summary>
    public VisualStyleRenderer(VisualStyleElement element) : this(element.ClassName, element.Part, element.State)
    {
    }

    /// <summary>
    ///  Constructor takes weakly typed parameters - left for extensibility (using classes, parts or states
    ///  not defined in the VisualStyleElement class.)
    /// </summary>
    public VisualStyleRenderer(string className, int part, int state)
    {
        ArgumentNullException.ThrowIfNull(className);

        if (!IsCombinationDefined(className, part))
        {
            throw new ArgumentException(SR.VisualStylesInvalidCombination);
        }

        Class = className;
        Part = part;
        State = state;
    }

    /// <summary>
    ///  Returns the current _class. Use SetParameters to set.
    /// </summary>
    public string Class { get; private set; }

    /// <summary>
    ///  Returns the current part. Use SetParameters to set.
    /// </summary>
    public int Part { get; private set; }

    /// <summary>
    ///  Returns the current state. Use SetParameters to set.
    /// </summary>
    public int State { get; private set; }

    /// <summary>
    ///  A managed identifier of the theme class (there is no HTHEME in WinForms-NT).
    /// </summary>
    [Obsolete(NTObsoletions.HandleMessage, DiagnosticId = NTObsoletions.DiagnosticId)]
    public IntPtr Handle
    {
        get
        {
            if (!IsSupported)
            {
                throw new InvalidOperationException(VisualStyleInformation.IsEnabledByUser
                    ? SR.VisualStylesDisabledInClientArea
                    : SR.VisualStyleNotActive);
            }

            lock (s_handles)
            {
                if (!s_handles.TryGetValue(Class, out nint handle))
                {
                    handle = 0x7000 + s_handles.Count;
                    s_handles[Class] = handle;
                }

                return handle;
            }
        }
    }

    /// <summary>
    ///  Used to set a new VisualStyleElement on this VisualStyleRenderer instance.
    /// </summary>
    public void SetParameters(VisualStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(element);

        SetParameters(element.ClassName, element.Part, element.State);
    }

    /// <summary>
    ///  Used to set the _class, part and state that the VisualStyleRenderer object references.
    ///  These parameters cannot be set individually.
    ///  This method is present for extensibility.
    /// </summary>
    public void SetParameters(string className, int part, int state)
    {
        if (!IsCombinationDefined(className, part))
        {
            throw new ArgumentException(SR.VisualStylesInvalidCombination);
        }

        Class = className;
        Part = part;
        State = state;
    }

    private T Result<T>(T? value, T fallback) where T : struct
    {
        _lastHResult = value.HasValue ? S_OK : NTVisualStyles.PropertyNotFound;
        return value ?? fallback;
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public void DrawBackground(Graphics dc, Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(dc);

        if (bounds.Width < 0 || bounds.Height < 0)
        {
            return;
        }

        NTVisualStyles.DrawBackground(dc, Class, Part, State, bounds);
        _lastHResult = S_OK;
    }

    /// <summary>Upstream overload for a window handle (per-monitor DPI themes): the handle is ignored.</summary>
    internal void DrawBackground(Graphics dc, Rectangle bounds, nint hwnd) => DrawBackground(dc, bounds);

    /// <summary>Upstream overload for a window handle (per-monitor DPI themes): the handle is ignored.</summary>
    internal Size GetPartSize(Graphics dc, ThemeSizeType type, nint hwnd) => GetPartSize(dc, type);

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public void DrawBackground(Graphics dc, Rectangle bounds, Rectangle clipRectangle)
    {
        ArgumentNullException.ThrowIfNull(dc);

        if (bounds.Width < 0 || bounds.Height < 0 || clipRectangle.Width < 0 || clipRectangle.Height < 0)
        {
            return;
        }

        NTVisualStyles.DrawBackground(dc, Class, Part, State, bounds, clipRectangle);
        _lastHResult = S_OK;
    }

    /// <summary>
    ///  [See win32 equivalent.] Draws a classic 3D edge and returns the content rectangle.
    /// </summary>
    public Rectangle DrawEdge(Graphics dc, Rectangle bounds, Edges edges, EdgeStyle style, EdgeEffects effects)
    {
        ArgumentNullException.ThrowIfNull(dc);
        SourceGenerated.EnumValidator.Validate(edges, nameof(edges));
        SourceGenerated.EnumValidator.Validate(style, nameof(style));
        SourceGenerated.EnumValidator.Validate(effects, nameof(effects));

        _lastHResult = S_OK;

        // BF_ADJUST (0x2000): return the content rectangle.
        return NTClassic.DrawEdge(dc, bounds, (int)style, (int)edges | (int)effects | 0x2000);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    ///  This method uses Graphics.DrawImage as a backup if themed drawing does not work.
    /// </summary>
    public void DrawImage(Graphics g, Rectangle bounds, Image image)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(image);

        if (bounds.Width < 0 || bounds.Height < 0)
        {
            return;
        }

        g.DrawImage(image, bounds);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    ///  This method uses Graphics.DrawImage as a backup if themed drawing does not work.
    /// </summary>
    public void DrawImage(Graphics g, Rectangle bounds, ImageList imageList, int imageIndex)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(imageList);

        ArgumentOutOfRangeException.ThrowIfNegative(imageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(imageIndex, imageList.Images.Count);

        if (bounds.Width < 0 || bounds.Height < 0)
        {
            return;
        }

        imageList.Draw(g, bounds.X, bounds.Y, bounds.Width, bounds.Height, imageIndex);
    }

    /// <summary>
    ///  Given a graphics object and bounds to draw in, this method effectively asks the passed in
    ///  control's parent to draw itself in there.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   Nothing to do in WinForms-NT: the parent has already painted below its children in the same surface.
    ///  </para>
    /// </remarks>
    public void DrawParentBackground(Graphics dc, Rectangle bounds, Control childControl)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(childControl);
        _lastHResult = S_OK;
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public void DrawText(Graphics dc, Rectangle bounds, string? textToDraw) => DrawText(dc, bounds, textToDraw, false);

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public void DrawText(Graphics dc, Rectangle bounds, string? textToDraw, bool drawDisabled)
        => DrawText(dc, bounds, textToDraw, drawDisabled, TextFormatFlags.HorizontalCenter);

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public void DrawText(Graphics dc, Rectangle bounds, string? textToDraw, bool drawDisabled, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(dc);

        if (bounds.Width < 0 || bounds.Height < 0)
        {
            return;
        }

        if (!string.IsNullOrEmpty(textToDraw))
        {
            NTVisualStyles.DrawText(dc, Class, Part, State, bounds, textToDraw, drawDisabled, flags);
            _lastHResult = S_OK;
        }
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Rectangle GetBackgroundContentRectangle(Graphics dc, Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(dc);

        if (bounds.Width < 0 || bounds.Height < 0)
        {
            return Rectangle.Empty;
        }

        _lastHResult = S_OK;
        return NTVisualStyles.GetContentRectangle(Class, Part, State, bounds);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Rectangle GetBackgroundExtent(Graphics dc, Rectangle contentBounds)
    {
        ArgumentNullException.ThrowIfNull(dc);

        if (contentBounds.Width < 0 || contentBounds.Height < 0)
        {
            return Rectangle.Empty;
        }

        _lastHResult = S_OK;
        return NTVisualStyles.GetBackgroundExtent(Class, Part, State, contentBounds);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    ///  Returns null if the element is rectangular (uxtheme returns no region for those either).
    /// </summary>
    public Region? GetBackgroundRegion(Graphics dc, Rectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(dc);

        if (bounds.Width < 0 || bounds.Height < 0)
        {
            return null;
        }

        _lastHResult = S_OK;
        using GraphicsPath? path = NTVisualStyles.GetBackgroundPath(Class, Part, State, bounds);
        return path is null ? new Region(bounds) : new Region(path);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public bool GetBoolean(BooleanProperty prop)
    {
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        return Result(NTVisualStyles.GetBoolean(Class, Part, State, prop), false);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Color GetColor(ColorProperty prop)
    {
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        return Result(NTVisualStyles.GetColor(Class, Part, State, prop), Color.Black);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public int GetEnumValue(EnumProperty prop)
    {
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        return Result(NTVisualStyles.GetEnumValue(Class, Part, State, prop), 0);
    }

    /// <summary>
    ///  [See win32 equivalent.] Themes have no image files: returns the "strings" value of the theme, if any.
    /// </summary>
    public string GetFilename(FilenameProperty prop)
    {
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        string? value = NTVisualStyles.GetString(Class, Part, State, prop.ToString());
        _lastHResult = value is null ? NTVisualStyles.PropertyNotFound : S_OK;
        return value ?? string.Empty;
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Font? GetFont(Graphics dc, FontProperty prop)
    {
        ArgumentNullException.ThrowIfNull(dc);
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));

        Font? font = NTVisualStyles.GetFont(Class, Part, State, prop);
        _lastHResult = font is null ? NTVisualStyles.PropertyNotFound : S_OK;
        return font;
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public int GetInteger(IntegerProperty prop)
    {
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        return Result(NTVisualStyles.GetInteger(Class, Part, State, prop), 0);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Size GetPartSize(Graphics dc, ThemeSizeType type)
    {
        ArgumentNullException.ThrowIfNull(dc);
        SourceGenerated.EnumValidator.Validate(type, nameof(type));

        _lastHResult = S_OK;
        return NTVisualStyles.GetPartSize(Class, Part, State, null, type);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Size GetPartSize(Graphics dc, Rectangle bounds, ThemeSizeType type)
    {
        ArgumentNullException.ThrowIfNull(dc);
        SourceGenerated.EnumValidator.Validate(type, nameof(type));

        _lastHResult = S_OK;
        return NTVisualStyles.GetPartSize(Class, Part, State, bounds, type);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Point GetPoint(PointProperty prop)
    {
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        return Result(NTVisualStyles.GetPoint(Class, Part, State, prop), Point.Empty);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Padding GetMargins(Graphics dc, MarginProperty prop)
    {
        ArgumentNullException.ThrowIfNull(dc);
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        return Result(NTVisualStyles.GetMargins(Class, Part, State, prop), Padding.Empty);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public string GetString(StringProperty prop)
    {
        SourceGenerated.EnumValidator.Validate(prop, nameof(prop));
        string? value = NTVisualStyles.GetString(Class, Part, State, prop.ToString());
        _lastHResult = value is null ? NTVisualStyles.PropertyNotFound : S_OK;
        return value ?? string.Empty;
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Rectangle GetTextExtent(Graphics dc, string textToDraw, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(dc);
        textToDraw.ThrowIfNullOrEmpty();

        _lastHResult = S_OK;
        return NTVisualStyles.GetTextExtent(dc, Class, Part, State, null, textToDraw, flags);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public Rectangle GetTextExtent(Graphics dc, Rectangle bounds, string textToDraw, TextFormatFlags flags)
    {
        ArgumentNullException.ThrowIfNull(dc);
        textToDraw.ThrowIfNullOrEmpty();

        _lastHResult = S_OK;
        return NTVisualStyles.GetTextExtent(dc, Class, Part, State, bounds, textToDraw, flags);
    }

    /// <summary>
    ///  [See win32 equivalent.] The metrics of the element font, measured with System.Drawing.
    /// </summary>
    public TextMetrics GetTextMetrics(Graphics dc)
    {
        ArgumentNullException.ThrowIfNull(dc);

        Font font = NTVisualStyles.GetTextFont(Class, Part, State);
        FontFamily family = font.FontFamily;
        float scale = font.Size * dc.DpiY / 72f / family.GetEmHeight(font.Style);
        int ascent = (int)Math.Round(family.GetCellAscent(font.Style) * scale);
        int descent = (int)Math.Round(family.GetCellDescent(font.Style) * scale);
        int lineSpacing = (int)Math.Round(family.GetLineSpacing(font.Style) * scale);
        Size average = TextRenderer.MeasureText(dc, "x", font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
        Size widest = TextRenderer.MeasureText(dc, "W", font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);

        _lastHResult = S_OK;
        return new TextMetrics
        {
            Height = ascent + descent,
            Ascent = ascent,
            Descent = descent,
            InternalLeading = Math.Max(0, ascent + descent - (int)Math.Round(font.Size * dc.DpiY / 72f)),
            ExternalLeading = Math.Max(0, lineSpacing - ascent - descent),
            AverageCharWidth = average.Width,
            MaxCharWidth = widest.Width,
            Weight = font.Bold ? 700 : 400,
            Italic = font.Italic,
            Underlined = font.Underline,
            StruckOut = font.Strikeout,
            DigitizedAspectX = 96,
            DigitizedAspectY = 96,
            FirstChar = ' ',
            LastChar = '￼',
            DefaultChar = '?',
            BreakChar = ' ',
            PitchAndFamily = TextMetricsPitchAndFamilyValues.Vector | TextMetricsPitchAndFamilyValues.TrueType,
            CharSet = TextMetricsCharacterSet.Default,
        };
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public HitTestCode HitTestBackground(Graphics dc, Rectangle backgroundRectangle, Point pt, HitTestOptions options)
    {
        ArgumentNullException.ThrowIfNull(dc);
        _lastHResult = S_OK;
        return NTVisualStyles.HitTest(Class, Part, State, backgroundRectangle, pt, options);
    }

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public HitTestCode HitTestBackground(Graphics g, Rectangle backgroundRectangle, Region region, Point pt, HitTestOptions options)
    {
        ArgumentNullException.ThrowIfNull(g);
        ArgumentNullException.ThrowIfNull(region);

        if (!region.IsVisible(pt, g))
        {
            _lastHResult = S_OK;
            return HitTestCode.Nowhere;
        }

        return HitTestBackground(g, backgroundRectangle, pt, options);
    }

    /// <summary>
    ///  [See win32 equivalent.] Regions handles do not exist: <paramref name="hRgn"/> is ignored.
    /// </summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    public HitTestCode HitTestBackground(Graphics dc, Rectangle backgroundRectangle, IntPtr hRgn, Point pt, HitTestOptions options)
        => HitTestBackground(dc, backgroundRectangle, pt, options);

    /// <summary>
    ///  [See win32 equivalent.]
    /// </summary>
    public bool IsBackgroundPartiallyTransparent() => NTVisualStyles.IsPartiallyTransparent(Class, Part, State);

    /// <summary>
    ///  This is similar to GetLastError in Win32. It returns the last error code from a uxtheme call.
    /// </summary>
    public int LastHResult => _lastHResult;
}
