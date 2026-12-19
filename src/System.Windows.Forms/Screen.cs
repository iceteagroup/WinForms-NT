// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>Represents a display device or multiple display devices on a single system.</summary>
public class Screen
{
    private readonly PlatformScreen _screen;

    private Screen(PlatformScreen screen) => _screen = screen;

    public static Screen[] AllScreens => [.. NTPlatform.Current.GetScreens().Select(s => new Screen(s))];

    public static Screen? PrimaryScreen
    {
        get
        {
            IReadOnlyList<PlatformScreen> screens = NTPlatform.Current.GetScreens();
            PlatformScreen? primary = screens.FirstOrDefault(s => s.Primary) ?? screens.FirstOrDefault();
            return primary is null ? null : new Screen(primary);
        }
    }

    public int BitsPerPixel => _screen.BitsPerPixel;

    public Rectangle Bounds => _screen.Bounds;

    public string DeviceName => _screen.DeviceName;

    public bool Primary => _screen.Primary;

    public Rectangle WorkingArea => _screen.WorkingArea;

    /// <summary>The scale factor of the display (1 = 96 DPI).</summary>
    internal float Scale => _screen.Scale;

    public static Screen FromPoint(Point point)
    {
        foreach (Screen screen in AllScreens)
        {
            if (screen.Bounds.Contains(point))
            {
                return screen;
            }
        }

        return NearestTo(new Rectangle(point, new Size(1, 1)));
    }

    public static Screen FromRectangle(Rectangle rect)
    {
        Screen? best = null;
        long bestArea = -1;
        foreach (Screen screen in AllScreens)
        {
            Rectangle intersection = Rectangle.Intersect(screen.Bounds, rect);
            long area = (long)intersection.Width * intersection.Height;
            if (area > bestArea)
            {
                best = screen;
                bestArea = area;
            }
        }

        return bestArea > 0 && best is not null ? best : NearestTo(rect);
    }

    public static Screen FromControl(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        Control top = control.TopMostParent;
        Rectangle bounds = top.NTOwnWindow is { } window ? window.Window.Bounds : control.RectangleToScreen(control.ClientRectangle);
        return FromRectangle(bounds);
    }

    public static Screen FromHandle(IntPtr hwnd)
        => Control.FromHandle(hwnd) is { } control ? FromControl(control) : PrimaryScreen!;

    public static Rectangle GetWorkingArea(Point pt) => FromPoint(pt).WorkingArea;

    public static Rectangle GetWorkingArea(Rectangle rect) => FromRectangle(rect).WorkingArea;

    public static Rectangle GetWorkingArea(Control ctl) => FromControl(ctl).WorkingArea;

    public static Rectangle GetBounds(Point pt) => FromPoint(pt).Bounds;

    public static Rectangle GetBounds(Rectangle rect) => FromRectangle(rect).Bounds;

    public static Rectangle GetBounds(Control ctl) => FromControl(ctl).Bounds;

    private static Screen NearestTo(Rectangle rect)
    {
        Screen? best = null;
        double bestDistance = double.MaxValue;
        Point center = new(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        foreach (Screen screen in AllScreens)
        {
            Rectangle b = screen.Bounds;
            double dx = Math.Max(0, Math.Max(b.Left - center.X, center.X - b.Right));
            double dy = Math.Max(0, Math.Max(b.Top - center.Y, center.Y - b.Bottom));
            double distance = dx * dx + dy * dy;
            if (distance < bestDistance)
            {
                best = screen;
                bestDistance = distance;
            }
        }

        return best ?? PrimaryScreen!;
    }

    public override bool Equals(object? obj) => obj is Screen other && other.DeviceName == DeviceName && other.Bounds == Bounds;

    public override int GetHashCode() => HashCode.Combine(DeviceName, Bounds);

    public override string ToString()
        => $"{GetType().Name}[Bounds={Bounds} WorkingArea={WorkingArea} Primary={Primary} DeviceName={DeviceName}]";
}
