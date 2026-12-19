// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  A monitor (<c>wl_output</c>, with its <c>zxdg_output_v1</c> when the compositor has xdg-output): the mode in pixels,
///  the integer scale, the name, and with xdg-output the logical position and size (the only place where Wayland tells
///  where a monitor is in the desktop).
/// </summary>
internal sealed unsafe class WaylandOutput
{
    private WlProxy? _xdgOutput;

    internal WaylandOutput(uint globalName, WlProxy proxy)
    {
        GlobalName = globalName;
        Proxy = proxy;
        proxy.Tag = this;
        proxy.Handler = OnEvent;
    }

    internal uint GlobalName { get; }

    internal WlProxy Proxy { get; }

    internal string Name { get; private set; } = string.Empty;

    internal string Description { get; private set; } = string.Empty;

    /// <summary>The geometry position (compositor coordinates; 0,0 on most compositors that do not use it).</summary>
    internal Point GeometryPosition { get; private set; }

    /// <summary>The current mode in pixels.</summary>
    internal Size ModePixels { get; private set; }

    /// <summary>The refresh rate of the current mode in mHz (0: unknown).</summary>
    internal int RefreshMilliHz { get; private set; }

    /// <summary>The integer buffer scale of the output (<c>wl_output.scale</c>).</summary>
    internal int IntegerScale { get; private set; } = 1;

    /// <summary>The logical position from xdg-output, or <see langword="null"/>.</summary>
    internal Point? LogicalPosition { get; private set; }

    /// <summary>The logical size from xdg-output, or <see langword="null"/>.</summary>
    internal Size? LogicalSize { get; private set; }

    /// <summary>The <c>wl_output.transform</c> (1 and 3, 5 and 7 swap the width and the height).</summary>
    internal int Transform { get; private set; }

    /// <summary>Called when a batch of changes is done.</summary>
    internal Action<WaylandOutput>? Changed { get; set; }

    /// <summary>
    ///  The logical bounds of the output: the xdg-output ones, else the mode divided by the integer scale (rotated by the
    ///  transform) at the geometry position.
    /// </summary>
    internal Rectangle LogicalBounds
    {
        get
        {
            Size size = LogicalSize ?? DefaultLogicalSize(ModePixels, IntegerScale, Transform);
            return new Rectangle(LogicalPosition ?? GeometryPosition, size);
        }
    }

    /// <summary>
    ///  The scale of the output: pixels per logical unit, the mode width over the xdg-output logical width when known
    ///  (fractional scales of the compositor), else the integer scale.
    /// </summary>
    internal float Scale
    {
        get
        {
            Size pixels = (Transform & 1) != 0 ? new Size(ModePixels.Height, ModePixels.Width) : ModePixels;
            if (LogicalSize is { Width: > 0 } logical && pixels.Width > 0)
            {
                float scale = (float)pixels.Width / logical.Width;
                return MathF.Round(scale * 120) / 120;
            }

            return IntegerScale;
        }
    }

    /// <summary>The logical size of a mode at an integer scale and a transform (pure).</summary>
    internal static Size DefaultLogicalSize(Size pixels, int scale, int transform)
    {
        int factor = Math.Max(1, scale);
        Size size = new(pixels.Width / factor, pixels.Height / factor);
        return (transform & 1) != 0 ? new Size(size.Height, size.Width) : size;
    }

    internal void AttachXdgOutput(WlProxy manager)
    {
        if (_xdgOutput is not null)
        {
            return;
        }

        _xdgOutput = manager.Create(1 /* get_xdg_output */, WlProtocols.Get("zxdg_output_v1"), [Wl.NewId, Wl.Object(Proxy)]);
        _xdgOutput.Handler = (opcode, args) =>
        {
            switch (opcode)
            {
                case 0: // logical_position
                    LogicalPosition = new Point(args[0].I, args[1].I);
                    break;
                case 1: // logical_size
                    LogicalSize = new Size(args[0].I, args[1].I);
                    break;
                case 2: // done (deprecated from version 3: wl_output.done follows)
                    if (_xdgOutput is { Version: < 3 })
                    {
                        Changed?.Invoke(this);
                    }

                    break;
                case 3: // name
                    if (Name.Length == 0)
                    {
                        Name = args[0].S ?? string.Empty;
                    }

                    break;
                case 4: // description
                    if (Description.Length == 0)
                    {
                        Description = args[0].S ?? string.Empty;
                    }

                    break;
            }
        };
    }

    private void OnEvent(uint opcode, WlValue[] args)
    {
        switch (opcode)
        {
            case 0: // geometry: x, y, physical width, physical height, subpixel, make, model, transform
                GeometryPosition = new Point(args[0].I, args[1].I);
                Transform = args[7].I;
                if (Description.Length == 0)
                {
                    Description = $"{args[5].S} {args[6].S}".Trim();
                }

                break;
            case 1: // mode: flags, width, height, refresh
                if ((args[0].U & 1) != 0)
                {
                    ModePixels = new Size(args[1].I, args[2].I);
                    RefreshMilliHz = args[3].I;
                }

                break;
            case 2: // done
                Changed?.Invoke(this);
                break;
            case 3: // scale
                IntegerScale = Math.Max(1, args[0].I);
                break;
            case 4: // name
                Name = args[0].S ?? string.Empty;
                break;
            case 5: // description
                Description = args[0].S ?? string.Empty;
                break;
        }
    }

    internal void Destroy()
    {
        _xdgOutput?.Destroy(0);
        _xdgOutput = null;
        if (Proxy.Version >= 3)
        {
            Proxy.Destroy(0 /* release */);
        }
        else
        {
            Proxy.DestroyLocal();
        }
    }
}
