// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Serialization;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Represents the image used to paint the mouse pointer. A cursor is either one of the platform's standard shapes
///  (see <see cref="Cursors"/>) or a bitmap with a hot spot loaded from a .cur/.ico file or stream.
/// </summary>
[TypeConverter(typeof(CursorConverter))]
[Editor($"System.Drawing.Design.CursorEditor, {Assemblies.SystemDrawingDesign}", typeof(Drawing.Design.UITypeEditor))]
public sealed class Cursor : IDisposable, ISerializable
{
    private static long s_nextHandle = 0x10000;
    private static Size s_cursorSize = new(32, 32);
    private Bitmap? _bitmap;
    private readonly byte[]? _cursorData;
    private readonly nint _handle = (nint)Interlocked.Increment(ref s_nextHandle);

    internal Cursor(PlatformCursorShape shape, string cursorsProperty)
    {
        Shape = shape;
        CursorsProperty = cursorsProperty;
    }

    internal Cursor(string resource, string cursorsProperty, PlatformCursorShape fallback)
    {
        CursorsProperty = cursorsProperty;
        Shape = fallback;
        using Stream? stream = typeof(Cursor).Assembly.GetManifestResourceStream($"System.Windows.Forms.{resource}");
        if (stream is not null)
        {
            _cursorData = ReadAll(stream);
            LoadPicture(_cursorData);
            Shape = PlatformCursorShape.Custom;
        }
    }

    /// <summary>
    ///  Not supported: there are no native cursor handles. Creates a default arrow cursor.
    /// </summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    public Cursor(IntPtr handle)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(handle, 0);
        Shape = PlatformCursorShape.Arrow;
    }

    /// <summary>Loads a cursor from a .cur or .ico file.</summary>
    public Cursor(string fileName)
    {
        _cursorData = File.ReadAllBytes(fileName);
        LoadPicture(_cursorData);
        Shape = PlatformCursorShape.Custom;
    }

    /// <summary>Loads a cursor from a manifest resource of the assembly of <paramref name="type"/>.</summary>
    public Cursor(Type type, string resource)
        : this((type.OrThrowIfNull().Module.Assembly.GetManifestResourceStream(type, resource)
            ?? throw new ArgumentException(string.Format(SR.InvalidPictureType, nameof(resource), nameof(Cursor)), nameof(resource))))
    {
    }

    /// <summary>Loads a cursor from a stream containing a .cur or .ico file.</summary>
    public Cursor(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _cursorData = ReadAll(stream);
        LoadPicture(_cursorData);
        Shape = PlatformCursorShape.Custom;
    }

    internal string? CursorsProperty { get; }

    /// <summary>The platform shape, or <see cref="PlatformCursorShape.Custom"/> when <see cref="Bitmap"/> is used.</summary>
    internal PlatformCursorShape Shape { get; }

    /// <summary>The image of a custom cursor.</summary>
    internal Bitmap? Bitmap => _bitmap;

    /// <summary>Not supported: the cursor can move anywhere. Returns the bounds of the primary screen.</summary>
    public static Rectangle Clip
    {
        get => Screen.PrimaryScreen?.Bounds ?? Rectangle.Empty;
        set { }
    }

    /// <summary>
    ///  Gets or sets the cursor shown right now. The next mouse move over a control shows the cursor of that control
    ///  again, unless <see cref="Application.UseWaitCursor"/> or <see cref="Control.UseWaitCursor"/> are set.
    /// </summary>
    public static Cursor? Current
    {
        get => NTWindowManager.CurrentCursor;
        set => NTWindowManager.SetCurrentCursor(value);
    }

    /// <summary>A unique identifier of this cursor; there is no native cursor handle.</summary>
    [Obsolete(NTObsoletions.HandleMessage, DiagnosticId = NTObsoletions.DiagnosticId)]
    public IntPtr Handle => _handle;

    /// <summary>The hot spot of the cursor image.</summary>
    public Point HotSpot { get; private set; }

    /// <summary>The position of the mouse pointer in screen coordinates. Setting it is not supported.</summary>
    public static Point Position
    {
        get => NTSyntheticInput.Position ?? NTPlatform.Current.GetCursorPosition();
        set { }
    }

    /// <summary>The size of the cursor image.</summary>
    public Size Size => _bitmap?.Size ?? s_cursorSize;

    [Localizable(false)]
    [Bindable(true)]
    [DefaultValue(null)]
    [TypeConverter(typeof(StringConverter))]
    public object? Tag { get; set; }

    /// <summary>Returns <see cref="Handle"/>; native handles do not exist.</summary>
    [Obsolete(NTObsoletions.HandleMessage, DiagnosticId = NTObsoletions.DiagnosticId)]
    public IntPtr CopyHandle() => _handle;

    public void Dispose()
    {
        _bitmap?.Dispose();
        _bitmap = null;
    }

    /// <summary>Draws the cursor image at its natural size.</summary>
    public void Draw(Graphics g, Rectangle targetRect) => DrawImageCore(g, targetRect, stretch: false);

    /// <summary>Draws the cursor image stretched to <paramref name="targetRect"/>.</summary>
    public void DrawStretched(Graphics g, Rectangle targetRect) => DrawImageCore(g, targetRect, stretch: true);

    private void DrawImageCore(Graphics graphics, Rectangle targetRect, bool stretch)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        Bitmap image = _bitmap ?? StandardCursorImages.Get(Shape);
        Rectangle dest = stretch ? targetRect : new Rectangle(targetRect.Location, image.Size);
        graphics.DrawImage(image, dest);
    }

    /// <summary>Hides the mouse pointer over the application windows.</summary>
    public static void Hide() => NTWindowManager.SetCursorHidden(true);

    /// <summary>Shows the mouse pointer again.</summary>
    public static void Show() => NTWindowManager.SetCursorHidden(false);

    private void LoadPicture(byte[] data)
    {
        // .cur files are .ico files with type 2 and the hot spot stored instead of planes/bit count.
        if (data.Length < 22 || data[0] != 0 || data[1] != 0 || (data[2] != 1 && data[2] != 2))
        {
            throw new ArgumentException(string.Format(SR.InvalidPictureType, "picture", nameof(Cursor)), "picture");
        }

        byte[] ico = (byte[])data.Clone();
        if (data[2] == 2)
        {
            HotSpot = new Point(BitConverter.ToUInt16(data, 10), BitConverter.ToUInt16(data, 12));
            ico[2] = 1;

            // Planes = 1, bit count = 0 (unknown), so the decoder reads the depth from the bitmap header.
            int count = BitConverter.ToUInt16(data, 4);
            for (int i = 0; i < count; i++)
            {
                int entry = 6 + i * 16;
                ico[entry + 4] = 1;
                ico[entry + 5] = 0;
                ico[entry + 6] = 0;
                ico[entry + 7] = 0;
            }
        }

        using MemoryStream stream = new(ico);
        using Image image = Image.FromStream(stream);
        _bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(_bitmap);
        g.DrawImage(image, 0, 0, image.Width, image.Height);
    }

    private static byte[] ReadAll(Stream stream)
    {
        using MemoryStream ms = new();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    internal byte[] GetData() => _cursorData ?? throw new InvalidOperationException(SR.InvalidPictureFormat);

    void ISerializable.GetObjectData(SerializationInfo si, StreamingContext context)
    {
        if (_cursorData is not null)
        {
            si.AddValue("CursorData", _cursorData, typeof(byte[]));
        }
        else
        {
            throw new SerializationException(string.Format(SR.CursorNonSerializableHandle, ToString()));
        }
    }

    public override string ToString() => $"[Cursor: {CursorsProperty ?? base.ToString()}]";

    public static bool operator ==(Cursor? left, Cursor? right)
        => ReferenceEquals(left, right) || (left is not null && right is not null && left._handle == right._handle);

    public static bool operator !=(Cursor? left, Cursor? right) => !(left == right);

    public override int GetHashCode() => _handle.GetHashCode();

    public override bool Equals(object? obj) => obj is Cursor cursor && this == cursor;
}
