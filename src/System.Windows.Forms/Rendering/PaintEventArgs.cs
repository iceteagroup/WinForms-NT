// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Provides data for the <see cref="Control.Paint"/> event. In WinForms-NT the <see cref="Graphics"/> always draws
///  on the managed back buffer of the top-level window, translated to the control's client area and clipped to the
///  area being painted.
/// </summary>
/// <remarks>
///  <para>
///   As in Windows Forms, the arguments are an <see cref="IDeviceContext"/>: the WinForms-NT drawing APIs that take
///   one (TextRenderer, VisualStyleRenderer...) draw on <see cref="Graphics"/>. <see cref="IDeviceContext.GetHdc"/>
///   returns the HDC of the <see cref="Graphics"/>, which only exists on Windows.
///  </para>
/// </remarks>
public class PaintEventArgs : EventArgs, IDisposable, IDeviceContext, INTGraphicsProvider
{
    private Graphics? _graphics;
    private readonly bool _ownsGraphics;

    public PaintEventArgs(Graphics graphics, Rectangle clipRect)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        _graphics = graphics;
        ClipRectangle = clipRect;
    }

    internal PaintEventArgs(Graphics graphics, Rectangle clipRect, bool ownsGraphics)
        : this(graphics, clipRect)
    {
        _ownsGraphics = ownsGraphics;
    }

    /// <summary>The rectangle in which to paint, in client coordinates.</summary>
    public Rectangle ClipRectangle { get; }

    /// <summary>The graphics used to paint.</summary>
    public Graphics Graphics => _graphics ?? throw new ObjectDisposedException(nameof(PaintEventArgs));

    internal Graphics GraphicsInternal => Graphics;

    Graphics INTGraphicsProvider.NTGraphics => Graphics;

    IntPtr IDeviceContext.GetHdc() => _graphics?.GetHdc() ?? IntPtr.Zero;

    void IDeviceContext.ReleaseHdc() => _graphics?.ReleaseHdc();

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    ~PaintEventArgs() => Dispose(false);

    protected virtual void Dispose(bool disposing)
    {
        if (disposing && _ownsGraphics)
        {
            _graphics?.Dispose();
        }

        _graphics = null;
    }
}
