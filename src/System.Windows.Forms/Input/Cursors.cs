// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>The standard cursors.</summary>
public static class Cursors
{
    private static Cursor? s_appStarting;
    private static Cursor? s_arrow;
    private static Cursor? s_cross;
    private static Cursor? s_default;
    private static Cursor? s_iBeam;
    private static Cursor? s_no;
    private static Cursor? s_sizeAll;
    private static Cursor? s_sizeNESW;
    private static Cursor? s_sizeNS;
    private static Cursor? s_sizeNWSE;
    private static Cursor? s_sizeWE;
    private static Cursor? s_upArrow;
    private static Cursor? s_waitCursor;
    private static Cursor? s_help;
    private static Cursor? s_hand;
    private static Cursor? s_hSplit;
    private static Cursor? s_vSplit;
    private static Cursor? s_noMove2D;
    private static Cursor? s_noMoveHoriz;
    private static Cursor? s_noMoveVert;
    private static Cursor? s_panEast;
    private static Cursor? s_panNE;
    private static Cursor? s_panNorth;
    private static Cursor? s_panNW;
    private static Cursor? s_panSE;
    private static Cursor? s_panSouth;
    private static Cursor? s_panSW;
    private static Cursor? s_panWest;

    public static Cursor AppStarting => s_appStarting ??= new(PlatformCursorShape.AppStarting, nameof(AppStarting));

    public static Cursor Arrow => s_arrow ??= new(PlatformCursorShape.Arrow, nameof(Arrow));

    public static Cursor Cross => s_cross ??= new(PlatformCursorShape.Cross, nameof(Cross));

    public static Cursor Default => s_default ??= new(PlatformCursorShape.Default, nameof(Default));

    public static Cursor IBeam => s_iBeam ??= new(PlatformCursorShape.IBeam, nameof(IBeam));

    public static Cursor No => s_no ??= new(PlatformCursorShape.No, nameof(No));

    public static Cursor SizeAll => s_sizeAll ??= new(PlatformCursorShape.SizeAll, nameof(SizeAll));

    public static Cursor SizeNESW => s_sizeNESW ??= new(PlatformCursorShape.SizeNESW, nameof(SizeNESW));

    public static Cursor SizeNS => s_sizeNS ??= new(PlatformCursorShape.SizeNS, nameof(SizeNS));

    public static Cursor SizeNWSE => s_sizeNWSE ??= new(PlatformCursorShape.SizeNWSE, nameof(SizeNWSE));

    public static Cursor SizeWE => s_sizeWE ??= new(PlatformCursorShape.SizeWE, nameof(SizeWE));

    public static Cursor UpArrow => s_upArrow ??= new(PlatformCursorShape.UpArrow, nameof(UpArrow));

    public static Cursor WaitCursor => s_waitCursor ??= new(PlatformCursorShape.Wait, nameof(WaitCursor));

    public static Cursor Help => s_help ??= new(PlatformCursorShape.Help, nameof(Help));

    public static Cursor Hand => s_hand ??= new(PlatformCursorShape.Hand, nameof(Hand));

    public static Cursor HSplit => s_hSplit ??= new("hsplit.cur", nameof(HSplit), PlatformCursorShape.HSplit);

    public static Cursor VSplit => s_vSplit ??= new("vsplit.cur", nameof(VSplit), PlatformCursorShape.VSplit);

    public static Cursor NoMove2D => s_noMove2D ??= new("nomove2d.cur", nameof(NoMove2D), PlatformCursorShape.SizeAll);

    public static Cursor NoMoveHoriz => s_noMoveHoriz ??= new("nomoveh.cur", nameof(NoMoveHoriz), PlatformCursorShape.SizeWE);

    public static Cursor NoMoveVert => s_noMoveVert ??= new("nomovev.cur", nameof(NoMoveVert), PlatformCursorShape.SizeNS);

    public static Cursor PanEast => s_panEast ??= new("east.cur", nameof(PanEast), PlatformCursorShape.SizeWE);

    public static Cursor PanNE => s_panNE ??= new("ne.cur", nameof(PanNE), PlatformCursorShape.SizeNESW);

    public static Cursor PanNorth => s_panNorth ??= new("north.cur", nameof(PanNorth), PlatformCursorShape.SizeNS);

    public static Cursor PanNW => s_panNW ??= new("nw.cur", nameof(PanNW), PlatformCursorShape.SizeNWSE);

    public static Cursor PanSE => s_panSE ??= new("se.cur", nameof(PanSE), PlatformCursorShape.SizeNWSE);

    public static Cursor PanSouth => s_panSouth ??= new("south.cur", nameof(PanSouth), PlatformCursorShape.SizeNS);

    public static Cursor PanSW => s_panSW ??= new("sw.cur", nameof(PanSW), PlatformCursorShape.SizeNESW);

    public static Cursor PanWest => s_panWest ??= new("west.cur", nameof(PanWest), PlatformCursorShape.SizeWE);
}
