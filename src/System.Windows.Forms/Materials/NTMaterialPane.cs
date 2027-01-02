// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms.Animation;

namespace System.Windows.Forms;

/// <summary>
///  The material of one control (<see cref="Nt"/>): what it looks like now, and how it is drawn. <see cref="NTPainter"/>
///  draws it at the place of the control in the z-order, on what is painted so far, before the control paints itself.
/// </summary>
/// <remarks>
///  The glass reads the back buffer. So what is behind a pane, and around it as far as its blur and its shadow reach, is
///  always painted again together with the pane: <see cref="Extend"/> lets every invalid rectangle that touches one cover
///  all of it. Nothing else has to know about glass.
/// </remarks>
internal sealed class NTMaterialPane
{
    private const int FadeMilliseconds = 160;

    // The brightness (0 to 1) a bar turns dark below, and light above; between the two it stays as it is (no flicker).
    private const float DarkBelow = 0.36f;
    private const float LightAbove = 0.5f;

    private static readonly Lock s_lock = new();
    private static readonly List<WeakReference<NTMaterialPane>> s_all = [];

    private readonly Control _control;
    private NTTimer? _fadeTimer;
    private long _fadeStart;
    private float _fadeFrom;
    private float _darkness;
    private bool _painted;
    private int _paintedReach;
    private bool _notifying;

    private NTMaterialPane(Control control) => _control = control;

    /// <summary>Whether any control of the process ever was glass: the others do not look further.</summary>
    internal static bool InUse { get; private set; }

    internal SurfaceMaterial? Material { get; set; }

    /// <summary>Whether the control shows glass, and not a solid surface.</summary>
    internal bool IsActive { get; private set; }

    internal bool IsDark { get; private set; }

    /// <summary>The color of text on the control, when it has none of its own.</summary>
    internal Color ForeColor => IsActive ? (IsDark ? Color.White : Color.Black) : SystemColors.WindowText;

    /// <summary>The background color the controls in the control inherit.</summary>
    internal Color InheritedBackColor => IsActive ? Color.Transparent : SolidColor;

    private Color SolidColor => _control.NTHasBackColor && _control.BackColor is { A: > 0 } color ? color : SystemColors.Window;

    /// <summary>How far the glass draws and reads past the control, in logical pixels.</summary>
    internal int Reach => IsActive ? (int)MathF.Ceiling(Material is MetalMaterial ? NTMetalPainter.Margin : Style.Margin) + 1 : 0;

    private bool Follows => IsActive && Material is BackdropMaterial { FollowsPicture: true };

    /// <summary>Makes <paramref name="control"/> of <paramref name="material"/>, or gives it its own background again.</summary>
    internal static void Set(Control control, SurfaceMaterial? material)
    {
        NTMaterialPane? pane = control.NTMaterial;
        if (pane?.Material == material)
        {
            return;
        }

        int reach = pane?.Reach ?? 0;
        if (material is null)
        {
            pane!._fadeTimer?.Stop();
            pane.IsActive = false;
            pane.Material = null;
            lock (s_lock)
            {
                s_all.RemoveAll(w => !w.TryGetTarget(out NTMaterialPane? p) || p == pane);
            }

            control.NTMaterial = null;
        }
        else
        {
            if (pane is null)
            {
                pane = new NTMaterialPane(control);
                InUse = true;
                lock (s_lock)
                {
                    s_all.RemoveAll(static w => !w.TryGetTarget(out NTMaterialPane? p) || p._control.IsDisposed);
                    s_all.Add(new WeakReference<NTMaterialPane>(pane));
                }

                control.NTMaterial = pane;
            }

            pane.Material = material;
            pane.Update();
        }

        control.NTInvalidateMaterial(Math.Max(reach, pane.Reach));
        control.NTNotifyMaterialChanged();
    }

    /// <summary>A setting of the system or the process changed.</summary>
    internal static void UpdateAll()
    {
        foreach (NTMaterialPane pane in All())
        {
            Control control = pane._control;
            if (control.IsHandleCreated && control.InvokeRequired)
            {
                control.BeginInvoke(pane.Refresh);
            }
            else
            {
                pane.Refresh();
            }
        }
    }

    /// <summary>A property of <paramref name="material"/> changed: the controls made of it show it.</summary>
    internal static void OnMaterialChanged(SurfaceMaterial material)
    {
        if (!InUse)
        {
            return;
        }

        foreach (NTMaterialPane pane in All())
        {
            if (pane.Material == material)
            {
                // The old look may have reached further.
                int reach = Math.Max(pane._paintedReach, pane.Reach);
                pane.Update();
                pane._control.NTInvalidateMaterial(reach);
                pane._control.NTNotifyMaterialChanged();
            }
        }
    }

    private static NTMaterialPane[] All()
    {
        lock (s_lock)
        {
            List<NTMaterialPane> panes = [];
            foreach (WeakReference<NTMaterialPane> reference in s_all)
            {
                if (reference.TryGetTarget(out NTMaterialPane? pane) && !pane._control.IsDisposed)
                {
                    panes.Add(pane);
                }
            }

            return [.. panes];
        }
    }

    /// <summary>The theme, a setting or the material changed.</summary>
    internal void Refresh()
    {
        int reach = Reach;
        bool active = IsActive, dark = IsDark;
        Update();
        if (active != IsActive || dark != IsDark)
        {
            _control.NTInvalidateMaterial(Math.Max(reach, Reach));
            _control.NTNotifyMaterialChanged();
        }
    }

    private void Update()
    {
        using NTTheme.Scope scope = NTTheme.Enter(_control);
        bool was = IsActive;
        MetalMaterial? metal = Material as MetalMaterial;
        IsActive = Material is not null && !SystemInformation.HighContrast
            && (metal is not null || (!Nt.PreferSolid && !NTPlatform.Current.PrefersReducedTransparency));
        bool dark = Material switch
        {
            MetalMaterial => NTMetalPainter.IsDark(NTTheme.Resolve(metal!.Color)),
            BackdropMaterial { Appearance: MaterialAppearance.Light } => false,
            BackdropMaterial { Appearance: MaterialAppearance.Dark } => true,
            _ when Follows && was => IsDark,
            _ => NTTheme.Current.IsDark,
        };
        if (!was)
        {
            _painted = false;
        }

        _fadeTimer?.Stop();
        IsDark = dark;
        _darkness = dark ? 1 : 0;
    }

    private float CornerRadius => _control.LogicalToDeviceUnits(_control.NTCornerRadius >= 0 ? _control.NTCornerRadius : NTTheme.GetMetric("MaterialCornerRadius", 8));

    private GlassStyle Style => ((BackdropMaterial)Material!).GetStyle(_darkness);

    /// <summary>
    ///  Draws the glass, or the solid surface, of the control on what is painted so far; <paramref name="bounds"/> is the
    ///  control in the coordinates of <paramref name="g"/>, which has the clip to draw in. <paramref name="behind"/>:
    ///  whether <paramref name="g"/> has the picture behind the control (not in a layer or a bitmap of its own).
    /// </summary>
    internal void Paint(Graphics g, Rectangle bounds, bool behind)
    {
        using NTTheme.Scope scope = NTTheme.Enter(_control);
        if (!IsActive)
        {
            PaintSolid(g, bounds);
            return;
        }

        if (Material is MetalMaterial metal)
        {
            _paintedReach = Reach;
            NTMetalPainter.Draw(g, bounds, CornerRadius, NTTheme.Resolve(metal.Color), metal.Finish == MetalFinish.Polished, metal.Highlight);
            return;
        }

        if (!behind)
        {
            // Nothing to look through: the tint, thicker.
            Color tint = Style.Tint;
            using GraphicsPath shape = Shape(bounds, CornerRadius);
            using SolidBrush brush = new(Color.FromArgb(255 - (int)((255 - tint.A) * 0.4f), tint));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPath(brush, shape);
            return;
        }

        if (Follows && ImageEffects.MeasureBrightness(g, bounds) is { } brightness)
        {
            brightness = ((BackdropMaterial)Material!).Over(brightness);
            bool dark = IsDark ? brightness < LightAbove : brightness < DarkBelow;
            if (dark != IsDark)
            {
                IsDark = dark;
                StartFade();
                Notify();
            }
        }

        _painted = true;
        _paintedReach = Reach;
        ImageEffects.DrawGlass(g, bounds, CornerRadius, Style);
    }

    private void PaintSolid(Graphics g, Rectangle bounds)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath shape = Shape(new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1, bounds.Height - 1), CornerRadius);
        using SolidBrush brush = new(NTTheme.Resolve(SolidColor));
        g.FillPath(brush, shape);
        using Pen pen = new(NTTheme.Resolve(SystemColors.ActiveBorder));
        g.DrawPath(pen, shape);
    }

    /// <summary>
    ///  Shows the state of a part of the control (a button of a tool strip, the button itself): pressed, checked or under
    ///  the mouse.
    /// </summary>
    internal void PaintState(Graphics g, Rectangle bounds, bool hot, bool pressed, bool isChecked)
    {
        int alpha = pressed ? 46 : isChecked ? 31 : hot ? 15 : 0;
        if (alpha == 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        using NTTheme.Scope scope = NTTheme.Enter(_control);
        GraphicsState state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath shape = Shape(bounds, CornerRadius);
        using SolidBrush brush = new(Color.FromArgb(isChecked && hot && !pressed ? alpha + 10 : alpha, NTTheme.Resolve(ForeColor)));
        g.FillPath(brush, shape);
        g.Restore(state);
    }

    private static GraphicsPath Shape(RectangleF bounds, float radius)
    {
        GraphicsPath path = new();
        radius = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2);
        if (radius > 0)
        {
            path.AddRoundedRectangle(bounds, new SizeF(2 * radius, 2 * radius));
        }
        else
        {
            path.AddRectangle(bounds);
        }

        return path;
    }

    private void StartFade()
    {
        float target = IsDark ? 1 : 0;
        if (!_painted || AnimationSettings.IsReducedMotion)
        {
            // The first time it is shown, or without motion: as it is.
            _darkness = target;
            return;
        }

        _fadeFrom = _darkness;
        _fadeStart = Environment.TickCount64;
        _fadeTimer ??= new NTTimer(OnFade) { Interval = 15 };
        _fadeTimer.Start();
    }

    private void OnFade()
    {
        float target = IsDark ? 1 : 0;
        float t = Math.Clamp((Environment.TickCount64 - _fadeStart) / (float)FadeMilliseconds, 0, 1);
        _darkness = _fadeFrom + ((target - _fadeFrom) * t);
        if (t >= 1 || _control.IsDisposed || !_control.Visible)
        {
            _darkness = target;
            _fadeTimer!.Stop();
        }

        _control.NTInvalidateMaterial(0);
    }

    /// <summary>Tells the control and the ones in it that their text color changed, after the paint that found out.</summary>
    private void Notify()
    {
        if (_notifying || !_control.IsHandleCreated)
        {
            return;
        }

        _notifying = true;
        _control.BeginInvoke(() =>
        {
            _notifying = false;
            if (!_control.IsDisposed)
            {
                _control.NTNotifyMaterialChanged();
            }
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // Invalid areas
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The area of the surface of <paramref name="window"/> the glass draws and reads; empty when it shows none.</summary>
    private Rectangle AreaIn(NTTopLevelWindow window)
    {
        if (!IsActive || !_control.IsHandleCreated || _control.NTTopLevel != window || !_control.NTIsVisibleOnScreen)
        {
            return Rectangle.Empty;
        }

        int reach = Reach;
        Rectangle bounds = new(_control.NTWindowOriginOnSurface, _control.Size);
        if (NTControlVisual.ActiveCount > 0)
        {
            bounds = NTControlVisual.MapInvalidation(_control, bounds, includeSelf: true);
            if (bounds.IsEmpty)
            {
                return bounds;
            }
        }

        bounds.Inflate(reach, reach);
        bounds.Intersect(new Rectangle(Point.Empty, window.Root.Size));
        return bounds.Width > 0 && bounds.Height > 0 ? bounds : Rectangle.Empty;
    }

    /// <summary>
    ///  The rectangles to paint for the invalid <paramref name="rects"/> of <paramref name="window"/>: one that touches a
    ///  pane covers all of it.
    /// </summary>
    internal static Rectangle[] Extend(NTTopLevelWindow window, Rectangle[] rects)
    {
        if (!InUse)
        {
            return rects;
        }

        FollowSettings();
        List<Rectangle> areas = [];
        foreach (NTMaterialPane pane in All())
        {
            if (pane.AreaIn(window) is { IsEmpty: false } area)
            {
                areas.Add(area);
            }
        }

        if (areas.Count == 0)
        {
            return rects;
        }

        List<Rectangle> result = [];
        foreach (Rectangle r in rects)
        {
            Rectangle rect = r;
            for (bool grown = true; grown;)
            {
                grown = false;
                foreach (Rectangle area in areas)
                {
                    if (rect.IntersectsWith(area) && !rect.Contains(area))
                    {
                        rect = Rectangle.Union(rect, area);
                        grown = true;
                    }
                }
            }

            if (!result.Exists(other => other.Contains(rect)))
            {
                result.RemoveAll(rect.Contains);
                result.Add(rect);
            }
        }

        return [.. result];
    }

    /// <summary>Notices, about once a second while something is painted, that the system wants less transparency or more contrast.</summary>
    private static void FollowSettings()
    {
        if (Environment.TickCount64 - s_settingsRead < 1000)
        {
            return;
        }

        s_settingsRead = Environment.TickCount64;
        (bool, bool) settings = (SystemInformation.HighContrast, NTPlatform.Current.PrefersReducedTransparency);
        if (settings != s_settings)
        {
            s_settings = settings;
            foreach (NTMaterialPane pane in All())
            {
                if (pane._control.IsHandleCreated)
                {
                    pane._control.BeginInvoke(pane.Refresh);
                }
            }
        }
    }

    private static long s_settingsRead;
    private static (bool HighContrast, bool ReducedTransparency) s_settings;

    /// <summary>Whether a control inside <paramref name="container"/> is glass.</summary>
    internal static bool AnyIn(Control container) => InUse && All().Any(pane => pane.IsActive && container.Contains(pane._control));

    /// <summary>The areas of the surface where glass is over <paramref name="area"/>, a part of it that scrolls under <paramref name="scrolled"/>.</summary>
    internal static List<Rectangle>? Over(Control scrolled, Rectangle area)
    {
        List<Rectangle>? found = null;
        if (InUse && scrolled.NTTopLevel is { } window)
        {
            foreach (NTMaterialPane pane in All())
            {
                if (pane.AreaIn(window) is { IsEmpty: false } glass && glass.IntersectsWith(area))
                {
                    (found ??= []).Add(glass);
                }
            }
        }

        return found;
    }
}
