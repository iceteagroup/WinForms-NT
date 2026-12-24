// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;

namespace System.Windows.Forms
{

    /// <summary>
    /// Provides a drag-and-drop or keyboard-accessible upload queue using Wisej upload transport.
    /// </summary>
    /// <remarks>
    /// Files are checked on selection and again against the actual HTTP upload. Extension checks are not content inspection.
    /// MaxFiles includes accepted queued and completed files until removed or cleared. Zero-byte files are rejected because
    /// the Wisej upload transport skips them. Files upload sequentially; cancel stops the current request and pauses the queue.
    /// Server request-body limits also apply. The application owns persistence and must consume received streams in UploadCompleted.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var zone = new DropZone {
    ///        AllowedExtensions = new[] { ".csv", ".xlsx" }, MaxFileSize = 25 * 1024 * 1024,
    ///        MaxFiles = 5, Multiple = true, UploadMode = DropZoneUploadMode.Manual
    ///    };
    ///    zone.UploadCompleted += (s, e) => Console.WriteLine(e.UploadedFile.ContentLength);
    ///    Controls.Add(zone);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true), DefaultEvent(nameof(UploadCompleted))]
    [Description("Drag-and-drop upload queue with validation and per-file progress.")]
    [Category("Modern")]
    public partial class DropZone : Control
    {
        private static readonly object s_fileClickEvent = new();
        private static readonly object s_filesAddedEvent = new();
        private static readonly object s_uploadProgressEvent = new();
        private static readonly object s_uploadCompletedEvent = new();
        private static readonly object s_uploadFailedEvent = new();
        private static readonly object s_fileRemovedEvent = new();
        private static readonly object s_validationFailedEvent = new();

        #region Events

        /// <summary>
        /// Occurs when the user clicks an accepted file or activates it with Enter or Space.
        /// </summary>
        /// <remarks>
        /// Available for accepted queued, uploading, completed, failed, and canceled files until removed or cleared.
        /// The remove button does not raise this event. File contains the server-approved identity, name, and size;
        /// UploadedFile is null. Persist file content during UploadCompleted and use File.Id to find that content later.
        /// No preview or download is opened automatically.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    zone.FileClick += (sender, e) => Console.WriteLine($"Selected {e.File.Name} ({e.File.Id})");
        /// ]]>
        /// </code>
        /// </example>
        [Category("Action"), Description("Occurs when the user clicks or activates an accepted file in the list.")]
        public event EventHandler<DropZoneFileEventArgs> FileClick
        {
            add => Events.AddHandler(s_fileClickEvent, value);
            remove => Events.RemoveHandler(s_fileClickEvent, value);
        }

        /// <summary>
        /// Raises FileClick.
        /// </summary>
        /// <param name="e">Metadata for the activated file.</param>
        protected virtual void OnFileClick(DropZoneFileEventArgs e) => ((EventHandler<DropZoneFileEventArgs>)Events[s_fileClickEvent])?.Invoke(this, e);


        /// <summary>
        /// Occurs once for each file accepted into the queue.
        /// </summary>
        [Category("Action"), Description("Raised for each accepted queue entry.")]
        public event EventHandler<DropZoneFileEventArgs> FilesAdded
        {
            add => Events.AddHandler(s_filesAddedEvent, value);
            remove => Events.RemoveHandler(s_filesAddedEvent, value);
        }

        /// <summary>
        /// Raises FilesAdded.
        /// </summary>
        /// <param name="e">File event data.</param>
        protected virtual void OnFilesAdded(DropZoneFileEventArgs e) => ((EventHandler<DropZoneFileEventArgs>)Events[s_filesAddedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when the browser reports progress for an accepted file.
        /// </summary>
        [Category("Action"), Description("Reports per-file uploaded bytes.")]
        public event EventHandler<DropZoneFileEventArgs> UploadProgress
        {
            add => Events.AddHandler(s_uploadProgressEvent, value);
            remove => Events.RemoveHandler(s_uploadProgressEvent, value);
        }

        /// <summary>
        /// Raises UploadProgress.
        /// </summary>
        /// <param name="e">File event data.</param>
        protected virtual void OnUploadProgress(DropZoneFileEventArgs e) => ((EventHandler<DropZoneFileEventArgs>)Events[s_uploadProgressEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs after server validation of the received file. Read its stream during this event.
        /// </summary>
        [Category("Action"), Description("Provides a validated uploaded file for synchronous consumption.")]
        public event EventHandler<DropZoneFileEventArgs> UploadCompleted
        {
            add => Events.AddHandler(s_uploadCompletedEvent, value);
            remove => Events.RemoveHandler(s_uploadCompletedEvent, value);
        }

        /// <summary>
        /// Raises UploadCompleted.
        /// </summary>
        /// <param name="e">File event data.</param>
        protected virtual void OnUploadCompleted(DropZoneFileEventArgs e) => ((EventHandler<DropZoneFileEventArgs>)Events[s_uploadCompletedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when an upload fails or is canceled.
        /// </summary>
        [Category("Action"), Description("Raised when an upload fails or is canceled.")]
        public event EventHandler<DropZoneFileEventArgs> UploadFailed
        {
            add => Events.AddHandler(s_uploadFailedEvent, value);
            remove => Events.RemoveHandler(s_uploadFailedEvent, value);
        }

        /// <summary>
        /// Raises UploadFailed.
        /// </summary>
        /// <param name="e">File event data.</param>
        protected virtual void OnUploadFailed(DropZoneFileEventArgs e) => ((EventHandler<DropZoneFileEventArgs>)Events[s_uploadFailedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when the user removes a file from the list.
        /// </summary>
        [Category("Action"), Description("Raised when the user removes an accepted entry.")]
        public event EventHandler<DropZoneFileEventArgs> FileRemoved
        {
            add => Events.AddHandler(s_fileRemovedEvent, value);
            remove => Events.RemoveHandler(s_fileRemovedEvent, value);
        }

        /// <summary>
        /// Raises FileRemoved.
        /// </summary>
        /// <param name="e">File event data.</param>
        protected virtual void OnFileRemoved(DropZoneFileEventArgs e) => ((EventHandler<DropZoneFileEventArgs>)Events[s_fileRemovedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs when file metadata or the received upload fails validation.
        /// </summary>
        [Category("Action"), Description("Raised when file metadata or received content violates upload rules.")]
        public event EventHandler<DropZoneFileEventArgs> ValidationFailed
        {
            add => Events.AddHandler(s_validationFailedEvent, value);
            remove => Events.RemoveHandler(s_validationFailedEvent, value);
        }

        /// <summary>
        /// Raises ValidationFailed.
        /// </summary>
        /// <param name="e">File event data.</param>
        protected virtual void OnValidationFailed(DropZoneFileEventArgs e) => ((EventHandler<DropZoneFileEventArgs>)Events[s_validationFailedEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets or sets accepted extensions, for example .csv. Matching is case insensitive; an empty array accepts all extensions.
        /// </summary>
        /// <remarks>
        /// Values are normalized to lower case with a leading dot. MIME patterns and paths are not supported.
        /// Both getters and setters copy the array. Changing a rule revalidates pending uploads when received.
        /// </remarks>
        [Category("Behavior"), Description("Accepted file extensions; empty accepts all.")]
        public string[] AllowedExtensions
        {
            get => (string[])extensions.Clone();
            set
            {
                var normalized = (value ?? Array.Empty<string>()).Select(NormalizeExtension).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (extensions.SequenceEqual(normalized)) return;
                extensions = normalized;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the maximum length of each file in bytes. Zero means unlimited.
        /// </summary>
        [DefaultValue(0L), Category("Behavior"), Description("Maximum bytes per file; zero means unlimited.")]
        public long MaxFileSize
        {
            get => maxFileSize;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                if (maxFileSize == value) return;
                maxFileSize = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the maximum accepted queue entries, including completed files. Zero means unlimited.
        /// </summary>
        [DefaultValue(0), Category("Behavior"), Description("Maximum accepted queue entries; zero means unlimited.")]
        public int MaxFiles
        {
            get => maxFiles;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
                if (maxFiles == value) return;
                maxFiles = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets whether more than one file can be accepted at a time.
        /// </summary>
        [DefaultValue(true), Category("Behavior"), Description("Allows multiple accepted files.")]
        public bool Multiple
        {
            get => multiple;
            set
            {

                if (multiple == value) return;
                multiple = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets automatic or explicitly triggered uploading.
        /// </summary>
        [DefaultValue(DropZoneUploadMode.Auto), Category("Behavior"), Description("Starts uploads automatically or with Upload().")]
        public DropZoneUploadMode UploadMode
        {
            get => uploadMode;
            set
            {
                if (!Enum.IsDefined(typeof(DropZoneUploadMode), value)) throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(DropZoneUploadMode));
                if (uploadMode == value) return;
                uploadMode = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets visibility of the retained file list.
        /// </summary>
        [DefaultValue(true), Category("Appearance"), Description("Shows the retained file list.")]
        public bool ShowFileList
        {
            get => showFileList;
            set
            {

                if (showFileList == value) return;
                showFileList = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the main plain-text upload prompt.
        /// </summary>
        /// <remarks>
        /// Null uses the built-in text for the current UI culture. An empty string suppresses the text.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides HintText. Null uses the built-in localized text; an empty string suppresses the text.")]
        [Design.DesignerActionList]
        public string HintText
        {
            get => hintText;
            set
            {
                if (hintText == value) return;
                hintText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the secondary plain-text hint about accepted files.
        /// </summary>
        [DefaultValue(""), Category("Appearance"), Description("Secondary plain-text upload hint.")]
        public string SubHintText
        {
            get => subHintText;
            set
            {
                value = value ?? string.Empty;
                if (subHintText == value) return;
                subHintText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets a compact single-row upload target.
        /// </summary>
        [DefaultValue(false), Category("Appearance"), Description("Uses a compact single-row upload target.")]
        public bool Compact
        {
            get => compact;
            set
            {

                if (compact == value) return;
                compact = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets the default surface size.
        /// </summary>
        protected override Size DefaultSize => new Size(520, 260);

        /// <summary>
        /// Gets or sets the validation message for an invalid file name.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    var control = new DropZone();
        ///    control.InvalidFileNameText = "Choose a file with a valid name.";
        ///    control.InvalidFileNameText = null; // Restore the built-in localized text.
        /// ]]>
        /// </code>
        /// </example>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides InvalidFileNameText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string InvalidFileNameText
        {
            get => invalidFileNameText;
            set
            {
                if (invalidFileNameText == value) return;
                invalidFileNameText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the validation message for an empty file.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides EmptyFileText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string EmptyFileText
        {
            get => emptyFileText;
            set
            {
                if (emptyFileText == value) return;
                emptyFileText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the validation message for a file exceeding MaxFileSize.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides FileTooLargeText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string FileTooLargeText
        {
            get => fileTooLargeText;
            set
            {
                if (fileTooLargeText == value) return;
                fileTooLargeText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the validation message for a disallowed file extension.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides FileTypeNotAllowedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string FileTypeNotAllowedText
        {
            get => fileTypeNotAllowedText;
            set
            {
                if (fileTypeNotAllowedText == value) return;
                fileTypeNotAllowedText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the validation message for exceeding the permitted file count.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides MaxFilesReachedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string MaxFilesReachedText
        {
            get => maxFilesReachedText;
            set
            {
                if (maxFilesReachedText == value) return;
                maxFilesReachedText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the generic upload failure message.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides UploadFailedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string UploadFailedText
        {
            get => uploadFailedText;
            set
            {
                if (uploadFailedText == value) return;
                uploadFailedText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the message for an upload whose approval is no longer valid.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides FileNotApprovedText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string FileNotApprovedText
        {
            get => fileNotApprovedText;
            set
            {
                if (fileNotApprovedText == value) return;
                fileNotApprovedText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the validation message when an upload request does not contain exactly one file.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides SingleFileRequiredText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string SingleFileRequiredText
        {
            get => singleFileRequiredText;
            set
            {
                if (singleFileRequiredText == value) return;
                singleFileRequiredText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the validation message when received file metadata differs from the approved file.
        /// </summary>
        /// <remarks>
        /// The default is null, which uses the built-in text for the current UI culture.
        /// An empty string suppresses the text without disabling the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides FileMetadataMismatchText. Null uses the built-in localized text; an empty string suppresses the text.")]
        public string FileMetadataMismatchText
        {
            get => fileMetadataMismatchText;
            set
            {
                if (fileMetadataMismatchText == value) return;
                fileMetadataMismatchText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Validating" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Validating”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string ValidatingText
        {
            get => validatingText;
            set
            {
                if (validatingText == value) return;
                validatingText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Queued" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Queued”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string QueuedText
        {
            get => queuedText;
            set
            {
                if (queuedText == value) return;
                queuedText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Uploading" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Uploading”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string UploadingText
        {
            get => uploadingText;
            set
            {
                if (uploadingText == value) return;
                uploadingText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Completed" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Completed”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string CompletedText
        {
            get => completedText;
            set
            {
                if (completedText == value) return;
                completedText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Canceled" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Canceled”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string CanceledText
        {
            get => canceledText;
            set
            {
                if (canceledText == value) return;
                canceledText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Remove {0}" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// {0} is the file name. Literal braces can be written as <c>{{</c> and <c>}}</c>.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Remove {0}”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string RemoveFileText
        {
            get => removeFileText;
            set
            {
                if (removeFileText == value) return;
                removeFileText = value;
                UpdateView();
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Uploads all accepted pending files. This does not open a file dialog.
        /// </summary>
        public void Upload() => ClientUpload();

        /// <summary>
        /// Aborts the current file and pauses remaining files. Upload resumes remaining pending files.
        /// </summary>
        public void CancelUpload() => ClientCancelUpload();

        /// <summary>
        /// Aborts any active upload and removes all entries. Application-saved files are not deleted.
        /// </summary>
        public void Clear() { accepted.Clear(); completed.Clear(); ClientClear(); }

        #endregion

        #region Implementation

        private string validatingText;
        private string queuedText;
        private string uploadingText;
        private string completedText;
        private string canceledText;
        private string removeFileText;

        private string invalidFileNameText;
        private string emptyFileText;
        private string fileTooLargeText;
        private string fileTypeNotAllowedText;
        private string maxFilesReachedText;
        private string uploadFailedText;
        private string fileNotApprovedText;
        private string singleFileRequiredText;
        private string fileMetadataMismatchText;

        private string[] extensions = Array.Empty<string>();
        private readonly Dictionary<string, DropZoneFile> accepted = new Dictionary<string, DropZoneFile>();
        private readonly HashSet<string> completed = new HashSet<string>();
        private long maxFileSize = 0;
        private int maxFiles = 0;
        private bool multiple = true;
        private DropZoneUploadMode uploadMode = DropZoneUploadMode.Auto;
        private bool showFileList = true;
        private string hintText = null;
        private string subHintText = "";
        private bool compact = false;

        private bool ShouldSerializeAllowedExtensions() => extensions.Length != 0;
        private void ResetAllowedExtensions() => AllowedExtensions = Array.Empty<string>();
        private static string NormalizeExtension(string value)
        {
            value = (value ?? "").Trim().ToLowerInvariant();
            if (!value.StartsWith(".", StringComparison.Ordinal)) value = "." + value;
            if (value.Length < 2 || value.Skip(1).Any(c => !(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')))
                throw new ArgumentException("Specify file extensions such as .csv.", nameof(value));
            return value;
        }
        private string ValidateFile(string name, long size)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[] {'/', '\\', '\0'}) >= 0) return ControlText.Get("DropZoneDefaultInvalidFileNameText", InvalidFileNameText);
            if (size <= 0) return ControlText.Get("DropZoneDefaultEmptyFileText", EmptyFileText);
            if (MaxFileSize > 0 && size > MaxFileSize) return ControlText.Get("DropZoneDefaultFileTooLargeText", FileTooLargeText);
            if (extensions.Length != 0 && !extensions.Any(x => name.EndsWith(x, StringComparison.OrdinalIgnoreCase))) return ControlText.Get("DropZoneDefaultFileTypeNotAllowedText", FileTypeNotAllowedText);
            return null;
        }
        // The web widget's "filesAdded" event: validates the dropped or browsed files (metadata only).
        // Returns the error of each file (null when accepted), like the "approveFiles" reply.
        private List<(DropZoneFile File, string Error)> ProcessFilesAdded(IEnumerable<DropZoneFile> files)
        {
            var replies = new List<(DropZoneFile, string)>();
            if (!Enabled || !Visible) return replies;
            int count = 0;
            foreach (var file in files)
            {
                if (++count > 1000) break;
                if (accepted.ContainsKey(file.Id)) continue;
                string error = ValidateFile(file.Name, file.Size);
                if (error == null && ((!Multiple && accepted.Count >= 1) || (MaxFiles > 0 && accepted.Count >= MaxFiles))) error = ControlText.Get("DropZoneDefaultMaxFilesReachedText", MaxFilesReachedText);
                if (error == null) { accepted.Add(file.Id, file); OnFilesAdded(new DropZoneFileEventArgs(file)); }
                else OnValidationFailed(new DropZoneFileEventArgs(file, error));
                replies.Add((file, error));
            }
            return replies;
        }
        private void ProcessFileClick(string id)
        {
            if (!Enabled || !Visible || !ShowFileList) return;
            if (id != null && accepted.TryGetValue(id, out var file))
                OnFileClick(new DropZoneFileEventArgs(file));
        }
        private void ProcessFileRemoved(string id)
        {
            if (id != null && accepted.TryGetValue(id, out var file))
            {
                accepted.Remove(id); completed.Remove(id);
                OnFileRemoved(new DropZoneFileEventArgs(file));
            }
        }
        private void ProcessUploadProgress(string id, long loaded)
        {
            if (id != null && accepted.TryGetValue(id, out var file) && !completed.Contains(id))
                OnUploadProgress(new DropZoneFileEventArgs(file, loaded: ModernCompatibilityExtensions.Clamp(loaded, 0, file.Size)));
        }
        private void ProcessUploadFailed(string id, string message)
        {
            if (id != null && accepted.TryGetValue(id, out var file) && completed.Add(id))
                OnUploadFailed(new DropZoneFileEventArgs(file, message ?? ControlText.Get("DropZoneDefaultUploadFailedText", UploadFailedText)));
        }

        // The upload request (IWisejHandler.ProcessRequest in Wisej): here the "upload" reads the local file.
        // Returns the error sent back to the file row ("completeFile"), or null.
        private string ProcessUpload(string id)
        {
            if (id == null || !accepted.TryGetValue(id, out var file) || completed.Contains(id) || !Enabled || !Visible)
                return ControlText.Get("DropZoneDefaultFileNotApprovedText", FileNotApprovedText);
            try
            {
                var info = new FileInfo(file.FullPath);
                string error = !info.Exists ? ControlText.Get("DropZoneDefaultUploadFailedText", UploadFailedText) : ValidateFile(info.Name, info.Length);
                if (error == null && (info.Name != file.Name || info.Length != file.Size)) error = ControlText.Get("DropZoneDefaultFileMetadataMismatchText", FileMetadataMismatchText);
                completed.Add(id);
                if (error != null)
                {
                    OnValidationFailed(new DropZoneFileEventArgs(file, error));
                    OnUploadFailed(new DropZoneFileEventArgs(file, error));
                }
                else
                {
                    var posted = new HttpPostedFile(file.FullPath, file.Name, file.Size);
                    try { OnUploadCompleted(new DropZoneFileEventArgs(file, loaded: file.Size, uploaded: posted)); }
                    finally { posted.Close(); }
                }
                return error;
            }
            catch (OperationCanceledException) { completed.Add(id); return null; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                completed.Add(id);
                OnUploadFailed(new DropZoneFileEventArgs(file, ex.Message));
                return ControlText.Get("DropZoneDefaultUploadFailedText", UploadFailedText);
            }
        }

        #endregion



    }
}
