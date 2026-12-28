// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Drawing;

namespace System.Windows.Forms;

// The view of the DropZone: the client side of wisej.web.DropZone.js (file queue, validation replies, sequential
// "uploads", progress and the file rows) and the look of DropZone.mixin.theme. Files come from the platform file
// drop (the SDL backend), from in-process drag and drop of DataFormats.FileDrop data, or from the Browse event.
public partial class DropZone
{
    private enum EntryStatus
    {
        Validating,
        Invalid,
        Queued,
        Uploading,
        Completed,
        Failed,
        Canceled,
    }

    private sealed class Entry
    {
        public required DropZoneFile File { get; init; }

        public EntryStatus Status { get; set; }

        public string? Error { get; set; }

        public long Loaded { get; set; }

        public Rectangle Row { get; set; }

        public Rectangle Action { get; set; }

        public Rectangle Type { get; set; }

        public Rectangle Name { get; set; }

        public Rectangle Message { get; set; }

        public Rectangle Progress { get; set; }

        public Rectangle Remove { get; set; }
    }

    private readonly record struct PartKey(string Kind, Entry? Entry);

    private static readonly object s_browseEvent = new();
    private static readonly PartKey s_browseKey = new("browse", null);

    private WorkflowParts _parts = null!;
    private WorkflowScrollBar _scrollBar = null!;
    private readonly List<Entry> _entries = [];
    private Entry? _active;
    private int _sequence;
    private bool _paused;
    private bool _runRequested;
    private bool _dragOver;
    private Rectangle _surface;
    private Rectangle _browse;
    private Rectangle _browseIcon;
    private Rectangle _browseText;
    private Rectangle _hint;
    private bool _layoutValid;
    private bool _inLayout;

    /// <summary>Initializes a drop zone accepting any file type.</summary>
    public DropZone()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
        AllowDrop = true;
        _parts = new WorkflowParts(this);
        _scrollBar = new WorkflowScrollBar(this);
        _scrollBar.ValueChanged += () => _parts.ScrollOffset = _scrollBar.Value;
        _parts.FocusChanged += part => _scrollBar.EnsureVisible(part.Bounds);
        Disposed += (s, e) =>
        {
            _paused = true;
            _active = null;
            _parts.Dispose();
        };
    }

    // ---------------------------------------------------------------------------------------------------------
    // WinForms-NT additions: Browse and AddFiles
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Occurs when the user activates the browse button (WinForms-NT). Wisej opens the browser's file picker; here the
    /// handler shows a picker of its choice and adds the chosen paths to <see cref="DropZoneBrowseEventArgs.FileNames"/>.
    /// When no handler adds files or sets <see cref="DropZoneBrowseEventArgs.Handled"/>, the drop zone shows an
    /// <see cref="OpenFileDialog"/> filtered by <see cref="AllowedExtensions"/>.
    /// </summary>
    [Category("Action"), Description("Occurs when the user activates the browse button; add the chosen paths to FileNames.")]
    public event EventHandler<DropZoneBrowseEventArgs> Browse
    {
        add => Events.AddHandler(s_browseEvent, value);
        remove => Events.RemoveHandler(s_browseEvent, value);
    }

    /// <summary>Raises <see cref="Browse"/>.</summary>
    /// <param name="e">The browse request; files added to FileNames are queued after the handlers ran.</param>
    protected virtual void OnBrowse(DropZoneBrowseEventArgs e) => ((EventHandler<DropZoneBrowseEventArgs>)Events[s_browseEvent])?.Invoke(this, e);

    /// <summary>
    /// Adds local files to the queue as if they were dropped (WinForms-NT): they are validated, raise FilesAdded or
    /// ValidationFailed, and are uploaded according to <see cref="UploadMode"/>.
    /// </summary>
    /// <param name="paths">The full paths of the files.</param>
    public void AddFiles(params string[] paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!Enabled || paths.Length == 0)
        {
            return;
        }

        if (!Multiple && paths.Length > 1)
        {
            paths = paths[..1];
        }

        List<Entry> added = [];
        foreach (string path in paths.Take(1000))
        {
            if (string.IsNullOrEmpty(path))
            {
                continue;
            }

            long size;
            try
            {
                FileInfo info = new(path);
                size = info.Exists ? info.Length : 0;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                size = 0;
            }

            string id = "f" + DateTime.UtcNow.Ticks.ToString("x", CultureInfo.InvariantCulture) + "-" + (++_sequence).ToString(CultureInfo.InvariantCulture);
            Entry entry = new() { File = new DropZoneFile(id, Path.GetFileName(path), size, path), Status = EntryStatus.Validating };
            _entries.Add(entry);
            added.Add(entry);
        }

        UpdateView();
        foreach ((DropZoneFile file, string error) in ProcessFilesAdded(added.Select(e => e.File)))
        {
            Entry? entry = _entries.Find(e => ReferenceEquals(e.File, file));
            if (entry is null || entry.Status != EntryStatus.Validating)
            {
                continue;
            }

            entry.Status = error is not null ? EntryStatus.Invalid : EntryStatus.Queued;
            entry.Error = error;
        }

        // Files the control could not reply to (disabled, hidden) are dropped from the queue.
        _entries.RemoveAll(e => e.Status == EntryStatus.Validating);
        UpdateView();
        if ((UploadMode != DropZoneUploadMode.Manual || _runRequested) && !_paused)
        {
            SendNext();
        }
    }

    private void RequestBrowse()
    {
        if (!Enabled)
        {
            return;
        }

        DropZoneBrowseEventArgs e = new() { Multiple = Multiple, AllowedExtensions = AllowedExtensions };
        OnBrowse(e);
        if (!e.Handled && e.FileNames.Count == 0)
        {
            // No handler chose files: the default picker, like the browser's file input. Where the platform cannot
            // block, the files are added when the dialog has closed.
            ShowOpenFileDialog(e);
            return;
        }

        if (e.FileNames.Count > 0)
        {
            AddFiles([.. e.FileNames]);
        }
    }

    /// <summary>The default browse behavior: an <see cref="OpenFileDialog"/> filtered by the allowed extensions.</summary>
    private void ShowOpenFileDialog(DropZoneBrowseEventArgs e)
    {
        OpenFileDialog dialog = new() { Multiselect = e.Multiple, CheckFileExists = true };
        if (e.AllowedExtensions.Count > 0)
        {
            string patterns = string.Join(";", e.AllowedExtensions.Select(x => "*" + (x.StartsWith('.') ? x : "." + x)));
            dialog.Filter = $"Allowed files ({patterns})|{patterns}|All files (*.*)|*.*";
        }

        dialog.NTShowDialogOrBegin(FindForm(), result =>
        {
            using (dialog)
            {
                if (result == DialogResult.OK)
                {
                    foreach (string file in dialog.FileNames)
                    {
                        e.FileNames.Add(file);
                    }
                }
            }

            if (e.FileNames.Count > 0 && !IsDisposed)
            {
                AddFiles([.. e.FileNames]);
            }
        });
    }

    // ---------------------------------------------------------------------------------------------------------
    // Upload queue (the client side of the web widget)
    // ---------------------------------------------------------------------------------------------------------

    private void ClientUpload()
    {
        _paused = false;
        _runRequested = true;
        SendNext();
    }

    private void ClientCancelUpload()
    {
        _paused = true;
        _runRequested = false;
        if (_active is { } entry)
        {
            entry.Status = EntryStatus.Canceled;
            entry.Error = null;
            _active = null;
            ProcessUploadFailed(entry.File.Id, "Upload canceled.");
            UpdateView();
        }
    }

    private void ClientClear()
    {
        ClientCancelUpload();
        _entries.Clear();
        _paused = false;
        UpdateView();
    }

    private void SendNext()
    {
        if (_paused || _active is not null || !Enabled || IsDisposed)
        {
            return;
        }

        Entry? entry = _entries.Find(e => e.Status == EntryStatus.Queued);
        if (entry is null)
        {
            if (!_entries.Exists(e => e.Status == EntryStatus.Validating))
            {
                _runRequested = false;
            }

            return;
        }

        _active = entry;
        entry.Status = EntryStatus.Uploading;
        UpdateView();
        if (IsHandleCreated)
        {
            BeginInvoke(() => Transfer(entry));
        }
        else
        {
            Transfer(entry);
        }
    }

    private void Transfer(Entry entry)
    {
        if (IsDisposed || !ReferenceEquals(_active, entry) || entry.Status != EntryStatus.Uploading)
        {
            return;
        }

        entry.Loaded = entry.File.Size;
        ProcessUploadProgress(entry.File.Id, entry.Loaded);
        if (!ReferenceEquals(_active, entry) || entry.Status != EntryStatus.Uploading)
        {
            return; // canceled by a progress handler
        }

        string error = ProcessUpload(entry.File.Id);
        if (!ReferenceEquals(_active, entry) || entry.Status != EntryStatus.Uploading)
        {
            return;
        }

        entry.Status = error is not null ? EntryStatus.Failed : EntryStatus.Completed;
        entry.Error = error;
        _active = null;
        UpdateView();
        SendNext();
    }

    private void RemoveEntry(Entry entry)
    {
        if (ReferenceEquals(_active, entry))
        {
            ClientCancelUpload();
        }

        _entries.Remove(entry);
        UpdateView();
        ProcessFileRemoved(entry.File.Id);
    }

    private void ActivateFile(Entry entry)
    {
        if (!Enabled || !ShowFileList || !_entries.Contains(entry) || entry.Status is EntryStatus.Validating or EntryStatus.Invalid)
        {
            return;
        }

        ProcessFileClick(entry.File.Id);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drag and drop
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnDragEnter(DragEventArgs drgevent)
    {
        base.OnDragEnter(drgevent);
        if (Enabled && drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            drgevent.Effect = DragDropEffects.Copy;
            _dragOver = true;
            Invalidate();
        }
    }

    protected override void OnDragOver(DragEventArgs drgevent)
    {
        base.OnDragOver(drgevent);
        if (Enabled && drgevent.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            drgevent.Effect = DragDropEffects.Copy;
        }
    }

    protected override void OnDragLeave(EventArgs e)
    {
        base.OnDragLeave(e);
        _dragOver = false;
        Invalidate();
    }

    protected override void OnDragDrop(DragEventArgs drgevent)
    {
        base.OnDragDrop(drgevent);
        _dragOver = false;
        Invalidate();
        if (Enabled && drgevent.Data?.GetData(DataFormats.FileDrop) is string[] files)
        {
            AddFiles(files);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Colors (DropZone.mixin.theme)
    // ---------------------------------------------------------------------------------------------------------

    private static Color PrimaryColor => WorkflowDraw.C("DropZone.Primary", "#4F46E5", "#8B8EF9");

    private static Color SoftColor => WorkflowDraw.C("DropZone.Soft", "#F0F3FF", WorkflowDraw.Mix(ModernTheme.System(KnownColor.Window), Color.FromArgb(0x63, 0x66, 0xF1), 0.12f));

    private static Color HoverColor => WorkflowDraw.C("DropZone.Hover", "#E5EAFF", WorkflowDraw.Mix(ModernTheme.System(KnownColor.Window), Color.FromArgb(0x63, 0x66, 0xF1), 0.22f));

    private static Color BorderColor => WorkflowDraw.C("DropZone.Border", "#BDC7FA", "#4B4F9A");

    private static Color TextColor => WorkflowDraw.C("DropZone.Text", "#14213A", "#E5E9F2");

    private static Color MutedColor => WorkflowDraw.C("DropZone.Muted", "#8390A8", "#8D99B3");

    private static Color DangerColor => WorkflowDraw.C("DropZone.Danger", "#EF3340", "#F87171");

    private static Color TrackColor => WorkflowDraw.C("DropZone.Track", "#E5E8EF", "#3B4256");

    private static Color RowColor => WorkflowDraw.Surface("DropZone.Row");

    // ---------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The Wisej "Update()" (send the options to the browser): lay out and repaint.</summary>
    private void UpdateView()
    {
        _layoutValid = false;
        Invalidate();
    }

    private void EnsureLayout()
    {
        if (_layoutValid || _inLayout)
        {
            return;
        }

        _inLayout = true;
        try
        {
            int height = LayoutZone(ClientSize.Width);
            if (_scrollBar.SetContentHeight(height))
            {
                height = LayoutZone(ClientSize.Width);
                _scrollBar.SetContentHeight(height);
            }

            _parts.ScrollOffset = _scrollBar.Value;
            _layoutValid = true;
        }
        finally
        {
            _inLayout = false;
        }
    }

    private string StatusText(EntryStatus status) => status switch
    {
        EntryStatus.Validating => ControlText.Get("DropZoneDefaultValidatingText", ValidatingText),
        EntryStatus.Queued => ControlText.Get("DropZoneDefaultQueuedText", QueuedText),
        EntryStatus.Uploading => ControlText.Get("DropZoneDefaultUploadingText", UploadingText),
        EntryStatus.Completed => ControlText.Get("DropZoneDefaultCompletedText", CompletedText),
        EntryStatus.Canceled => ControlText.Get("DropZoneDefaultCanceledText", CanceledText),
        _ => "",
    };

    private static string FormatFileSize(long size)
    {
        if (size < 1024)
        {
            return size.ToString(CultureInfo.CurrentCulture) + " B";
        }

        if (size < 1024 * 1024)
        {
            return (size / 1024.0).ToString("0.0", CultureInfo.CurrentCulture) + " KB";
        }

        return size < 1024L * 1024 * 1024
            ? (size / (1024.0 * 1024)).ToString("0.0", CultureInfo.CurrentCulture) + " MB"
            : (size / (1024.0 * 1024 * 1024)).ToString("0.0", CultureInfo.CurrentCulture) + " GB";
    }

    private string MessageText(Entry entry)
    {
        bool failed = entry.Status is EntryStatus.Invalid or EntryStatus.Failed or EntryStatus.Canceled;
        string status = StatusText(entry.Status);
        return entry.Status == EntryStatus.Canceled ? status
            : failed ? entry.Error ?? ""
            : string.Join(" · ", new[] { FormatFileSize(entry.File.Size), status }.Where(s => s.Length > 0));
    }

    private int LayoutZone(int width)
    {
        _parts.Clear();
        Font font = Font;
        string hintText = ControlText.Get("DropZoneDefaultHintText", HintText);
        Size label = WorkflowDraw.Measure(hintText, font);
        int surfaceHeight = Compact ? 64 : 126;
        _surface = new Rectangle(4, 4, Math.Max(0, width - 8), surfaceHeight);
        Rectangle inner = Rectangle.Inflate(_surface, -13, -13);
        bool hasHint = SubHintText.Length > 0;
        if (Compact)
        {
            int browseWidth = 18 + 6 + label.Width + 24;
            int hintWidth = hasHint ? Math.Min(Math.Max(0, inner.Width - browseWidth - 12), WorkflowDraw.Measure(SubHintText, font).Width + 1) : 0;
            int total = browseWidth + (hasHint ? 12 + hintWidth : 0);
            int x = inner.X + Math.Max(0, (inner.Width - total) / 2);
            int h = Math.Max(18, label.Height) + 10;
            _browse = new Rectangle(x, inner.Y + (inner.Height - h) / 2, browseWidth, h);
            _browseIcon = new Rectangle(_browse.X + 12, _browse.Y + (h - 18) / 2, 18, 18);
            _browseText = new Rectangle(_browseIcon.Right + 6, _browse.Y, label.Width + 2, h);
            _hint = hasHint ? new Rectangle(_browse.Right + 12, inner.Y, hintWidth, inner.Height) : Rectangle.Empty;
        }
        else
        {
            int hintHeight = hasHint ? WorkflowDraw.Measure(SubHintText, font, inner.Width).Height : 0;
            int browseHeight = 5 + 18 + 4 + label.Height + 5;
            int total = browseHeight + (hasHint ? 5 + hintHeight : 0);
            int y = inner.Y + Math.Max(0, (inner.Height - total) / 2);
            int browseWidth = Math.Min(inner.Width, label.Width + 24);
            _browse = new Rectangle(inner.X + (inner.Width - browseWidth) / 2, y, browseWidth, browseHeight);
            _browseIcon = new Rectangle(_browse.X + (_browse.Width - 18) / 2, _browse.Y + 5, 18, 18);
            _browseText = new Rectangle(_browse.X, _browseIcon.Bottom + 4, _browse.Width, label.Height);
            _hint = hasHint ? new Rectangle(inner.X, _browse.Bottom + 5, inner.Width, hintHeight) : Rectangle.Empty;
        }

        _parts.Add(s_browseKey, _browse, RequestBrowse, radius: 6);
        int bottom = _surface.Bottom + 4;
        if (ShowFileList && _entries.Count > 0)
        {
            int y = _surface.Bottom + 10 + 4;
            Rectangle list = new(_surface.X + 4, y, Math.Max(0, _surface.Width - 8), 0);
            foreach (Entry entry in _entries)
            {
                string message = MessageText(entry);
                Rectangle row = new(list.X, y, list.Width, 0);
                Rectangle content = Rectangle.Inflate(new Rectangle(row.X, row.Y, row.Width, 1000), -11, -11);
                int detailsX = content.X + 36 + 10;
                int detailsWidth = Math.Max(1, content.Right - 28 - 10 - detailsX);
                int nameHeight = font.Height;
                int messageHeight = WorkflowDraw.Measure(message, font, detailsWidth).Height;
                bool progress = entry.Status is EntryStatus.Uploading or EntryStatus.Completed;
                int detailsHeight = nameHeight + 4 + messageHeight + (progress ? 4 + 4 : 0);
                int contentHeight = Math.Max(Math.Max(detailsHeight, 36), 28);
                int rowHeight = Math.Max(50, contentHeight + 22);
                row.Height = rowHeight;
                int top = row.Y + (rowHeight - contentHeight) / 2;
                entry.Row = row;
                entry.Action = new Rectangle(content.X - 2, top - 2, content.Width - 28 - 10 + 4, contentHeight + 4);
                entry.Type = new Rectangle(content.X, top + (contentHeight - 36) / 2, 36, 36);
                int dy = top + (contentHeight - detailsHeight) / 2;
                entry.Name = new Rectangle(detailsX, dy, detailsWidth, nameHeight);
                entry.Message = new Rectangle(detailsX, entry.Name.Bottom + 4, detailsWidth, messageHeight);
                entry.Progress = progress ? new Rectangle(detailsX, entry.Message.Bottom + 4, detailsWidth, 4) : Rectangle.Empty;
                entry.Remove = new Rectangle(content.Right - 28, row.Y + (rowHeight - 28) / 2, 28, 28);
                bool clickable = entry.Status is not (EntryStatus.Validating or EntryStatus.Invalid);
                Entry target = entry;
                _parts.Add(new PartKey("file", entry), entry.Action, () => ActivateFile(target), enabled: clickable, radius: 4);
                _parts.Add(new PartKey("remove", entry), entry.Remove, () => RemoveEntry(target),
                    toolTip: string.Format(CultureInfo.CurrentCulture, ControlText.Get("DropZoneDefaultRemoveFileText", RemoveFileText), entry.File.Name), radius: 14);
                y = row.Bottom + 8;
            }

            bottom = y - 8 + 4;
        }

        _parts.Validate();
        return bottom;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        EnsureLayout();
        Graphics g = e.Graphics;
        WorkflowDraw.Prepare(g);
        Drawing.Drawing2D.GraphicsState saved = g.Save();
        g.TranslateTransform(0, -_scrollBar.Value);
        bool enabled = Enabled;
        Font font = Font;
        bool hot = _dragOver || _parts.IsHot(s_browseKey);
        WorkflowDraw.Fill(g, WorkflowDraw.Fade(hot ? HoverColor : SoftColor, enabled), _surface, 10);
        WorkflowDraw.Stroke(g, WorkflowDraw.Fade(_dragOver ? PrimaryColor : BorderColor, enabled), _surface, 10, 1, dashed: true);

        Color primary = WorkflowDraw.Fade(PrimaryColor, enabled);
        if (_parts.IsPressed(s_browseKey))
        {
            WorkflowDraw.Fill(g, WorkflowDraw.Alpha(PrimaryColor, 0.1f), _browse, 6);
        }

        WorkflowDraw.Upload(g, primary, _browseIcon, 1.6f);
        WorkflowDraw.Text(g, ControlText.Get("DropZoneDefaultHintText", HintText), font, _browseText, primary,
            WorkflowDraw.SingleLine | (Compact ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
        if (_parts.IsFocused(s_browseKey) && ShowFocusCues)
        {
            WorkflowDraw.Stroke(g, PrimaryColor, _browse, 6, 1);
        }

        WorkflowDraw.Text(g, SubHintText, font, _hint, WorkflowDraw.Fade(MutedColor, enabled),
            Compact ? WorkflowDraw.SingleLine : WorkflowDraw.Wrap | TextFormatFlags.HorizontalCenter);

        if (ShowFileList)
        {
            foreach (Entry entry in _entries)
            {
                PaintEntry(g, entry, font, enabled);
            }
        }

        g.Restore(saved);
    }

    private void PaintEntry(Graphics g, Entry entry, Font font, bool enabled)
    {
        PartKey fileKey = new("file", entry);
        PartKey removeKey = new("remove", entry);
        Color back = RowColor;
        if (_parts.IsHot(fileKey))
        {
            back = WorkflowDraw.Mix(back, PrimaryColor, _parts.IsPressed(fileKey) ? 0.08f : 0.04f);
        }

        WorkflowDraw.Fill(g, WorkflowDraw.Fade(back, enabled), entry.Row, 10);
        WorkflowDraw.Stroke(g, WorkflowDraw.Fade(TrackColor, enabled), entry.Row, 10, 1);
        if (_parts.IsFocused(fileKey) && ShowFocusCues)
        {
            WorkflowDraw.Stroke(g, PrimaryColor, entry.Action, 4, 1);
        }

        string extension = Path.GetExtension(entry.File.Name).TrimStart('.');
        extension = (extension.Length > 5 ? extension[..5] : extension).ToUpperInvariant();
        WorkflowDraw.Fill(g, WorkflowDraw.Fade(SoftColor, enabled), entry.Type, 8);
        WorkflowDraw.Text(g, extension, WorkflowDraw.Font(10, FontStyle.Bold), entry.Type, WorkflowDraw.Fade(PrimaryColor, enabled),
            WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
        WorkflowDraw.Text(g, entry.File.Name, font, entry.Name, WorkflowDraw.Fade(TextColor, enabled), WorkflowDraw.SingleLine);
        bool failed = entry.Status is EntryStatus.Invalid or EntryStatus.Failed or EntryStatus.Canceled;
        WorkflowDraw.Text(g, MessageText(entry), font, entry.Message, WorkflowDraw.Fade(failed ? DangerColor : MutedColor, enabled), WorkflowDraw.Wrap);
        if (!entry.Progress.IsEmpty)
        {
            WorkflowDraw.Fill(g, WorkflowDraw.Fade(TrackColor, enabled), entry.Progress, 2);
            float fraction = entry.File.Size > 0 ? (float)entry.Loaded / entry.File.Size : 0;
            RectangleF done = new(entry.Progress.X, entry.Progress.Y, entry.Progress.Width * Math.Clamp(fraction, 0, 1), entry.Progress.Height);
            WorkflowDraw.Fill(g, WorkflowDraw.Fade(PrimaryColor, enabled), done, 2);
        }

        if (_parts.IsHot(removeKey))
        {
            WorkflowDraw.Circle(g, WorkflowDraw.Alpha(MutedColor, _parts.IsPressed(removeKey) ? 0.3f : 0.16f), entry.Remove);
        }

        WorkflowDraw.Cross(g, WorkflowDraw.Fade(MutedColor, enabled), RectangleF.Inflate(entry.Remove, -6, -6), 1.5f);
        if (_parts.IsFocused(removeKey) && ShowFocusCues)
        {
            WorkflowDraw.Ring(g, PrimaryColor, entry.Remove, 1.5f);
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnResize(EventArgs e)
    {
        _layoutValid = false;
        base.OnResize(e);
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        UpdateView();
        base.OnFontChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        UpdateView();
        base.OnEnabledChanged(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        EnsureLayout();
        _parts.OnMouseMove(e);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _parts.OnMouseLeave();
        _scrollBar.OnMouseLeave();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        EnsureLayout();
        _parts.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && _parts.HitTest(e.Location) is { Focusable: true } && CanFocus)
        {
            Focus();
        }

        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _parts.OnMouseUp(e);
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!_scrollBar.OnMouseWheel(e))
        {
            base.OnMouseWheel(e);
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _scrollBar.OnCaptureLost();
        }

        base.OnMouseCaptureChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        EnsureLayout();
        _parts.OnEnter((ModifierKeys & Keys.Shift) != 0);
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override bool IsInputKey(Keys keyData)
        => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        EnsureLayout();
        if (_parts.OnKeyDown(e.KeyData))
        {
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Delete && _parts.FocusKey is PartKey { Entry: { } entry })
        {
            RemoveEntry(entry);
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & (Keys.KeyCode | Keys.Control | Keys.Alt)) == Keys.Tab && Focused)
        {
            EnsureLayout();
            if (_parts.ProcessTab((keyData & Keys.Shift) == 0))
            {
                return true;
            }
        }

        return base.ProcessDialogKey(keyData);
    }

    private Rectangle ToClient(Rectangle r)
    {
        if (!r.IsEmpty)
        {
            r.Y -= _scrollBar.Value;
        }

        return r;
    }

    /// <summary>The browse button in client coordinates (tests).</summary>
    internal Rectangle GetBrowseBounds()
    {
        EnsureLayout();
        return ToClient(_browse);
    }

    /// <summary>The file row action and remove button of the <paramref name="index"/>-th entry (tests).</summary>
    internal (Rectangle Action, Rectangle Remove) GetEntryBounds(int index)
    {
        EnsureLayout();
        return (ToClient(_entries[index].Action), ToClient(_entries[index].Remove));
    }

    /// <summary>The queue entries: name and status (tests).</summary>
    internal IReadOnlyList<(string Name, string Status)> Entries => _entries.Select(e => (e.File.Name, e.Status.ToString())).ToList();

    // ---------------------------------------------------------------------------------------------------------
    // Scroll bar (non-client area)
    // ---------------------------------------------------------------------------------------------------------

    internal override Padding NTNonClientPadding => _scrollBar?.Padding ?? Padding.Empty;

    internal override void NTPaintNonClient(Graphics g) => _scrollBar?.Paint(g);

    internal override void NTOnNonClientMouseMove(Point windowLocation) => _scrollBar.OnNonClientMouseMove(windowLocation);

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        if (!_scrollBar.OnNonClientMouseDown(windowLocation, button))
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
        }
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button) => _scrollBar.OnNonClientMouseUp(windowLocation, button);

    internal override bool NTHandlesMouseWheel => _scrollBar?.Visible ?? false;

    internal override bool? NTCanScrollFurther(bool vertical, bool forward) => _scrollBar?.CanScrollFurther(vertical, forward) ?? false;

    internal override NTScrollArea? NTScrollArea => _scrollBar?.ScrollArea;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars => _scrollBar?.DragBars ?? [];
}
