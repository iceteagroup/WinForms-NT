// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a drop zone and read from it (docs/MCP.md, "Actions", "Reading data").
// Files are dropped through the window's drop target, as a drag of files from another application arrives (DragEnter,
// DragDrop, then validation: FilesAdded or ValidationFailed, and the upload); the browse button gets a real click.
public partial class DropZone : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_dropZoneFile = NTAutomation.Parameter("file", typeof(object), "The file: its index in the list, or its name.");

    private static readonly NTAutomationActions s_dropZoneActions = new(
        NTAutomationActions.Action<DropZone>("drop_files", "Drops files on the zone, as a drag and drop of files from another application (validation and upload follow).",
            [NTAutomation.Parameter("files", typeof(object[]), "The paths of the files (they must exist).")], (z, a) => z.NTAutomationDrop(NTAutomation.List(a, "files"))),
        NTAutomationActions.Action<DropZone>("browse", "A real click on the browse button (raises Browse; without a handler, a file dialog opens).", [], (z, a) =>
        {
            z.NTAutomationEnabled();
            return NTAutomation.Click(z, Rectangle.Intersect(z.GetBrowseBounds(), z.ClientRectangle), twice: false);
        }),
        NTAutomationActions.Action<DropZone>("upload", "Starts (or resumes) the upload of the queued files.", [], (z, a) =>
        {
            z.NTAutomationEnabled();
            z.Upload();
            return z.NTAutomationFiles();
        }),
        NTAutomationActions.Action<DropZone>("cancel_upload", "Cancels the file being uploaded and pauses the queue.", [], (z, a) =>
        {
            z.CancelUpload();
            return z.NTAutomationFiles();
        }),
        NTAutomationActions.Action<DropZone>("remove_file", "Removes a file from the list (as its remove button; raises FileRemoved).", [s_dropZoneFile], (z, a) =>
        {
            z.NTAutomationEnabled();
            z.RemoveEntry(z.NTAutomationEntry(NTAutomation.Required(a, "file")));
            return z.NTAutomationFiles();
        }),
        NTAutomationActions.Action<DropZone>("click_file", "A real click on a file of the list (raises FileClick).", [s_dropZoneFile], (z, a) =>
        {
            z.NTAutomationEnabled();
            Entry entry = z.NTAutomationEntry(NTAutomation.Required(a, "file"));
            z.EnsureLayout();
            z._scrollBar.EnsureVisible(entry.Action);
            z.EnsureLayout();
            return NTAutomation.Click(z, Rectangle.Intersect(z.ToClient(entry.Action), z.ClientRectangle), twice: false);
        }),
        NTAutomationActions.Action<DropZone>("clear", "Cancels the upload and removes every file.", [], (z, a) =>
        {
            z.Clear();
            return z.NTAutomationFiles();
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_dropZoneActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_dropZoneActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>The files of the list: name, size (as shown; with the values, in bytes), status, message, path; what the zone accepts and its state in the details.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        List<object?[]> shown = [.. _entries.Select(e => new object?[] { e.File.Name, FormatFileSize(e.File.Size), e.Status.ToString(), MessageText(e), e.File.FullPath })];
        List<object?[]> values = [.. _entries.Select(e => new object?[] { e.File.Name, e.File.Size, e.Status.ToString(), MessageText(e), e.File.FullPath })];
        var details = new Dictionary<string, object?>
        {
            ["state"] = NTAutomationState,
            ["allowed_extensions"] = AllowedExtensions,
            ["max_file_size"] = MaxFileSize,
            ["max_files"] = MaxFiles,
            ["multiple"] = Multiple,
            ["upload_mode"] = UploadMode.ToString(),
            ["enabled"] = Enabled,
        };
        return NTAutomation.ValuesPage("drop_zone", ["Name", "Size", "Status", "Message", "Path"], shown, values, offset, limit, options, details);
    }

    private string NTAutomationState => !Enabled ? "disabled" : _dragOver ? "drag_over" : _active is not null ? "uploading" : _paused ? "paused"
        : _entries.Exists(e => e.Status == EntryStatus.Queued) ? "queued" : "idle";

    private void NTAutomationEnabled()
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the drop zone '{Name}' is disabled");
        }
    }

    private Entry NTAutomationEntry(object file)
        => _entries[NTAutomation.ItemIndex(_entries.Count, i => _entries[i].File.Name, file)];

    private Dictionary<string, object?> NTAutomationFiles() => new()
    {
        ["state"] = NTAutomationState,
        ["files"] = _entries.Select(e => new Dictionary<string, object?> { ["name"] = e.File.Name, ["status"] = e.Status.ToString(), ["message"] = MessageText(e) }).ToArray(),
    };

    private Dictionary<string, object?> NTAutomationDrop(List<object> files)
    {
        NTAutomationEnabled();
        string[] paths = [.. files.Select(f => Path.GetFullPath(Convert.ToString(f, CultureInfo.InvariantCulture) ?? ""))];
        if (paths.Length == 0)
        {
            throw new NTAutomationException("no file was given");
        }

        if (paths.FirstOrDefault(p => !File.Exists(p)) is { } missing)
        {
            throw new NTAutomationException($"the file '{missing}' does not exist");
        }

        // Over the middle of the zone, then dropped: the path of a drag from another application (NTDragDrop).
        NTAutomationInput.WindowPoint point = NTAutomationInput.At(this);
        PlatformDataContent data = new() { Files = paths };
        IPlatformDropTarget target = point.Window;
        const DragDropEffects Allowed = DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link;
        target.OnDragOver(point.Location, data, 0, Allowed);
        DragDropEffects effect = target.OnDragDrop(point.Location, data, 0, Allowed);
        if (effect == DragDropEffects.None)
        {
            throw new NTAutomationException($"the drop zone '{Name}' did not accept the files");
        }

        Dictionary<string, object?> result = NTAutomationFiles();
        result["effect"] = effect.ToString();
        return result;
    }
}
