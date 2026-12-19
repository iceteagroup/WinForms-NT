// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Drag and drop with other applications, for platforms that have a native drag loop
///  (<see cref="IPlatform.DragSource"/>) and native drop targets (<see cref="IPlatformDropTarget"/>, implemented by
///  <see cref="NTTopLevelWindow"/>). A drag started by the application runs in the platform's loop; while it runs,
///  the drop target callbacks of the application's own windows use the original data object (every format and object
///  round-trips in process), other applications see its <see cref="PlatformDataContent"/>.
/// </summary>
internal static partial class NTDragDrop
{
    private static bool s_platformDrag;
    private static Control? s_platformTarget;
    private static IDataObject? s_platformData;
    private static PlatformDataContent? s_platformContent;
    private static DragDropEffects s_platformEffect;
    private static Bitmap? s_dragImage;
    private static Point s_dragImageOffset;

    /// <summary>The formats of <paramref name="data"/> that other applications understand.</summary>
    internal static PlatformDataContent ToPlatformContent(IDataObject data)
    {
        string? text = data.GetData(DataFormats.UnicodeText, autoConvert: true) as string;
        byte[]? png = null;
        if (data.GetData(DataFormats.Bitmap, autoConvert: true) is Image image)
        {
            using MemoryStream stream = new();
            image.Save(stream, ImageFormat.Png);
            png = stream.ToArray();
        }

        string[]? files = data.GetData(DataFormats.FileDrop, autoConvert: true) switch
        {
            string[] array when array.Length > 0 => array,
            string single when !string.IsNullOrEmpty(single) && data.GetDataPresent(DataFormats.FileDrop, autoConvert: false) => [single],
            _ => null,
        };

        return new PlatformDataContent
        {
            Text = text,
            Png = png,
            Files = files,
            Html = data.GetData(DataFormats.Html, autoConvert: false) as string,
            Rtf = data.GetData(DataFormats.Rtf, autoConvert: false) as string,
        };
    }

    /// <summary>A data object with the formats of <paramref name="content"/>.</summary>
    internal static DataObject ToDataObject(PlatformDataContent content)
    {
        DataObject data = new();
        if (content.IsPending)
        {
            // The formats of a drag whose data comes with the drop (Android, iOS): present, with empty values.
            if (content.Text is not null)
            {
                data.SetData(DataFormats.UnicodeText, autoConvert: true, string.Empty);
            }

            if (content.Png is not null)
            {
                data.SetData(DataFormats.Bitmap, autoConvert: true, new Bitmap(1, 1));
            }

            if (content.Files is not null)
            {
                data.SetData(DataFormats.FileDrop, autoConvert: true, Array.Empty<string>());
            }

            if (content.Html is not null)
            {
                data.SetData(DataFormats.Html, autoConvert: false, string.Empty);
            }

            if (content.Rtf is not null)
            {
                data.SetData(DataFormats.Rtf, autoConvert: false, string.Empty);
            }

            return data;
        }

        if (content.Text is not null)
        {
            data.SetData(DataFormats.UnicodeText, autoConvert: true, content.Text);
        }

        if (content.Png is not null)
        {
            try
            {
                data.SetData(DataFormats.Bitmap, autoConvert: true, new Bitmap(new MemoryStream(content.Png)));
            }
            catch (Exception ex) when (ex is ArgumentException or ExternalException)
            {
            }
        }

        if (content.Files is { Count: > 0 } files)
        {
            data.SetData(DataFormats.FileDrop, autoConvert: true, files.ToArray());
        }

        if (content.Html is not null)
        {
            data.SetData(DataFormats.Html, autoConvert: false, content.Html);
        }

        if (content.Rtf is not null)
        {
            data.SetData(DataFormats.Rtf, autoConvert: false, content.Rtf);
        }

        return data;
    }

    /// <summary>Runs the drag prepared by <see cref="DoDragDrop"/> in the platform's drag loop.</summary>
    private static DragDropEffects DoPlatformDragDrop(IPlatformDragSource platformSource)
    {
        Control? source = s_source;
        IsDragging = true;
        s_platformDrag = true;
        NTWindowManager.SetCapture(null);
        try
        {
            PlatformDataContent content = ToPlatformContent((IDataObject)s_data!);
            return platformSource.DoDragDrop(content, s_allowed, effect =>
            {
                GiveFeedbackEventArgs feedback = new(effect, useDefaultCursors: true);
                source?.OnGiveFeedbackInternal(feedback);
                return feedback.UseDefaultCursors;
            });
        }
        finally
        {
            IsDragging = false;
            s_platformDrag = false;
            s_data = null;
            s_source = null;
            s_target = null;
            ResetPlatformTarget();
        }
    }

    private static void ResetPlatformTarget()
    {
        s_platformTarget = null;
        s_platformData = null;
        s_platformContent = null;
        s_platformEffect = DragDropEffects.None;
    }

    /// <summary>
    ///  The data of a platform drag: the application's own data object, or the content of another application (made
    ///  again when the data of a pending content arrives with the drop).
    /// </summary>
    private static IDataObject PlatformData(PlatformDataContent content)
    {
        if (s_platformDrag && s_data is IDataObject own)
        {
            return own;
        }

        if (s_platformData is null || (s_platformContent is { IsPending: true } && !ReferenceEquals(content, s_platformContent)))
        {
            s_platformData = ToDataObject(content);
            s_platformContent = content;
        }

        return s_platformData;
    }

    /// <summary>
    ///  The image a platform shows under the finger or the pointer during a drag started by the application (Android's
    ///  drag shadow, iOS's drag preview): the image given to <see cref="Control.DoDragDrop(object, DragDropEffects, Bitmap?, Point, bool)"/>,
    ///  else a snapshot of the source control, scaled down to fit <paramref name="maxSize"/>; <see langword="null"/>
    ///  outside a drag or when the control cannot be drawn. The caller disposes it. UI thread.
    /// </summary>
    /// <param name="maxSize">The largest size, in logical units.</param>
    /// <param name="offset">The point of the image under the finger.</param>
    internal static Bitmap? CreatePlatformDragImage(Size maxSize, out Point offset)
    {
        offset = Point.Empty;
        if (!s_platformDrag)
        {
            return null;
        }

        try
        {
            Bitmap? image = null;
            if (s_dragImage is { } given)
            {
                image = new Bitmap(given);
                offset = s_dragImageOffset;
            }
            else if (s_source is { IsDisposed: false, Width: > 0, Height: > 0 } source)
            {
                image = new Bitmap(source.Width, source.Height);
                source.DrawToBitmap(image, new Rectangle(Point.Empty, source.Size));
                Point mouse = source.PointToClient(Control.MousePosition);
                offset = new Point(Math.Clamp(mouse.X, 0, source.Width), Math.Clamp(mouse.Y, 0, source.Height));
            }

            if (image is null || (image.Width <= maxSize.Width && image.Height <= maxSize.Height))
            {
                return image;
            }

            double scale = Math.Min((double)maxSize.Width / image.Width, (double)maxSize.Height / image.Height);
            Bitmap scaled = new(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
            using (Graphics graphics = Graphics.FromImage(scaled))
            {
                graphics.DrawImage(image, new Rectangle(Point.Empty, scaled.Size));
            }

            offset = new Point((int)(offset.X * scale), (int)(offset.Y * scale));
            image.Dispose();
            return scaled;
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Records the image of <see cref="Control.DoDragDrop(object, DragDropEffects, Bitmap?, Point, bool)"/> for the platform's drag.</summary>
    internal static DragDropEffects DoDragDrop(Control source, object data, DragDropEffects allowedEffects, Bitmap? dragImage, Point cursorOffset)
    {
        s_dragImage = dragImage;
        s_dragImageOffset = cursorOffset;
        try
        {
            return DoDragDrop(source, data, allowedEffects);
        }
        finally
        {
            s_dragImage = null;
        }
    }

    private static Control? DropTargetAt(NTTopLevelWindow window, Point location)
    {
        if (window.IsDisposed || window.ModalBlocked)
        {
            return null;
        }

        Control? hit = window.HitTest(location, out _);
        while (hit is not null && !hit.NTAcceptsDrop)
        {
            hit = hit.ParentInternal;
        }

        return hit is not null && hit.Enabled ? hit : null;
    }

    /// <summary>A platform drag entered or moved over <paramref name="window"/> (<see cref="IPlatformDropTarget.OnDragOver"/>).</summary>
    internal static DragDropEffects PlatformDragOver(NTTopLevelWindow window, Point location, PlatformDataContent content, int keyState, DragDropEffects allowed)
    {
        Point screen = new(window.Window.Bounds.X + location.X, window.Window.Bounds.Y + location.Y);
        IDataObject data = PlatformData(content);
        Control? hit = DropTargetAt(window, location);
        if (hit != s_platformTarget)
        {
            s_platformTarget?.OnDragLeaveInternal(EventArgs.Empty);
            s_platformTarget = hit;
            s_platformEffect = DragDropEffects.None;
            if (hit is not null)
            {
                DragEventArgs enter = new(data, keyState, screen.X, screen.Y, allowed, DragDropEffects.None);
                hit.OnDragEnterInternal(enter);
                s_platformEffect = enter.Effect & allowed;
            }
        }
        else if (hit is not null)
        {
            DragEventArgs over = new(data, keyState, screen.X, screen.Y, allowed, s_platformEffect);
            hit.OnDragOverInternal(over);
            s_platformEffect = over.Effect & allowed;
        }

        // The platform's drag loop does not run the dispatcher: paint the feedback of the targets now.
        NTWindowManager.LayoutAndPaintAll();
        return s_platformEffect;
    }

    /// <summary>The platform drag left the window or was canceled.</summary>
    internal static void PlatformDragLeave()
    {
        Control? target = s_platformTarget;
        ResetPlatformTarget();
        target?.OnDragLeaveInternal(EventArgs.Empty);
        NTWindowManager.LayoutAndPaintAll();
    }

    /// <summary>The platform drag was dropped on <paramref name="window"/>.</summary>
    internal static DragDropEffects PlatformDragDrop(NTTopLevelWindow window, Point location, PlatformDataContent content, int keyState, DragDropEffects allowed)
    {
        DragDropEffects effect = PlatformDragOver(window, location, content, keyState, allowed);
        Control? target = s_platformTarget;
        IDataObject data = PlatformData(content);
        ResetPlatformTarget();
        if (target is null || effect == DragDropEffects.None)
        {
            target?.OnDragLeaveInternal(EventArgs.Empty);
            return DragDropEffects.None;
        }

        Point screen = new(window.Window.Bounds.X + location.X, window.Window.Bounds.Y + location.Y);
        DragEventArgs drop = new(data, keyState, screen.X, screen.Y, allowed, effect);
        target.OnDragDropInternal(drop);
        NTWindowManager.LayoutAndPaintAll();
        return drop.Effect & allowed;
    }
}
