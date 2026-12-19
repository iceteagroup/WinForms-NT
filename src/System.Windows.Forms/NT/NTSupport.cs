// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms
{
    public partial class Control
    {
        internal void NTInvalidateInParentInternal() => NTInvalidateInParent();

        /// <summary>The control is about to be removed from its parent: repaint where it was, forget the mouse/focus.</summary>
        internal void NTOnRemovingFromParent()
        {
            NTInvalidateInParent();
            NTTopLevelWindow? window = NTTopLevel;
            window?.OnControlRemoved(this);
            if (ContainsFocus)
            {
                NTWindowManager.SetFocus(null);
            }

            if (NTWindowManager.CaptureControl is { } capture && (capture == this || Contains(capture)))
            {
                NTWindowManager.SetCapture(null);
            }
        }
    }

    public sealed partial class Application
    {
        private static Control? s_marshallingControl;

        /// <summary>The control used to marshal calls to the UI thread (Application.ThreadContext.MarshallingControl).</summary>
        internal static Control MarshallingControl
        {
            get
            {
                if (s_marshallingControl is null)
                {
                    NTDispatcher.EnsureUIThread();
                    s_marshallingControl = new Control(autoInstallSyncContext: false);
                }

                return s_marshallingControl;
            }
        }
    }

    /// <summary>Reports unhandled UI exceptions when no ThreadException handler exists (UnhandledExceptionMode.CatchException).</summary>
    internal static class NTExceptionReporter
    {
        /// <summary>
        ///  Whether UnhandledExceptionMode.Automatic catches UI exceptions and shows the ThreadExceptionDialog, like
        ///  Windows Forms (not on the headless platform, where tests expect the exception to propagate).
        /// </summary>
        internal static bool CatchesInAutomaticMode => ThreadExceptionDialog.NTShouldShowDefault;

        internal static void Report(Exception exception)
        {
            Console.Error.WriteLine($"Unhandled exception in the UI thread: {exception}");
            Trace.WriteLine(exception);
            ThreadExceptionDialog.NTShowDefault(exception);
        }
    }

    /// <summary>Images of the standard cursors, for <see cref="Cursor.Draw"/> (the platform shows the real cursors).</summary>
    internal static class StandardCursorImages
    {
        private static readonly Dictionary<PlatformCursorShape, Bitmap> s_images = [];

        internal static Bitmap Get(PlatformCursorShape shape)
        {
            lock (s_images)
            {
                if (!s_images.TryGetValue(shape, out Bitmap? bitmap))
                {
                    bitmap = Create(shape);
                    s_images[shape] = bitmap;
                }

                return bitmap;
            }
        }

        private static Bitmap Create(PlatformCursorShape shape)
        {
            Bitmap bitmap = new(32, 32, PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using Pen black = new(Color.Black, 1);
            using Pen white = new(Color.White, 3);
            switch (shape)
            {
                case PlatformCursorShape.IBeam:
                    g.DrawLine(white, 16, 4, 16, 28);
                    g.DrawLine(black, 16, 4, 16, 28);
                    g.DrawLine(black, 12, 4, 20, 4);
                    g.DrawLine(black, 12, 28, 20, 28);
                    break;
                case PlatformCursorShape.Cross:
                    g.DrawLine(black, 16, 2, 16, 30);
                    g.DrawLine(black, 2, 16, 30, 16);
                    break;
                case PlatformCursorShape.Wait:
                case PlatformCursorShape.AppStarting:
                    g.DrawEllipse(white, 6, 6, 20, 20);
                    using (Pen blue = new(Color.FromArgb(0, 120, 215), 3))
                    {
                        g.DrawArc(blue, 6, 6, 20, 20, 0, 270);
                    }

                    break;
                case PlatformCursorShape.Hidden:
                    break;
                default:
                    Point[] arrow = [new(0, 0), new(0, 22), new(6, 17), new(10, 26), new(13, 25), new(9, 16), new(16, 16)];
                    g.FillPolygon(Brushes.White, arrow);
                    g.DrawPolygon(black, arrow);
                    break;
            }

            return bitmap;
        }
    }

    /// <summary>
    ///  In-process drag and drop (DoDragDrop between controls of the application, and files dropped from the
    ///  operating system through the platform).
    /// </summary>
    internal static partial class NTDragDrop
    {
        private static object? s_data;
        private static DragDropEffects s_allowed;
        private static DragDropEffects s_result;
        private static Control? s_target;
        private static Control? s_source;
        private static bool s_done;

        internal static bool IsDragging { get; private set; }

        /// <summary>Runs a modal drag loop until the mouse button is released (Control.DoDragDrop).</summary>
        internal static DragDropEffects DoDragDrop(Control source, object data, DragDropEffects allowedEffects)
        {
            if (IsDragging)
            {
                return DragDropEffects.None;
            }

            if (NTPlatform.Current.DragSource is null)
            {
                Application.ThrowIfCannotBlock("DoDragDrop", "await DoDragDropAsync(...)");
            }

            if (Begin(source, data, allowedEffects) is { } platformSource)
            {
                // The platform's drag loop: other applications can be drop targets (NTDragDrop.Platform.cs).
                return DoPlatformDragDrop(platformSource);
            }

            try
            {
                Application.RunModalLoop(DragDone);
            }
            finally
            {
                End();
            }

            return s_result;
        }

        /// <summary>
        ///  The drag without a nested loop (Control.DoDragDropAsync): the task completes with the effect when the
        ///  mouse button is released. A platform with its own drag loop (other applications as drop targets) runs it,
        ///  blocking, and the task is complete on return.
        /// </summary>
        internal static Task<DragDropEffects> DoDragDropAsync(Control source, object data, DragDropEffects allowedEffects, Bitmap? dragImage = null, Point cursorOffset = default)
        {
            if (IsDragging)
            {
                return Task.FromResult(DragDropEffects.None);
            }

            if (NTPlatform.Current.DragSource is not null)
            {
                return Task.FromResult(DoDragDrop(source, data, allowedEffects, dragImage, cursorOffset));
            }

            Begin(source, data, allowedEffects);
            TaskCompletionSource<DragDropEffects> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Application.NTBeginWait(DragDone, exception =>
            {
                DragDropEffects result = s_result;
                End();
                if (exception is null)
                {
                    completion.TrySetResult(result);
                }
                else
                {
                    completion.TrySetException(exception);
                }
            });
            return completion.Task;
        }

        /// <summary>Starts a drag; returns the platform's drag source when the platform runs the drag itself.</summary>
        private static IPlatformDragSource? Begin(Control source, object data, DragDropEffects allowedEffects)
        {
            s_source = source;
            s_data = data is IDataObject ? data : new DataObject(data);
            s_allowed = allowedEffects;
            s_result = DragDropEffects.None;
            s_target = null;
            s_done = false;
            if (NTPlatform.Current.DragSource is { } platformSource)
            {
                return platformSource;
            }

            IsDragging = true;
            NTWindowManager.SetCapture(null);
            return null;
        }

        /// <summary>The condition that ends the in-process drag: the drop was made, or the button is no longer down.</summary>
        private static bool DragDone() => s_done || Control.MouseButtons == MouseButtons.None && !s_done && Finish(null, Point.Empty);

        private static void End()
        {
            IsDragging = false;
            s_data = null;
            s_source = null;
            s_target = null;
        }

        private static DragEventArgs CreateArgs(Control target, Point screen)
            => new((IDataObject?)s_data, (int)Control.ModifierKeys, screen.X, screen.Y, s_allowed, DragDropEffects.None);

        internal static void OnMouseMove(NTTopLevelWindow window, Point location)
        {
            Point screen = new(window.Window.Bounds.X + location.X, window.Window.Bounds.Y + location.Y);
            Control? hit = window.HitTest(location, out _);
            while (hit is not null && !hit.NTAcceptsDrop)
            {
                hit = hit.ParentInternal;
            }

            if (hit != s_target)
            {
                s_target?.OnDragLeaveInternal(EventArgs.Empty);
                s_target = hit;
                if (hit is not null)
                {
                    DragEventArgs enter = CreateArgs(hit, screen);
                    hit.OnDragEnterInternal(enter);
                    s_result = enter.Effect & s_allowed;
                }
                else
                {
                    s_result = DragDropEffects.None;
                }
            }
            else if (hit is not null)
            {
                DragEventArgs over = CreateArgs(hit, screen);
                over.Effect = s_result;
                hit.OnDragOverInternal(over);
                s_result = over.Effect & s_allowed;
            }

            GiveFeedbackEventArgs feedback = new(s_result, useDefaultCursors: true);
            s_source?.OnGiveFeedbackInternal(feedback);
            if (feedback.UseDefaultCursors)
            {
                window.SetCursor(s_result == DragDropEffects.None ? Cursors.No : Cursors.Default);
            }
        }

        internal static void OnMouseUp(NTTopLevelWindow window, Point location, MouseButtons button)
        {
            Point screen = new(window.Window.Bounds.X + location.X, window.Window.Bounds.Y + location.Y);
            Finish(window, screen);
        }

        private static bool Finish(NTTopLevelWindow? window, Point screen)
        {
            if (s_done)
            {
                return true;
            }

            s_done = true;
            if (s_target is not null && s_result != DragDropEffects.None && window is not null)
            {
                DragEventArgs drop = CreateArgs(s_target, screen);
                drop.Effect = s_result;
                s_target.OnDragDropInternal(drop);
                s_result = drop.Effect;
            }
            else
            {
                s_target?.OnDragLeaveInternal(EventArgs.Empty);
                s_result = DragDropEffects.None;
            }

            return true;
        }

        /// <summary>Files dropped from the operating system.</summary>
        internal static void DropFiles(NTTopLevelWindow window, Point location, string[] files)
        {
            Control? hit = window.HitTest(location, out _);
            while (hit is not null && !hit.NTAcceptsDrop)
            {
                hit = hit.ParentInternal;
            }

            if (hit is null)
            {
                return;
            }

            DataObject data = new(DataFormats.FileDrop, files);
            Point screen = new(window.Window.Bounds.X + location.X, window.Window.Bounds.Y + location.Y);
            DragEventArgs enter = new(data, 0, screen.X, screen.Y, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, DragDropEffects.None);
            hit.OnDragEnterInternal(enter);
            if (enter.Effect == DragDropEffects.None)
            {
                hit.OnDragLeaveInternal(EventArgs.Empty);
                return;
            }

            DragEventArgs drop = new(data, 0, screen.X, screen.Y, enter.AllowedEffect, enter.Effect);
            hit.OnDragDropInternal(drop);
        }
    }

    public partial class Control
    {
        internal void OnDragEnterInternal(DragEventArgs e) => OnDragEnter(e);

        internal void OnDragOverInternal(DragEventArgs e) => OnDragOver(e);

        internal void OnDragLeaveInternal(EventArgs e) => OnDragLeave(e);

        internal void OnDragDropInternal(DragEventArgs e) => OnDragDrop(e);

        internal void OnGiveFeedbackInternal(GiveFeedbackEventArgs e) => OnGiveFeedback(e);

        public DragDropEffects DoDragDrop(object data, DragDropEffects allowedEffects)
            => NTDragDrop.DoDragDrop(this, data, allowedEffects);

        public DragDropEffects DoDragDrop(object data, DragDropEffects allowedEffects, Bitmap? dragImage, Point cursorOffset, bool useDefaultDragImage)
            => NTDragDrop.DoDragDrop(this, data, allowedEffects, dragImage, cursorOffset);

        public DragDropEffects DoDragDropAsJson<T>(T data, DragDropEffects allowedEffects)
            => NTDragDrop.DoDragDrop(this, data!, allowedEffects);

        public DragDropEffects DoDragDropAsJson<T>(T data, DragDropEffects allowedEffects, Bitmap? dragImage, Point cursorOffset, bool useDefaultDragImage)
            => NTDragDrop.DoDragDrop(this, data!, allowedEffects, dragImage, cursorOffset);

        /// <summary>
        ///  WinForms-NT: begins a drag-and-drop operation like <see cref="DoDragDrop(object, DragDropEffects)"/>, without
        ///  blocking the calling code: the task completes with the final effect when the user drops the data or cancels.
        ///  Works on every platform, also where <see cref="Application.CanBlock"/> is <see langword="false"/> (the
        ///  drag-and-drop events are raised by the application's message loop meanwhile). On a platform that runs its
        ///  own drag loop (Windows OLE, macOS, Android, iOS) the method blocks like DoDragDrop and returns a completed task.
        /// </summary>
        public Task<DragDropEffects> DoDragDropAsync(object data, DragDropEffects allowedEffects)
            => NTDragDrop.DoDragDropAsync(this, data, allowedEffects);

        /// <summary>
        ///  WinForms-NT: begins a drag-and-drop operation with a drag image, without blocking the calling code. See
        ///  <see cref="DoDragDropAsync(object, DragDropEffects)"/>.
        /// </summary>
        public Task<DragDropEffects> DoDragDropAsync(object data, DragDropEffects allowedEffects, Bitmap? dragImage, Point cursorOffset, bool useDefaultDragImage)
            => NTDragDrop.DoDragDropAsync(this, data, allowedEffects, dragImage, cursorOffset);
    }
}

namespace System.Drawing.Drawing2D
{
    internal static class NTGraphicsPathExtensions
    {
        internal static void AddRoundedRectangle(this GraphicsPath path, Rectangle rect, Size radius)
            => path.AddPath(System.Windows.Forms.NTDrawingCompat.CreateRoundedRectangle(rect, radius), connect: false);

        internal static void AddRoundedRectangle(this GraphicsPath path, RectangleF rect, SizeF radius)
            => path.AddPath(System.Windows.Forms.NTDrawingCompat.CreateRoundedRectangle(rect, radius), connect: false);
    }
}
