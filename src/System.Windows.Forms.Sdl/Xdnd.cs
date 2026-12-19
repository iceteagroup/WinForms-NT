// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Sdl;

/// <summary>
///  The XDND drag and drop protocol (version 5, https://www.freedesktop.org/wiki/Specifications/XDND/) without native
///  code: the 32-bit client messages (<c>data.l[0..4]</c>), the actions and the key state. Atoms are passed in, so the
///  encoding is testable without an X server; <see cref="X11DragDrop"/> sends and receives the messages.
/// </summary>
internal static class Xdnd
{
    /// <summary>The protocol version WinForms-NT speaks (and announces in <c>XdndAware</c>).</summary>
    internal const int Version = 5;

    /// <summary>The oldest version WinForms-NT talks to (version 3 added <c>XdndSelection</c> conversion times).</summary>
    internal const int MinimumVersion = 3;

    internal const string Aware = "XdndAware";
    internal const string Proxy = "XdndProxy";
    internal const string Enter = "XdndEnter";
    internal const string Position = "XdndPosition";
    internal const string Status = "XdndStatus";
    internal const string Leave = "XdndLeave";
    internal const string Drop = "XdndDrop";
    internal const string Finished = "XdndFinished";
    internal const string Selection = "XdndSelection";
    internal const string TypeList = "XdndTypeList";
    internal const string ActionList = "XdndActionList";
    internal const string ActionCopy = "XdndActionCopy";
    internal const string ActionMove = "XdndActionMove";
    internal const string ActionLink = "XdndActionLink";
    internal const string ActionAsk = "XdndActionAsk";
    internal const string ActionPrivate = "XdndActionPrivate";

    // ---------------------------------------------------------------------------------------------------------
    // Messages (the five longs of a format 32 ClientMessage)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>XdndEnter: the source, the version (high byte) and up to three types; bit 0 says more are in <c>XdndTypeList</c>.</summary>
    internal static nint[] EncodeEnter(nuint source, int version, IReadOnlyList<nuint> types)
    {
        nint[] l = new nint[5];
        l[0] = (nint)source;
        l[1] = (nint)((uint)version << 24) | (types.Count > 3 ? 1 : 0);
        for (int i = 0; i < 3 && i < types.Count; i++)
        {
            l[2 + i] = (nint)types[i];
        }

        return l;
    }

    internal readonly record struct EnterMessage(nuint Source, int Version, bool MoreTypes, nuint[] Types);

    internal static EnterMessage DecodeEnter(ReadOnlySpan<nint> l)
    {
        List<nuint> types = [];
        for (int i = 2; i < 5; i++)
        {
            if (l[i] != 0)
            {
                types.Add((nuint)l[i]);
            }
        }

        return new EnterMessage((nuint)l[0], (int)(((ulong)l[1] >> 24) & 0xFF), (l[1] & 1) != 0, [.. types]);
    }

    /// <summary>XdndPosition: the pointer in root coordinates (x in the high 16 bits), the time and the proposed action.</summary>
    internal static nint[] EncodePosition(nuint source, int rootX, int rootY, nuint time, nuint action)
        => [(nint)source, 0, (nint)(((uint)(ushort)rootX << 16) | (ushort)rootY), (nint)time, (nint)action];

    internal readonly record struct PositionMessage(nuint Source, int RootX, int RootY, nuint Time, nuint Action);

    internal static PositionMessage DecodePosition(ReadOnlySpan<nint> l)
        => new((nuint)l[0], (short)(((ulong)l[2] >> 16) & 0xFFFF), (short)((ulong)l[2] & 0xFFFF), (nuint)l[3], (nuint)l[4]);

    /// <summary>
    ///  XdndStatus: the target, whether it accepts (bit 0) and wants a position message for every move (bit 1: no
    ///  rectangle is ever sent, since the accepted action depends on the control under the pointer), and the accepted action.
    /// </summary>
    internal static nint[] EncodeStatus(nuint target, bool accept, nuint action)
        => [(nint)target, accept ? 3 : 2, 0, 0, accept ? (nint)action : 0];

    internal readonly record struct StatusMessage(nuint Target, bool Accept, nuint Action);

    internal static StatusMessage DecodeStatus(ReadOnlySpan<nint> l)
        => new((nuint)l[0], (l[1] & 1) != 0, (l[1] & 1) != 0 ? (nuint)l[4] : 0);

    internal static nint[] EncodeLeave(nuint source) => [(nint)source, 0, 0, 0, 0];

    /// <summary>XdndDrop: the source and the time to use for the selection conversions.</summary>
    internal static nint[] EncodeDrop(nuint source, nuint time) => [(nint)source, 0, (nint)time, 0, 0];

    internal readonly record struct DropMessage(nuint Source, nuint Time);

    internal static DropMessage DecodeDrop(ReadOnlySpan<nint> l) => new((nuint)l[0], (nuint)l[2]);

    /// <summary>XdndFinished: the target, whether the drop was performed (bit 0, version 5) and the action performed (version 5).</summary>
    internal static nint[] EncodeFinished(nuint target, bool accepted, nuint action)
        => [(nint)target, accepted ? 1 : 0, accepted ? (nint)action : 0, 0, 0];

    internal readonly record struct FinishedMessage(nuint Target, bool Accepted, nuint Action);

    /// <summary>Decodes XdndFinished; before version 5 it carries no result, which counts as accepted with no action.</summary>
    internal static FinishedMessage DecodeFinished(ReadOnlySpan<nint> l, int version)
        => version >= 5 ? new((nuint)l[0], (l[1] & 1) != 0, (l[1] & 1) != 0 ? (nuint)l[2] : 0) : new((nuint)l[0], true, 0);

    // ---------------------------------------------------------------------------------------------------------
    // Actions and key state
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The XDND action of a single effect (copy, move or link), or <see langword="null"/>.</summary>
    internal static string? ActionName(DragDropEffects effect) => effect switch
    {
        DragDropEffects.Copy => ActionCopy,
        DragDropEffects.Move => ActionMove,
        DragDropEffects.Link => ActionLink,
        _ => null,
    };

    /// <summary>The effect of an XDND action; ask and private count as copy (the spec's fallback).</summary>
    internal static DragDropEffects EffectOf(string? action) => action switch
    {
        ActionCopy or ActionAsk or ActionPrivate => DragDropEffects.Copy,
        ActionMove => DragDropEffects.Move,
        ActionLink => DragDropEffects.Link,
        _ => DragDropEffects.None,
    };

    /// <summary>
    ///  The single effect of <paramref name="effects"/> to report: <paramref name="preferred"/> when it is included,
    ///  otherwise copy, move, link in this order.
    /// </summary>
    internal static DragDropEffects Single(DragDropEffects effects, DragDropEffects preferred = DragDropEffects.None)
    {
        if (preferred is DragDropEffects.Copy or DragDropEffects.Move or DragDropEffects.Link && (effects & preferred) != 0)
        {
            return preferred;
        }

        foreach (DragDropEffects effect in (ReadOnlySpan<DragDropEffects>)[DragDropEffects.Copy, DragDropEffects.Move, DragDropEffects.Link])
        {
            if ((effects & effect) != 0)
            {
                return effect;
            }
        }

        return DragDropEffects.None;
    }

    /// <summary>
    ///  The action a source proposes for the modifier keys (Windows conventions): Ctrl+Shift or Alt link, Ctrl copies,
    ///  Shift moves; without modifiers copy (what applications on Linux expect between applications), then move, then
    ///  link, among <paramref name="allowed"/>.
    /// </summary>
    internal static DragDropEffects Propose(DragDropEffects allowed, int keyState)
    {
        bool shift = (keyState & 4) != 0;
        bool control = (keyState & 8) != 0;
        bool alt = (keyState & 32) != 0;
        DragDropEffects wanted = control && shift || alt ? DragDropEffects.Link
            : control ? DragDropEffects.Copy
            : shift ? DragDropEffects.Move
            : DragDropEffects.None;
        return Single(allowed, wanted);
    }

    /// <summary>
    ///  The effects a target may choose from: the proposed action, the actions of the source's <c>XdndActionList</c>, and
    ///  copy (every source must support it).
    /// </summary>
    internal static DragDropEffects Allowed(string? proposed, IEnumerable<string>? actionList)
    {
        DragDropEffects allowed = EffectOf(proposed) | DragDropEffects.Copy;
        if (actionList is not null)
        {
            foreach (string action in actionList)
            {
                allowed |= EffectOf(action);
            }
        }

        return allowed;
    }

    /// <summary>
    ///  The key state of <see cref="DragEventArgs.KeyState"/> (1 left button, 2 right, 4 Shift, 8 Ctrl, 16 middle, 32 Alt)
    ///  of an X11 modifier and button mask (ShiftMask 1, ControlMask 4, Mod1Mask 8, Button1Mask 256, Button2Mask 512,
    ///  Button3Mask 1024).
    /// </summary>
    internal static int KeyState(uint mask)
    {
        int state = 0;
        if ((mask & 0x100) != 0)
        {
            state |= 1;
        }

        if ((mask & 0x400) != 0)
        {
            state |= 2;
        }

        if ((mask & 0x1) != 0)
        {
            state |= 4;
        }

        if ((mask & 0x4) != 0)
        {
            state |= 8;
        }

        if ((mask & 0x200) != 0)
        {
            state |= 16;
        }

        if ((mask & 0x8) != 0)
        {
            state |= 32;
        }

        return state;
    }
}
