// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Coordinate conversions for desktop backends whose window system works in its own units (pixels on Windows and
///  X11, points on macOS and Wayland) while WinForms-NT works in logical 96-DPI units. A <em>factor</em> is the number
///  of native window-system units per logical unit (the display scale divided by the pixel density: 1.5 at 150 % on
///  Windows, 1 on a Retina Mac where the pixel density does the scaling). No native code: pure functions, unit tested.
/// </summary>
public static class DesktopScaling
{
    /// <summary>The environment variable that forces the device scale (surface pixels per logical unit) of all windows.</summary>
    public const string ScaleOverrideVariable = "WINFORMS_NT_SCALE";

    /// <summary>
    ///  Parses a scale override: a number ("2", "1.5") or a percentage ("150%"), between 0.25 and 8. Returns
    ///  <see langword="null"/> for an empty or invalid value.
    /// </summary>
    public static float? ParseScale(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        value = value.Trim();
        bool percent = value.EndsWith('%');
        if (percent)
        {
            value = value[..^1].TrimEnd();
        }

        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float scale) || !float.IsFinite(scale))
        {
            return null;
        }

        if (percent)
        {
            scale /= 100f;
        }

        return scale is >= 0.25f and <= 8f ? scale : null;
    }

    /// <summary>A length (width, height) in native units: rounded up, like the back buffer of the window.</summary>
    public static int ToNativeLength(int logical, float factor)
        => factor == 1f || logical == 0 ? logical : (int)Math.Ceiling((logical * (double)factor) - 0.001);

    /// <summary>A native length in logical units: the largest logical length that <see cref="ToNativeLength"/> maps into it.</summary>
    public static int ToLogicalLength(int native, float factor)
        => factor == 1f ? native : (int)Math.Floor((native / (double)factor) + 0.001);

    public static Size ToNativeSize(Size logical, float factor)
        => new(ToNativeLength(logical.Width, factor), ToNativeLength(logical.Height, factor));

    public static Size ToLogicalSize(Size native, float factor)
        => new(ToLogicalLength(native.Width, factor), ToLogicalLength(native.Height, factor));

    /// <summary>A position inside a window (mouse, touch, hit test) in logical units.</summary>
    public static Point ToLogicalPoint(float x, float y, float factor)
        => factor == 1f
            ? new Point((int)x, (int)y)
            : new Point((int)Math.Floor(x / factor), (int)Math.Floor(y / factor));

    /// <summary>A rectangle inside a window (the caret for the IME) in native units: covers the logical rectangle.</summary>
    public static Rectangle ToNativeRectangle(Rectangle logical, float factor)
    {
        if (factor == 1f)
        {
            return logical;
        }

        int left = (int)Math.Floor(logical.Left * (double)factor);
        int top = (int)Math.Floor(logical.Top * (double)factor);
        int right = (int)Math.Ceiling((logical.Right * (double)factor) - 0.001);
        int bottom = (int)Math.Ceiling((logical.Bottom * (double)factor) - 0.001);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }
}

/// <summary>A monitor as the window system reports it: bounds and working area in native units, and its factor.</summary>
public readonly record struct NativeScreen(Rectangle Bounds, Rectangle WorkingArea, float Factor);

/// <summary>
///  The virtual desktop in logical units, composed from monitors with different factors. Each monitor keeps its
///  logical size (native size / factor). The primary monitor keeps its origin (divided by its factor); every other
///  monitor that touches an already placed one in native coordinates is placed against the same edge in logical
///  coordinates, with its offset along that edge converted by the placed monitor's factor, so that adjacent monitors
///  stay adjacent without gaps or overlaps. A monitor that touches none is placed at its native origin divided by its
///  own factor. With a single factor everywhere this is a uniform scale (the identity at factor 1). Points map
///  through the monitor that contains them (or the nearest one).
/// </summary>
public sealed class ScreenLayout
{
    private readonly NativeScreen[] _native;
    private readonly Rectangle[] _bounds;
    private readonly Rectangle[] _workingAreas;
    private readonly bool _identity;

    public ScreenLayout(IReadOnlyList<NativeScreen> screens, int primary = 0)
    {
        _native = [.. screens];
        _bounds = new Rectangle[_native.Length];
        _workingAreas = new Rectangle[_native.Length];
        _identity = _native.All(s => s.Factor == 1f);
        if (_native.Length == 0)
        {
            return;
        }

        primary = Math.Clamp(primary, 0, _native.Length - 1);
        bool[] placed = new bool[_native.Length];
        Place(primary, Scaled(_native[primary].Bounds.Location, _native[primary].Factor));
        placed[primary] = true;
        int remaining = _native.Length - 1;
        while (remaining > 0)
        {
            bool progress = false;
            for (int s = 0; s < _native.Length; s++)
            {
                if (!placed[s] && FindAdjacentOrigin(s, placed) is Point origin)
                {
                    Place(s, origin);
                    placed[s] = true;
                    remaining--;
                    progress = true;
                }
            }

            if (!progress)
            {
                int s = Array.IndexOf(placed, false);
                Place(s, Scaled(_native[s].Bounds.Location, _native[s].Factor));
                placed[s] = true;
                remaining--;
            }
        }
    }

    public int Count => _native.Length;

    /// <summary>The logical bounds of monitor <paramref name="index"/>.</summary>
    public Rectangle GetBounds(int index) => _bounds[index];

    /// <summary>The logical working area of monitor <paramref name="index"/>.</summary>
    public Rectangle GetWorkingArea(int index) => _workingAreas[index];

    public NativeScreen GetNative(int index) => _native[index];

    /// <summary>The monitor that contains <paramref name="logical"/> (or the nearest one); -1 when there is none.</summary>
    public int ScreenFromLogical(Point logical) => Nearest(_bounds, logical);

    /// <summary>The monitor that contains <paramref name="native"/> (or the nearest one); -1 when there is none.</summary>
    public int ScreenFromNative(Point native) => Nearest(_native.Select(s => s.Bounds).ToArray(), native);

    /// <summary>The factor of the monitor that contains <paramref name="logical"/> (1 without monitors).</summary>
    public float FactorAt(Point logical)
    {
        int index = ScreenFromLogical(logical);
        return index < 0 ? 1f : _native[index].Factor;
    }

    /// <summary>A logical screen position in native window-system coordinates.</summary>
    public Point ToNative(Point logical)
    {
        int index = _identity ? -1 : ScreenFromLogical(logical);
        if (index < 0)
        {
            return logical;
        }

        Rectangle l = _bounds[index];
        NativeScreen n = _native[index];
        return new Point(
            n.Bounds.X + (int)Math.Round((logical.X - l.X) * (double)n.Factor),
            n.Bounds.Y + (int)Math.Round((logical.Y - l.Y) * (double)n.Factor));
    }

    /// <summary>A native screen position in logical coordinates.</summary>
    public Point ToLogical(Point native)
    {
        int index = _identity ? -1 : ScreenFromNative(native);
        if (index < 0)
        {
            return native;
        }

        Rectangle l = _bounds[index];
        NativeScreen n = _native[index];
        return new Point(
            l.X + (int)Math.Round((native.X - n.Bounds.X) / (double)n.Factor),
            l.Y + (int)Math.Round((native.Y - n.Bounds.Y) / (double)n.Factor));
    }

    private static Point Scaled(Point native, float factor)
        => factor == 1f ? native : new Point((int)Math.Round(native.X / (double)factor), (int)Math.Round(native.Y / (double)factor));

    private void Place(int index, Point origin)
    {
        NativeScreen n = _native[index];
        Size size = DesktopScaling.ToLogicalSize(n.Bounds.Size, n.Factor);
        _bounds[index] = new Rectangle(origin, size);

        // The working area keeps its insets (task bars, docks) converted by the monitor's factor.
        Rectangle wa = n.WorkingArea.IsEmpty ? n.Bounds : n.WorkingArea;
        int left = origin.X + DesktopScaling.ToLogicalLength(Math.Max(0, wa.Left - n.Bounds.Left), n.Factor);
        int top = origin.Y + DesktopScaling.ToLogicalLength(Math.Max(0, wa.Top - n.Bounds.Top), n.Factor);
        int right = origin.X + size.Width - DesktopScaling.ToLogicalLength(Math.Max(0, n.Bounds.Right - wa.Right), n.Factor);
        int bottom = origin.Y + size.Height - DesktopScaling.ToLogicalLength(Math.Max(0, n.Bounds.Bottom - wa.Bottom), n.Factor);
        _workingAreas[index] = Rectangle.FromLTRB(left, top, Math.Max(left, right), Math.Max(top, bottom));
    }

    private Point? FindAdjacentOrigin(int s, bool[] placed)
    {
        Rectangle ns = _native[s].Bounds;
        Size size = DesktopScaling.ToLogicalSize(ns.Size, _native[s].Factor);
        for (int p = 0; p < _native.Length; p++)
        {
            if (!placed[p])
            {
                continue;
            }

            Rectangle np = _native[p].Bounds;
            Rectangle lp = _bounds[p];
            double f = _native[p].Factor;
            bool vertical = ns.Top < np.Bottom && ns.Bottom > np.Top;
            bool horizontal = ns.Left < np.Right && ns.Right > np.Left;
            int alongY = lp.Y + (int)Math.Round((ns.Y - np.Y) / f);
            int alongX = lp.X + (int)Math.Round((ns.X - np.X) / f);
            if (vertical && ns.Left == np.Right)
            {
                return new Point(lp.Right, alongY);
            }

            if (vertical && ns.Right == np.Left)
            {
                return new Point(lp.Left - size.Width, alongY);
            }

            if (horizontal && ns.Top == np.Bottom)
            {
                return new Point(alongX, lp.Bottom);
            }

            if (horizontal && ns.Bottom == np.Top)
            {
                return new Point(alongX, lp.Top - size.Height);
            }
        }

        return null;
    }

    private static int Nearest(Rectangle[] rects, Point point)
    {
        int best = -1;
        long bestDistance = long.MaxValue;
        for (int i = 0; i < rects.Length; i++)
        {
            Rectangle r = rects[i];
            if (r.Contains(point))
            {
                return i;
            }

            long dx = point.X < r.Left ? r.Left - point.X : point.X >= r.Right ? point.X - r.Right + 1 : 0;
            long dy = point.Y < r.Top ? r.Top - point.Y : point.Y >= r.Bottom ? point.Y - r.Bottom + 1 : 0;
            long distance = (dx * dx) + (dy * dy);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }
}
