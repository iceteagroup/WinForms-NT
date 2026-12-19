// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms.Platform.Cocoa;

/// <summary>A <c>CGPoint</c>/<c>NSPoint</c> (CGFloat is <see cref="double"/> on 64-bit macOS).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CGPoint
{
    public double X;
    public double Y;

    public CGPoint(double x, double y)
    {
        X = x;
        Y = y;
    }
}

/// <summary>A <c>CGSize</c>/<c>NSSize</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CGSize
{
    public double Width;
    public double Height;

    public CGSize(double width, double height)
    {
        Width = width;
        Height = height;
    }
}

/// <summary>An <c>NSRange</c> (location and length in UTF-16 code units).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NSRange
{
    /// <summary><c>NSNotFound</c> (<c>NSIntegerMax</c>).</summary>
    public static readonly nint NotFound = nint.MaxValue;

    public nint Location;
    public nint Length;

    public NSRange(nint location, nint length)
    {
        Location = location;
        Length = length;
    }
}

/// <summary>A <c>CGRect</c>/<c>NSRect</c>: origin then size, four doubles (32 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CGRect
{
    public double X;
    public double Y;
    public double Width;
    public double Height;

    public CGRect(double x, double y, double width, double height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public override readonly string ToString() => $"{{{X}, {Y}, {Width}, {Height}}}";
}

/// <summary>
///  A minimal Objective-C runtime binding: classes, selectors, <c>objc_msgSend</c> with the exact non-variadic
///  signature of each call (through function pointers, so no marshalling runs), run-time classes, blocks.
/// </summary>
/// <remarks>
///  <para>
///   <c>objc_msgSend</c> must be called with the prototype of the method it dispatches to (on arm64 the variadic and
///   non-variadic conventions differ), hence one function-pointer type per signature, all on the same entry point.
///   Return values: integers, pointers and <c>double</c> come back in registers through <c>objc_msgSend</c> on both
///   x64 and arm64 (<c>objc_msgSend_fpret</c> is only for <c>long double</c> on x64). <c>CGPoint</c>/<c>CGSize</c>
///   (16 bytes: two SSE eightbytes on x64, an HFA on arm64) also come back in registers. <c>CGRect</c> (32 bytes) is
///   an HFA returned in d0-d3 on arm64, but returned through memory on x64, where <c>objc_msgSend_stret</c> must be
///   used (hidden result pointer first) — see <see cref="SendRect"/>. <c>BOOL</c> is one byte on both (signed char
///   on x64, bool on arm64): passed and returned as <see cref="byte"/>.
///  </para>
///  <para>All calls happen on the main thread, inside an autorelease pool (<see cref="AutoreleasePool"/>).</para>
/// </remarks>
internal static unsafe class ObjC
{
    private const string LibObjC = "/usr/lib/libobjc.A.dylib";
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    private static readonly nint s_objc = NativeLibrary.Load(LibObjC);
    private static readonly nint s_system = NativeLibrary.Load(LibSystem);
    private static readonly nint s_msgSend = NativeLibrary.GetExport(s_objc, "objc_msgSend");
    private static readonly nint s_msgSendSuper = NativeLibrary.GetExport(s_objc, "objc_msgSendSuper");
    private static readonly nint s_msgSendStret = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? NativeLibrary.GetExport(s_objc, "objc_msgSend_stret") : 0;
    private static readonly Dictionary<string, nint> s_selectors = [];
    private static readonly Dictionary<string, nint> s_classes = [];

    /// <summary>The address of <c>objc_msgSend</c>, for calls with signatures this class has no helper for.</summary>
    public static nint MsgSend => s_msgSend;

    /// <summary>The address of <c>objc_msgSend_stret</c> on x64, 0 on arm64.</summary>
    public static nint MsgSendStret => s_msgSendStret;

    /// <summary>The address of <c>objc_msgSendSuper</c>.</summary>
    public static nint MsgSendSuper => s_msgSendSuper;

    /// <summary>Whether <c>CGRect</c> results need <c>objc_msgSend_stret</c> (x64).</summary>
    public static bool RectReturnedInMemory => RuntimeInformation.ProcessArchitecture == Architecture.X64;

    // -----------------------------------------------------------------------------------------------------------
    // Runtime functions
    // -----------------------------------------------------------------------------------------------------------

    [DllImport(LibObjC, EntryPoint = "objc_getClass")]
    private static extern nint GetClassNative([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(LibObjC, EntryPoint = "objc_getProtocol")]
    public static extern nint GetProtocol([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(LibObjC, EntryPoint = "sel_registerName")]
    private static extern nint RegisterSelector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(LibObjC, EntryPoint = "objc_allocateClassPair")]
    public static extern nint AllocateClassPair(nint superclass, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nuint extraBytes);

    [DllImport(LibObjC, EntryPoint = "objc_registerClassPair")]
    public static extern void RegisterClassPair(nint cls);

    [DllImport(LibObjC, EntryPoint = "class_addMethod")]
    private static extern byte AddMethodNative(nint cls, nint selector, nint implementation, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);

    [DllImport(LibObjC, EntryPoint = "class_addProtocol")]
    public static extern byte AddProtocol(nint cls, nint protocol);

    [DllImport(LibObjC, EntryPoint = "objc_autoreleasePoolPush")]
    public static extern nint AutoreleasePoolPush();

    [DllImport(LibObjC, EntryPoint = "objc_autoreleasePoolPop")]
    public static extern void AutoreleasePoolPop(nint pool);

    [DllImport(LibSystem, EntryPoint = "_Block_copy")]
    public static extern nint BlockCopy(nint block);

    [DllImport(LibSystem, EntryPoint = "_Block_release")]
    public static extern void BlockRelease(nint block);

    /// <summary>The address of <c>_NSConcreteGlobalBlock</c>, the class of blocks that are never copied or freed.</summary>
    public static nint GlobalBlockClass { get; } = NativeLibrary.GetExport(s_system, "_NSConcreteGlobalBlock");

    public static nint Class(string name)
    {
        if (!s_classes.TryGetValue(name, out nint cls) || cls == 0)
        {
            cls = GetClassNative(name);
            s_classes[name] = cls;
        }

        return cls;
    }

    public static nint Sel(string name)
    {
        if (!s_selectors.TryGetValue(name, out nint sel))
        {
            sel = RegisterSelector(name);
            s_selectors[name] = sel;
        }

        return sel;
    }

    public static void AddMethod(nint cls, string selector, nint implementation, string types)
    {
        if (AddMethodNative(cls, Sel(selector), implementation, types) == 0)
        {
            throw new InvalidOperationException($"class_addMethod failed for {selector}.");
        }
    }

    /// <summary>The type encoding of <c>BOOL</c> on this architecture (<c>c</c> on x64, <c>B</c> on arm64).</summary>
    public static string BoolEncoding => RuntimeInformation.ProcessArchitecture == Architecture.X64 ? "c" : "B";

    // -----------------------------------------------------------------------------------------------------------
    // objc_msgSend, one signature per shape
    // -----------------------------------------------------------------------------------------------------------

    public static nint Send(nint receiver, string selector)
        => ((delegate* unmanaged<nint, nint, nint>)s_msgSend)(receiver, Sel(selector));

    public static nint Send(nint receiver, string selector, nint a)
        => ((delegate* unmanaged<nint, nint, nint, nint>)s_msgSend)(receiver, Sel(selector), a);

    public static nint Send(nint receiver, string selector, nint a, nint b)
        => ((delegate* unmanaged<nint, nint, nint, nint, nint>)s_msgSend)(receiver, Sel(selector), a, b);

    public static nint Send(nint receiver, string selector, nint a, nint b, nint c)
        => ((delegate* unmanaged<nint, nint, nint, nint, nint, nint>)s_msgSend)(receiver, Sel(selector), a, b, c);

    public static nint Send(nint receiver, string selector, nint a, nint b, nint c, nint d)
        => ((delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint>)s_msgSend)(receiver, Sel(selector), a, b, c, d);

    /// <summary>A method taking a <c>BOOL</c>.</summary>
    public static void SendBool(nint receiver, string selector, bool value)
        => ((delegate* unmanaged<nint, nint, byte, void>)s_msgSend)(receiver, Sel(selector), value ? (byte)1 : (byte)0);

    /// <summary>A method taking an object and a <c>BOOL</c> (<c>initWithSource:injectionTime:forMainFrameOnly:</c> has three: see <see cref="SendObjectIntegerBool"/>).</summary>
    public static nint SendObjectIntegerBool(nint receiver, string selector, nint a, nint b, bool c)
        => ((delegate* unmanaged<nint, nint, nint, nint, byte, nint>)s_msgSend)(receiver, Sel(selector), a, b, c ? (byte)1 : (byte)0);

    /// <summary>A method returning <c>BOOL</c>.</summary>
    public static bool SendReturnBool(nint receiver, string selector)
        => ((delegate* unmanaged<nint, nint, byte>)s_msgSend)(receiver, Sel(selector)) != 0;

    /// <summary>A method taking an object and returning <c>BOOL</c>.</summary>
    public static bool SendReturnBool(nint receiver, string selector, nint a)
        => ((delegate* unmanaged<nint, nint, nint, byte>)s_msgSend)(receiver, Sel(selector), a) != 0;

    /// <summary>A method taking two objects and returning <c>BOOL</c> (<c>setString:forType:</c>).</summary>
    public static bool SendReturnBool(nint receiver, string selector, nint a, nint b)
        => ((delegate* unmanaged<nint, nint, nint, nint, byte>)s_msgSend)(receiver, Sel(selector), a, b) != 0;

    /// <summary>A method returning <c>double</c>/<c>CGFloat</c> (in xmm0/d0: plain <c>objc_msgSend</c> on x64 and arm64).</summary>
    public static double SendReturnDouble(nint receiver, string selector)
        => ((delegate* unmanaged<nint, nint, double>)s_msgSend)(receiver, Sel(selector));

    /// <summary>A method taking a <c>double</c>/<c>CGFloat</c>.</summary>
    public static void SendDouble(nint receiver, string selector, double value)
        => ((delegate* unmanaged<nint, nint, double, void>)s_msgSend)(receiver, Sel(selector), value);

    /// <summary>A method returning <c>unsigned short</c> (<c>-[NSEvent keyCode]</c>).</summary>
    public static ushort SendReturnUInt16(nint receiver, string selector)
        => ((delegate* unmanaged<nint, nint, ushort>)s_msgSend)(receiver, Sel(selector));

    /// <summary>A method returning <c>NSUInteger</c>/<c>NSInteger</c>.</summary>
    public static nint SendReturnInteger(nint receiver, string selector) => Send(receiver, selector);

    /// <summary>A method taking a <c>CGRect</c> (passed on the stack on x64, in d0-d3 on arm64).</summary>
    public static nint SendRect(nint receiver, string selector, CGRect rect)
        => ((delegate* unmanaged<nint, nint, CGRect, nint>)s_msgSend)(receiver, Sel(selector), rect);

    /// <summary>A method taking a <c>CGRect</c> and an object (<c>initWithFrame:configuration:</c>).</summary>
    public static nint SendRect(nint receiver, string selector, CGRect rect, nint a)
        => ((delegate* unmanaged<nint, nint, CGRect, nint, nint>)s_msgSend)(receiver, Sel(selector), rect, a);

    /// <summary>A method returning a <c>CGRect</c>: <c>objc_msgSend_stret</c> on x64, <c>objc_msgSend</c> on arm64.</summary>
    public static CGRect SendReturnRect(nint receiver, string selector)
    {
        if (s_msgSendStret != 0)
        {
            CGRect result;
            ((delegate* unmanaged<CGRect*, nint, nint, void>)s_msgSendStret)(&result, receiver, Sel(selector));
            return result;
        }

        return ((delegate* unmanaged<nint, nint, CGRect>)s_msgSend)(receiver, Sel(selector));
    }

    /// <summary>A method taking a <c>CGPoint</c> and an object, returning a <c>CGPoint</c> (<c>convertPoint:fromView:</c>).</summary>
    public static CGPoint SendPointObjectReturnPoint(nint receiver, string selector, CGPoint point, nint a)
        => ((delegate* unmanaged<nint, nint, CGPoint, nint, CGPoint>)s_msgSend)(receiver, Sel(selector), point, a);

    /// <summary><c>[super hitTest:point]</c> from an override (<c>objc_msgSendSuper</c> with a <c>struct objc_super</c>).</summary>
    public static nint SendSuperPoint(nint receiver, nint superclass, string selector, CGPoint point)
    {
        ObjCSuper super = new() { Receiver = receiver, SuperClass = superclass };
        return ((delegate* unmanaged<ObjCSuper*, nint, CGPoint, nint>)s_msgSendSuper)(&super, Sel(selector), point);
    }

    /// <summary>A method taking an unsigned 64-bit mask and an object (<c>addLocalMonitorForEventsMatchingMask:handler:</c>).</summary>
    public static nint SendMask(nint receiver, string selector, ulong mask, nint a)
        => ((delegate* unmanaged<nint, nint, ulong, nint, nint>)s_msgSend)(receiver, Sel(selector), mask, a);

    /// <summary><c>[super selector:argument]</c> from an override (<c>objc_msgSendSuper</c>).</summary>
    public static void SendSuper(nint receiver, nint superclass, string selector, nint argument)
    {
        ObjCSuper super = new() { Receiver = receiver, SuperClass = superclass };
        ((delegate* unmanaged<ObjCSuper*, nint, nint, void>)s_msgSendSuper)(&super, Sel(selector), argument);
    }

    /// <summary>A method returning a <c>CGPoint</c> (<c>locationInWindow</c>, <c>+[NSEvent mouseLocation]</c>).</summary>
    public static CGPoint SendReturnPoint(nint receiver, string selector)
        => ((delegate* unmanaged<nint, nint, CGPoint>)s_msgSend)(receiver, Sel(selector));

    /// <summary>A method taking a <c>CGSize</c> (<c>setContentMinSize:</c>).</summary>
    public static void SendSize(nint receiver, string selector, CGSize size)
        => ((delegate* unmanaged<nint, nint, CGSize, void>)s_msgSend)(receiver, Sel(selector), size);

    /// <summary>A method taking an object and a <c>CGSize</c> (<c>initWithCGImage:size:</c>).</summary>
    public static nint SendObjectSize(nint receiver, string selector, nint a, CGSize size)
        => ((delegate* unmanaged<nint, nint, nint, CGSize, nint>)s_msgSend)(receiver, Sel(selector), a, size);

    /// <summary>A method taking an object and a <c>CGPoint</c> (<c>initWithImage:hotSpot:</c>).</summary>
    public static nint SendObjectPoint(nint receiver, string selector, nint a, CGPoint point)
        => ((delegate* unmanaged<nint, nint, nint, CGPoint, nint>)s_msgSend)(receiver, Sel(selector), a, point);

    /// <summary>A method taking a <c>CGRect</c> and a <c>BOOL</c> (<c>setFrame:display:</c>).</summary>
    public static void SendRectBool(nint receiver, string selector, CGRect rect, bool value)
        => ((delegate* unmanaged<nint, nint, CGRect, byte, void>)s_msgSend)(receiver, Sel(selector), rect, value ? (byte)1 : (byte)0);

    /// <summary>A method taking a <c>CGRect</c> and returning one (<c>convertRectToScreen:</c>).</summary>
    public static CGRect SendRectReturnRect(nint receiver, string selector, CGRect rect)
    {
        if (s_msgSendStret != 0)
        {
            CGRect result;
            ((delegate* unmanaged<CGRect*, nint, nint, CGRect, void>)s_msgSendStret)(&result, receiver, Sel(selector), rect);
            return result;
        }

        return ((delegate* unmanaged<nint, nint, CGRect, CGRect>)s_msgSend)(receiver, Sel(selector), rect);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ObjCSuper
    {
        public nint Receiver;
        public nint SuperClass;
    }

    // -----------------------------------------------------------------------------------------------------------
    // Foundation helpers
    // -----------------------------------------------------------------------------------------------------------

    public static nint Retain(nint obj) => obj == 0 ? 0 : Send(obj, "retain");

    public static void Release(nint obj)
    {
        if (obj != 0)
        {
            Send(obj, "release");
        }
    }

    /// <summary><c>[[cls alloc] init]</c> (+1).</summary>
    public static nint New(string className) => Send(Send(Class(className), "alloc"), "init");

    /// <summary>An autoreleased <c>NSString</c> (UTF-8 bytes with their length, so that NUL characters survive).</summary>
    public static nint NSString(string? text)
    {
        if (text is null)
        {
            return 0;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* p = bytes)
        {
            nint str = Send(Send(Class("NSString"), "alloc"), "initWithBytes:length:encoding:", (nint)p, bytes.Length, 4 /* NSUTF8StringEncoding */);
            return Send(str, "autorelease");
        }
    }

    /// <summary>The text of an <c>NSString</c>, or <see langword="null"/> for nil.</summary>
    public static string? ToManagedString(nint nsString)
        => nsString == 0 ? null : Marshal.PtrToStringUTF8(Send(nsString, "UTF8String"));

    /// <summary>An autoreleased <c>NSData</c> with a copy of <paramref name="bytes"/>.</summary>
    public static nint NSData(byte[] bytes)
    {
        fixed (byte* p = bytes)
        {
            return Send(Class("NSData"), "dataWithBytes:length:", (nint)p, bytes.Length);
        }
    }

    public static bool IsKindOf(nint obj, string className)
        => obj != 0 && Class(className) is nint cls && cls != 0 && SendReturnBool(obj, "isKindOfClass:", cls);

    public static bool RespondsTo(nint obj, string selector)
        => obj != 0 && SendReturnBool(obj, "respondsToSelector:", Sel(selector));

    /// <summary>The <c>-[NSError code]</c> and <c>localizedDescription</c> of an error.</summary>
    public static (long Code, string Domain, string Message) ErrorInfo(nint error)
        => error == 0
            ? (0, string.Empty, string.Empty)
            : ((long)Send(error, "code"), ToManagedString(Send(error, "domain")) ?? string.Empty, ToManagedString(Send(error, "localizedDescription")) ?? string.Empty);

    // -----------------------------------------------------------------------------------------------------------
    // Blocks
    // -----------------------------------------------------------------------------------------------------------

    /// <summary>The <c>invoke</c> function of a block (offset 16 of the block literal on 64-bit).</summary>
    public static nint BlockInvoke(nint block) => *(nint*)(block + 16);

    /// <summary>Calls a <c>void (^)(id)</c> or <c>void (^)(NSInteger)</c> block.</summary>
    public static void InvokeBlock(nint block, nint argument)
        => ((delegate* unmanaged<nint, nint, void>)BlockInvoke(block))(block, argument);
}

/// <summary>An autorelease pool for the duration of a call from managed code (<c>using AutoreleasePool pool = new();</c>).</summary>
internal readonly struct AutoreleasePool : IDisposable
{
    private readonly nint _pool;

    public AutoreleasePool() => _pool = ObjC.AutoreleasePoolPush();

    public void Dispose() => ObjC.AutoreleasePoolPop(_pool);
}

/// <summary>
///  Blocks created by managed code for completion handlers (<c>evaluateJavaScript:completionHandler:</c>, snapshots,
///  download destinations, the key monitor). Each block literal is a global block (<c>_NSConcreteGlobalBlock</c>,
///  <c>BLOCK_IS_GLOBAL</c>): <c>_Block_copy</c> returns it unchanged and <c>_Block_release</c> ignores it, so the runtime
///  never frees our memory. A literal carries a slot number after its descriptor; the slot maps to the managed state of
///  the pending call, and the literal returns to its pool when the block runs (completion handlers run once).
/// </summary>
internal sealed unsafe class BlockFactory
{
    private const int BlockIsGlobal = 1 << 28;
    private const int BlockHasSignature = 1 << 30;

    private static readonly Dictionary<nint, (BlockFactory Factory, object? State)> s_live = [];

    private readonly nint _invoke;
    private readonly Descriptor* _descriptor;
    private readonly Stack<nint> _free = new();

    /// <param name="invoke">An <c>[UnmanagedCallersOnly]</c> function whose first parameter is the block.</param>
    /// <param name="signature">The Objective-C type encoding of the block, for example <c>v@?@@</c>.</param>
    public BlockFactory(nint invoke, string signature)
    {
        _invoke = invoke;
        _descriptor = (Descriptor*)NativeMemory.AllocZeroed((nuint)sizeof(Descriptor));
        _descriptor->Size = (nuint)sizeof(Literal);
        _descriptor->Signature = Marshal.StringToCoTaskMemUTF8(signature);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Descriptor
    {
        public nuint Reserved;
        public nuint Size;
        public nint Signature;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Literal
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public nint Invoke;
        public Descriptor* Descriptor;
        public nint Slot;
    }

    /// <summary>A block whose invocation finds <paramref name="state"/> with <see cref="Take"/> (or <see cref="Peek"/>).</summary>
    public nint Create(object? state)
    {
        lock (s_live)
        {
            if (!_free.TryPop(out nint block))
            {
                Literal* literal = (Literal*)NativeMemory.AllocZeroed((nuint)sizeof(Literal));
                literal->Isa = ObjC.GlobalBlockClass;
                literal->Flags = BlockIsGlobal | BlockHasSignature;
                literal->Invoke = _invoke;
                literal->Descriptor = _descriptor;
                block = (nint)literal;
            }

            s_live[block] = (this, state);
            return block;
        }
    }

    /// <summary>The state of a block that runs once; the block returns to its pool.</summary>
    public static object? Take(nint block)
    {
        lock (s_live)
        {
            if (!s_live.Remove(block, out (BlockFactory Factory, object? State) entry))
            {
                return null;
            }

            entry.Factory._free.Push(block);
            return entry.State;
        }
    }

    /// <summary>The state of a block that may run many times (the key monitor).</summary>
    public static object? Peek(nint block)
    {
        lock (s_live)
        {
            return s_live.TryGetValue(block, out (BlockFactory Factory, object? State) entry) ? entry.State : null;
        }
    }

    /// <summary>The number of blocks waiting for their invocation (tests, leaks).</summary>
    public static int LiveCount
    {
        get
        {
            lock (s_live)
            {
                return s_live.Count;
            }
        }
    }
}
