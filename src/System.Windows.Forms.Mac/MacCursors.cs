// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>The NSCursor of each cursor shape (the system cursors, private resize cursors where AppKit has them).</summary>
internal static class MacCursors
{
    private static readonly Dictionary<PlatformCursorShape, nint> s_system = [];
    private static readonly Dictionary<(Bitmap Image, Point HotSpot), nint> s_custom = [];
    private static bool s_hidden;

    /// <summary>The NSCursor of <paramref name="shape"/> (0 for <see cref="PlatformCursorShape.Hidden"/>).</summary>
    public static nint Get(PlatformCursorShape shape, Bitmap? custom, Point hotSpot)
    {
        if (shape == PlatformCursorShape.Hidden)
        {
            return 0;
        }

        if (shape == PlatformCursorShape.Custom && custom is not null)
        {
            if (!s_custom.TryGetValue((custom, hotSpot), out nint cursor))
            {
                using AutoreleasePool pool = new();
                nint image = MacNative.CreateNSImage(custom, new CGSize(custom.Width, custom.Height));
                cursor = ObjC.SendObjectPoint(ObjC.Send(ObjC.Class("NSCursor"), "alloc"), "initWithImage:hotSpot:", image, new CGPoint(hotSpot.X, hotSpot.Y));
                s_custom[(custom, hotSpot)] = cursor;
            }

            return cursor;
        }

        if (!s_system.TryGetValue(shape, out nint system))
        {
            system = ObjC.Retain(Create(shape));
            s_system[shape] = system;
        }

        return system;
    }

    private static nint Create(PlatformCursorShape shape)
    {
        nint cls = ObjC.Class("NSCursor");
        string selector = shape switch
        {
            PlatformCursorShape.IBeam => "IBeamCursor",
            PlatformCursorShape.Cross => "crosshairCursor",
            PlatformCursorShape.Hand => "pointingHandCursor",
            PlatformCursorShape.No => "operationNotAllowedCursor",
            PlatformCursorShape.SizeNS or PlatformCursorShape.HSplit => "resizeUpDownCursor",
            PlatformCursorShape.SizeWE or PlatformCursorShape.VSplit => "resizeLeftRightCursor",
            PlatformCursorShape.SizeNWSE => "_windowResizeNorthWestSouthEastCursor",
            PlatformCursorShape.SizeNESW => "_windowResizeNorthEastSouthWestCursor",
            PlatformCursorShape.SizeAll => "_moveCursor",
            PlatformCursorShape.Help => "_helpCursor",
            PlatformCursorShape.Wait or PlatformCursorShape.AppStarting => "_waitCursor",
            _ => "arrowCursor",
        };

        // macOS 27 still answers respondsToSelector: for _moveCursor, but calling it raises an Objective-C exception
        // (unrecognized selector) that terminates the process: use the public look-alike there.
        bool broken = shape == PlatformCursorShape.SizeAll && OperatingSystem.IsMacOSVersionAtLeast(27);
        if (!broken && ObjC.RespondsTo(cls, selector))
        {
            nint cursor = ObjC.Send(cls, selector);
            if (cursor != 0)
            {
                return cursor;
            }
        }

        // The private cursors may be missing: public look-alikes.
        string fallback = shape switch
        {
            PlatformCursorShape.SizeAll => "openHandCursor",
            _ => "arrowCursor",
        };

        return ObjC.Send(cls, fallback);
    }

    /// <summary>Shows <paramref name="cursor"/> (0 hides the cursor until another one is set).</summary>
    public static void Apply(nint cursor)
    {
        if (cursor == 0)
        {
            if (!s_hidden)
            {
                ObjC.Send(ObjC.Class("NSCursor"), "hide");
                s_hidden = true;
            }

            return;
        }

        if (s_hidden)
        {
            ObjC.Send(ObjC.Class("NSCursor"), "unhide");
            s_hidden = false;
        }

        ObjC.Send(cursor, "set");
    }
}
