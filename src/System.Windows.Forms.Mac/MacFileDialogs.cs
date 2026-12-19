// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Devices;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The system's Open, Save and folder dialogs on macOS for <see cref="NativeUI.Dialogs"/>: <c>NSOpenPanel</c> and
///  <c>NSSavePanel</c>, shown with <c>beginWithCompletionHandler:</c> (a panel of its own rather than a sheet: the
///  windows of WinForms-NT are borderless). The call returns at once; the modal loop of <see cref="CommonDialog"/> keeps
///  AppKit's events and the application running until the completion handler runs. Ported from WPF-NT's
///  <c>MacDialogs</c>.
/// </summary>
internal static unsafe class MacFileDialogs
{
    private const nint ModalResponseOK = 1;

    private static BlockFactory? s_blocks;

    /// <summary>Shows the panel; completes on the UI thread with the names (none: cancelled).</summary>
    public static Task<PlatformSystemFileResult?> Show(PlatformSystemFileRequest request)
    {
        using AutoreleasePool pool = new();
        bool save = request.Kind == PlatformSystemDialogKind.Save;
        nint panel = ObjC.Retain(ObjC.Send(ObjC.Class(save ? "NSSavePanel" : "NSOpenPanel"), save ? "savePanel" : "openPanel"));
        if (!string.IsNullOrEmpty(request.Title))
        {
            ObjC.Send(panel, "setTitle:", ObjC.NSString(request.Title));
            ObjC.Send(panel, "setMessage:", ObjC.NSString(request.Title));
        }

        ObjC.SendBool(panel, "setShowsHiddenFiles:", request.ShowHidden);
        ObjC.SendBool(panel, "setCanCreateDirectories:", true);
        if (!save)
        {
            bool folder = request.Kind == PlatformSystemDialogKind.Folder;
            ObjC.SendBool(panel, "setCanChooseFiles:", !folder);
            ObjC.SendBool(panel, "setCanChooseDirectories:", folder);
            ObjC.SendBool(panel, "setAllowsMultipleSelection:", request.Multiselect);
            ObjC.SendBool(panel, "setResolvesAliases:", true);
        }
        else
        {
            ObjC.SendBool(panel, "setExtensionHidden:", false);
            if (request.ProposedName is { Length: > 0 } name)
            {
                ObjC.Send(panel, "setNameFieldStringValue:", ObjC.NSString(name));
            }
        }

        // The selected filter: its extensions (the panels of macOS have no file type list of their own).
        if (Extensions(request) is { Count: > 0 } extensions)
        {
            nint types = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
            foreach (string extension in extensions)
            {
                ObjC.Send(types, "addObject:", ObjC.NSString(extension));
            }

            ObjC.Send(panel, "setAllowedFileTypes:", types);
            ObjC.SendBool(panel, "setAllowsOtherFileTypes:", save);
        }

        string start = request.StartDirectory;
        if (start.Length > 0 && Directory.Exists(start))
        {
            nint path = ObjC.NSString(Path.GetFullPath(start));
            nint url = ((delegate* unmanaged<nint, nint, nint, byte, nint>)ObjC.MsgSend)(ObjC.Class("NSURL"), ObjC.Sel("fileURLWithPath:isDirectory:"), path, 1);
            ObjC.Send(panel, "setDirectoryURL:", url);
        }

        TaskCompletionSource<PlatformSystemFileResult?> completion = new();
        s_blocks ??= new BlockFactory((nint)(delegate* unmanaged<nint, nint, void>)&OnCompleted, "v@?q");
        nint block = s_blocks.Create(new Pending(panel, request, completion));
        ObjC.Send(panel, "beginWithCompletionHandler:", block);
        return NTDeviceTasks.OnUIThread(completion.Task, null);
    }

    /// <summary>The extensions of the selected filter, without the dot; none when it matches every file.</summary>
    internal static List<string> Extensions(PlatformSystemFileRequest request)
    {
        List<string> extensions = [];
        IReadOnlyList<(string Name, string[] Patterns)> filters = request.Filters;
        if (filters.Count == 0)
        {
            return extensions;
        }

        foreach (string pattern in filters[Math.Clamp(request.FilterIndex, 1, filters.Count) - 1].Patterns)
        {
            string extension = Path.GetExtension(pattern).TrimStart('.');
            if (pattern is "*" or "*.*" || extension.Length == 0 || extension.Contains('*'))
            {
                return [];
            }

            extensions.Add(extension);
        }

        return extensions;
    }

    private sealed record Pending(nint Panel, PlatformSystemFileRequest Request, TaskCompletionSource<PlatformSystemFileResult?> Completion);

    [Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnCompleted(nint block, nint response)
    {
        if (BlockFactory.Take(block) is not Pending pending)
        {
            return;
        }

        try
        {
            List<string> paths = [];
            if (response == ModalResponseOK)
            {
                if (pending.Request.Kind == PlatformSystemDialogKind.Save)
                {
                    AddPath(paths, ObjC.Send(pending.Panel, "URL"));
                }
                else
                {
                    nint urls = ObjC.Send(pending.Panel, "URLs");
                    nint count = ObjC.Send(urls, "count");
                    for (nint i = 0; i < count; i++)
                    {
                        AddPath(paths, ObjC.Send(urls, "objectAtIndex:", i));
                    }
                }
            }

            pending.Completion.TrySetResult(new PlatformSystemFileResult([.. paths], pending.Request.FilterIndex));
        }
        catch (Exception ex)
        {
            pending.Completion.TrySetException(ex);
        }
        finally
        {
            ObjC.Release(pending.Panel);
        }
    }

    private static void AddPath(List<string> paths, nint url)
    {
        if (url != 0 && ObjC.ToManagedString(ObjC.Send(url, "path")) is { Length: > 0 } path)
        {
            paths.Add(path);
        }
    }
}
