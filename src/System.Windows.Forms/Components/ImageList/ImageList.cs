// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

/// <summary>
///  The ImageList is an object that stores a collection of Images, most
///  commonly used by other controls, such as the ListView, TreeView, or
///  Toolbar. You can add either bitmaps or Icons to the ImageList, and the
///  other controls will be able to use the Images as they desire.
/// </summary>
[Designer($"System.Windows.Forms.Design.ImageListDesigner, {Assemblies.SystemDesign}")]
[ToolboxItemFilter("System.Windows.Forms")]
[DefaultProperty(nameof(Images))]
[TypeConverter(typeof(ImageListConverter))]
[DesignerSerializer($"System.Windows.Forms.Design.ImageListCodeDomSerializer, {Assemblies.SystemDesign}",
    $"System.ComponentModel.Design.Serialization.CodeDomSerializer, {Assemblies.SystemDesign}")]
[SRDescription(nameof(SR.DescriptionImageList))]
public sealed partial class ImageList : Component
{
    private static readonly Color s_fakeTransparencyColor = Color.FromArgb(0x0d, 0x0b, 0x0c);
    private static readonly Size s_defaultImageSize = new(16, 16);

    private static int s_maxImageWidth;
    private static int s_maxImageHeight;
    private static bool s_isScalingInitialized;

    private NativeImageList? _nativeImageList;

    private ColorDepth _colorDepth = ColorDepth.Depth32Bit;
    private Size _imageSize = s_defaultImageSize;

    private ImageCollection? _imageCollection;

    // The usual handle virtualization problem, with a new twist: image
    // lists are lossy. At runtime, we delay handle creation as long as possible, and store
    // away the original images until handle creation (and hope no one disposes of the images!).
    // At design time, we keep the originals around indefinitely.
    // This variable will become null when the original images are lost.
    private List<Original>? _originals = [];
    private EventHandler? _recreateHandler;
    private EventHandler? _changeHandler;

    /// <summary>
    ///  Creates a new ImageList Control with a default image size of 16x16 pixels
    /// </summary>
    public ImageList()
    {
        if (!s_isScalingInitialized)
        {
            const int MaxDimension = 256;
            s_maxImageWidth = ScaleHelper.ScaleToInitialSystemDpi(MaxDimension);
            s_maxImageHeight = ScaleHelper.ScaleToInitialSystemDpi(MaxDimension);
            s_isScalingInitialized = true;
        }
    }

    /// <summary>
    ///  Creates a new ImageList Control with a default image size of 16x16
    ///  pixels and adds the ImageList to the passed in container.
    /// </summary>
    public ImageList(IContainer container) : this()
    {
        ArgumentNullException.ThrowIfNull(container);

        container.Add(this);
    }

    /// <summary>
    ///  Retrieves the color depth of the imagelist.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [SRDescription(nameof(SR.ImageListColorDepthDescr))]
    public ColorDepth ColorDepth
    {
        get => _colorDepth;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);

            if (_colorDepth == value)
            {
                return;
            }

            _colorDepth = value;
            PerformRecreateHandle();
        }
    }

    private bool ShouldSerializeColorDepth() => Images.Count == 0;

    private void ResetColorDepth() => ColorDepth = ColorDepth.Depth32Bit;

    /// <summary>
    ///  A managed identifier of the image store (there is no Win32 HIMAGELIST in WinForms-NT).
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ImageListHandleDescr))]
    [Obsolete(NTObsoletions.HandleMessage, DiagnosticId = NTObsoletions.DiagnosticId)]
    public IntPtr Handle
    {
        get
        {
            return NativeList.HIMAGELIST;
        }
    }

    /// <summary>The image store, created on demand (what getting <see cref="Handle"/> did).</summary>
    internal NativeImageList NativeList
    {
        get
        {
            if (_nativeImageList is null)
            {
                CreateHandle();
            }

            return _nativeImageList;
        }
    }

    /// <summary>
    ///  Whether or not the underlying Win32 handle has been created.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ImageListHandleCreatedDescr))]
    [MemberNotNullWhen(true, nameof(_nativeImageList))]
    public bool HandleCreated => _nativeImageList is not null;

    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(null)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.ImageListImagesDescr))]
    [MergableProperty(false)]
    public ImageCollection Images => _imageCollection ??= new ImageCollection(this);

    /// <summary>
    ///  Returns the size of the images in the ImageList
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Localizable(true)]
    [SRDescription(nameof(SR.ImageListSizeDescr))]
    public Size ImageSize
    {
        get => _imageSize;
        set
        {
            if (value.IsEmpty)
            {
                throw new ArgumentException(string.Format(SR.InvalidArgument, nameof(ImageSize), "Size.Empty"), nameof(value));
            }

            // ImageList appears to consume an exponential amount of memory
            // based on image size x bpp. Restrict this to a reasonable maximum
            // to keep people's systems from crashing.
            if (value.Width <= 0 || value.Width > s_maxImageWidth)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, string.Format(SR.InvalidBoundArgument, "ImageSize.Width", value.Width, 1, s_maxImageWidth));
            }

            if (value.Height <= 0 || value.Height > s_maxImageHeight)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, string.Format(SR.InvalidBoundArgument, "ImageSize.Height", value.Height, 1, s_maxImageHeight));
            }

            if (_imageSize.Width != value.Width || _imageSize.Height != value.Height)
            {
                _imageSize = new Size(value.Width, value.Height);
                PerformRecreateHandle();
            }
        }
    }

    private bool ShouldSerializeImageSize() => Images.Count == 0;

    /// <summary>
    ///  Returns an ImageListStreamer, or null if the image list is empty.
    /// </summary>
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.ImageListImageStreamDescr))]
    public ImageListStreamer? ImageStream
    {
        get
        {
            if (Images.Empty)
            {
                return null;
            }

            // No need for us to create the handle, because any serious attempts to use the
            // ImageListStreamer will do it for us.
            return new ImageListStreamer(this);
        }
        set
        {
            if (value is null)
            {
                DestroyHandle();
                Images.Clear();
                return;
            }

            if (value.GetNativeImageList() is not { } himl || himl == _nativeImageList)
            {
                return;
            }

            bool recreatingHandle = HandleCreated; // We only need to fire RecreateHandle if there was a previous handle
            DestroyHandle();
            _originals = null;
            _nativeImageList = himl.Duplicate();
            _imageSize = _nativeImageList.ImageSize;
            if (value.ColorDepth is { } depth)
            {
                _colorDepth = depth;
            }

            Images.ResetKeys();
            if (recreatingHandle)
            {
                OnRecreateHandle(EventArgs.Empty);
            }
        }
    }

#if DEBUG
    internal bool IsDisposed { get; private set; }
#endif

    [SRCategory(nameof(SR.CatData))]
    [Localizable(false)]
    [Bindable(true)]
    [SRDescription(nameof(SR.ControlTagDescr))]
    [DefaultValue(null)]
    [TypeConverter(typeof(StringConverter))]
    public object? Tag { get; set; }

    /// <summary>
    ///  The color to treat as transparent.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.ImageListTransparentColorDescr))]
    public Color TransparentColor { get; set; } = Color.Transparent;

    private bool UseTransparentColor => TransparentColor.A > 0;

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [SRDescription(nameof(SR.ImageListOnRecreateHandleDescr))]
    public event EventHandler? RecreateHandle
    {
        add => _recreateHandler += value;
        remove => _recreateHandler -= value;
    }

    internal event EventHandler? ChangeHandle
    {
        add => _changeHandler += value;
        remove => _changeHandler -= value;
    }

    private Bitmap CreateBitmap(Original original, out bool ownsBitmap)
    {
        Color transparent = TransparentColor;
        ownsBitmap = false;
        if ((original._options & OriginalOptions.CustomTransparentColor) != 0)
        {
            transparent = original._customTransparentColor;
        }

        Bitmap bitmap;
        if (original._image is Bitmap originalBitmap)
        {
            bitmap = originalBitmap;
        }
        else if (original._image is Icon originalIcon)
        {
            bitmap = originalIcon.ToBitmap();
            ownsBitmap = true;
        }
        else if ((original._options & OriginalOptions.ImageStrip) == 0)
        {
            // A vector image (SVG, metafile): drawn at the list's size, so it stays sharp.
            bitmap = new Bitmap((Image)original._image, _imageSize);
            ownsBitmap = true;
        }
        else
        {
            bitmap = new Bitmap((Image)original._image);
            ownsBitmap = true;
        }

        if (transparent.A > 0)
        {
            // ImageList_AddMasked doesn't work on high color bitmaps,
            // so we always create the mask ourselves
            Bitmap source = bitmap;
            bitmap = (Bitmap)bitmap.Clone();
            bitmap.MakeTransparent(transparent);
            NTStockGlyphs.OnCopied(source, bitmap);
            if (ownsBitmap)
            {
                source.Dispose();
            }

            ownsBitmap = true;
        }

        Size size = bitmap.Size;
        if ((original._options & OriginalOptions.ImageStrip) != 0)
        {
            // strip width must be a positive multiple of image list width
            if (size.Width == 0 || (size.Width % _imageSize.Width) != 0)
            {
                throw new ArgumentException(SR.ImageListStripBadWidth, nameof(original));
            }

            if (size.Height != _imageSize.Height)
            {
                throw new ArgumentException(SR.ImageListImageTooShort, nameof(original));
            }
        }
        else if (!size.Equals(ImageSize))
        {
            Bitmap source = bitmap;
            bitmap = NativeImageList.Scale(source, new Rectangle(Point.Empty, source.Size), ImageSize);
            NTStockGlyphs.OnCopied(source, bitmap);
            if (ownsBitmap)
            {
                source.Dispose();
            }

            ownsBitmap = true;
        }

        return bitmap;
    }

    private int AddIconToHandle(Original original, Icon icon)
    {
        try
        {
            Debug.Assert(HandleCreated, "Calling AddIconToHandle when there is no handle");
            using Bitmap bitmap = icon.ToBitmap();
            return _nativeImageList.Add(bitmap);
        }
        finally
        {
            if ((original._options & OriginalOptions.OwnsImage) != 0)
            {
                // This is to handle the case were we clone the icon (see why below)
                icon.Dispose();
            }
        }
    }

    /// <summary>
    ///  Add the given <paramref name="bitmap"/> to the <see cref="ImageList"/> handle.
    /// </summary>
    private int AddToHandle(Bitmap bitmap)
    {
        Debug.Assert(HandleCreated, "Calling AddToHandle when there is no handle");
        return _nativeImageList.Add(bitmap);
    }

    /// <summary>
    ///  Creates the underlying HIMAGELIST handle, and sets up all the
    ///  appropriate values with it. Inheriting classes overriding this method
    ///  should not forget to call base.createHandle();
    /// </summary>
    [MemberNotNull(nameof(_nativeImageList))]
    private void CreateHandle()
    {
        Debug.Assert(_nativeImageList is null, "Handle already created, this may be a source of temporary GDI leaks");

        // The color depth is kept as a property: images are always stored as 32bpp ARGB.
        _nativeImageList?.Dispose();
        _nativeImageList = new NativeImageList(_imageSize);

        Debug.Assert(_originals is not null, "Handle not yet created, yet original images are gone");
        for (int i = 0; i < _originals.Count; i++)
        {
            Original original = _originals[i];
            if (original._image is Icon originalIcon)
            {
                AddIconToHandle(original, originalIcon);
                // NOTE: if we own the icon (it's been created by us) this WILL dispose the icon to avoid a GDI leak
                // **** original.image is NOT LONGER VALID AFTER THIS POINT ***
            }
            else
            {
                Bitmap bitmapValue = CreateBitmap(original, out bool ownsBitmap);
                AddToHandle(bitmapValue);
                if (ownsBitmap)
                {
                    bitmapValue.Dispose();
                }
            }
        }

        _originals = null;
    }

    // Don't merge this function into Dispose() -- that base.Dispose() will damage the design time experience
    private void DestroyHandle()
    {
        if (HandleCreated)
        {
            _nativeImageList.Dispose();
            _nativeImageList = null;
            _originals = [];
        }
    }

    /// <summary>
    ///  Releases the unmanaged resources used by the <see cref="ImageList" />
    ///  and optionally releases the managed resources.
    /// </summary>
    /// <param name="disposing">
    ///  <see langword="true" /> to release both managed and unmanaged resources;
    ///  <see langword="false" /> to release only unmanaged resources.
    /// </param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_originals is not null)
            {
                // we might own some of the stuff that's not been created yet
                foreach (Original original in _originals)
                {
                    if ((original._options & OriginalOptions.OwnsImage) != 0)
                    {
                        ((IDisposable)original._image).Dispose();
                    }
                }
            }

            DestroyHandle();
        }

#if DEBUG
        // At this stage we've released all resources, and the component is essentially disposed
        IsDisposed = true;
#endif

        base.Dispose(disposing);
    }

    /// <summary>
    ///  Draw the image indicated by the given index on the given Graphics
    ///  at the given location.
    /// </summary>
    public void Draw(Graphics g, Point pt, int index) => Draw(g, pt.X, pt.Y, index);

    /// <summary>
    ///  Draw the image indicated by the given index on the given Graphics
    ///  at the given location.
    /// </summary>
    public void Draw(Graphics g, int x, int y, int index) => Draw(g, x, y, _imageSize.Width, _imageSize.Height, index);

    /// <summary>
    ///  NT: draws an icon of a control (tree, list view, tab) on <paramref name="background"/>: as
    ///  <see cref="Draw(Graphics, int, int, int, int, int)"/>, adapted when the background is dark in a dark theme
    ///  (<see cref="NTDarkIcons"/>). <see cref="Draw(Graphics, int, int, int)"/>, which applications call, draws the
    ///  image unchanged.
    /// </summary>
    internal void NTDrawIcon(Graphics g, int x, int y, int width, int height, int index, Color background)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Images.Count);
        ArgumentNullException.ThrowIfNull(g);

        using NTMirror.Scope mirror = NTMirror.CounterMirror(g, new Rectangle(x, y, width, height));
        NativeList.Draw(g, index, x, y, width, height, NTDarkIcons.AppliesTo(background));
    }

    /// <inheritdoc cref="NTDrawIcon(Graphics, int, int, int, int, int, Color)"/>
    internal void NTDrawIcon(Graphics g, int x, int y, int index, Color background)
        => NTDrawIcon(g, x, y, _imageSize.Width, _imageSize.Height, index, background);

    /// <summary>
    ///  Draw the image indicated by the given index using the location, size
    ///  and raster op code specified. The image is stretched or compressed as
    ///  necessary to fit the bounds provided.
    /// </summary>
    public void Draw(Graphics g, int x, int y, int width, int height, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Images.Count);

        ArgumentNullException.ThrowIfNull(g);

        // NT: in a mirrored control (RightToLeftLayout) the image lands at its mirrored place but is not reversed.
        using NTMirror.Scope mirror = NTMirror.CounterMirror(g, new Rectangle(x, y, width, height));
        NativeList.Draw(g, index, x, y, width, height);
    }

    /// <summary>
    ///  Returns the image specified by the given index. The bitmap returned is a
    ///  copy of the original image.
    /// </summary>
    // NOTE: forces handle creation, so doesn't return things from the original list

    private Bitmap GetBitmap(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Images.Count);

        // The store keeps 32bpp ARGB images: the copy keeps the alpha channel.
        return NativeList.GetBitmap(index);
    }

    /// <summary>
    ///  Called when the Handle property changes.
    /// </summary>
    private void OnRecreateHandle(EventArgs eventargs) => _recreateHandler?.Invoke(this, eventargs);

    private void OnChangeHandle(EventArgs eventargs) => _changeHandler?.Invoke(this, eventargs);

    // PerformRecreateHandle doesn't quite do what you would suspect.
    // Any existing images in the imagelist will NOT be copied to the
    // new image list -- they really should.

    // The net effect is that if you add images to an imagelist, and
    // then e.g. change the ImageSize any existing images will be lost
    // and you will have to add them back. This is probably a corner case
    // but it should be mentioned.
    //
    // The fix isn't as straightforward as you might think, i.e. we
    // cannot just blindly store off the images and copy them into
    // the newly created imagelist. E.g. say you change the ColorDepth
    // from 8-bit to 32-bit. Just copying the 8-bit images would be wrong.
    // Therefore we are going to leave this as is. Users should make sure
    // to set these properties before actually adding the images.

    // The Designer works around this by shadowing any Property that ends
    // up calling PerformRecreateHandle (ImageSize, ColorDepth, ImageStream).

    // Thus, if you add a new Property to ImageList which ends up calling
    // PerformRecreateHandle, you must shadow the property in ImageListDesigner.
    private void PerformRecreateHandle()
    {
        if (!HandleCreated)
        {
            return;
        }

        if (_originals is null || Images.Empty)
        {
            // spoof it into thinking this is the first CreateHandle
            _originals = [];
        }

        DestroyHandle();
        CreateHandle();
        OnRecreateHandle(EventArgs.Empty);
    }

    private void ResetImageSize() => ImageSize = s_defaultImageSize;

    private void ResetTransparentColor() => TransparentColor = Color.LightGray;

    private bool ShouldSerializeTransparentColor() => !TransparentColor.Equals(Color.LightGray);

    /// <summary>
    ///  Returns a string representation for this control.
    /// </summary>
    public override string ToString()
        => Images is null
           ? base.ToString()
           : $"{base.ToString()} Images.Count: {Images.Count}, ImageSize: {ImageSize}";

}
