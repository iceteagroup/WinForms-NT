// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Win32.Interop;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The dialogs of Windows for <see cref="NativeUI.Dialogs"/>: the Open and Save dialogs (comdlg32's GetOpenFileName
///  and GetSaveFileName, without a hook or a template: the Explorer dialog of the system), which validate the names and
///  ask the overwrite and create questions themselves (the OFN_ flags of the dialog), and the folder picker (the shell's
///  <c>IFileOpenDialog</c> with <c>FOS_PICKFOLDERS</c>, called through its vtable).
/// </summary>
internal static unsafe class Win32FileDialogs
{
    private const uint OFN_EXPLORER = 0x00080000;
    private const uint OFN_ENABLEHOOK = 0x00000020;
    private const uint OFN_ENABLETEMPLATE = 0x00000040;
    private const uint OFN_ENABLETEMPLATEHANDLE = 0x00000080;
    private const uint OFN_ALLOWMULTISELECT = 0x00000200;

    private const int ErrorCancelled = unchecked((int)0x800704C7); // HRESULT_FROM_WIN32(ERROR_CANCELLED)
    private const uint SigdnFileSysPath = 0x80058000;

    private static readonly Guid s_clsidFileOpenDialog = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    private static readonly Guid s_iidFileOpenDialog = new("D57C7288-D4AD-4768-BE02-9D969532D960");
    private static readonly Guid s_iidShellItem = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    // Room for the chosen names: a multiple selection of many files.
    private const int BufferChars = 65536;

    /// <summary>Shows the Open or Save dialog owned by <paramref name="owner"/>; null when Windows could not show it.</summary>
    public static PlatformSystemFileResult? Show(nint owner, PlatformSystemFileRequest request)
    {
        bool save = request.Kind == PlatformSystemDialogKind.Save;

        // A WinForms filter ("Images|*.png;*.jpg|All Files|*.*"): the pairs separated by nulls, ended by two.
        string filter = string.IsNullOrEmpty(request.Filter) ? "\0\0" : request.Filter.Replace('|', '\0') + "\0\0";
        char[] file = new char[BufferChars];
        if (!save || request.FileName is not { Length: > 0 } name || name.Length >= BufferChars - 1)
        {
            name = string.Empty;
        }

        name.CopyTo(0, file, 0, name.Length);
        uint flags = ((uint)request.Flags | OFN_EXPLORER) & ~(OFN_ENABLEHOOK | OFN_ENABLETEMPLATE | OFN_ENABLETEMPLATEHANDLE);
        if (save)
        {
            flags &= ~OFN_ALLOWMULTISELECT;
        }

        fixed (char* filterText = filter)
        fixed (char* fileText = file)
        fixed (char* folder = request.InitialDirectory)
        fixed (char* title = request.Title)
        fixed (char* extension = request.DefaultExtension)
        {
            OPENFILENAMEW ofn = new()
            {
                lStructSize = (uint)sizeof(OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = filterText,
                nFilterIndex = (uint)Math.Max(1, request.FilterIndex),
                lpstrFile = fileText,
                nMaxFile = BufferChars,
                lpstrInitialDir = string.IsNullOrEmpty(request.InitialDirectory) ? null : folder,
                lpstrTitle = string.IsNullOrEmpty(request.Title) ? null : title,
                lpstrDefExt = string.IsNullOrEmpty(request.DefaultExtension) ? null : extension,
                Flags = flags,
            };

            int ok = save ? Comdlg32.GetSaveFileName(&ofn) : Comdlg32.GetOpenFileName(&ofn);
            if (ok == 0)
            {
                // 0: cancelled; anything else: the dialog failed, and the managed one is shown.
                return Comdlg32.CommDlgExtendedError() == 0 ? new PlatformSystemFileResult([], request.FilterIndex) : null;
            }

            return new PlatformSystemFileResult(Names(file), (int)ofn.nFilterIndex);
        }
    }

    /// <summary>
    ///  The names in the buffer: one full path, or (several files) the folder and then the file names, each ended by a
    ///  null character, the list by two.
    /// </summary>
    internal static string[] Names(ReadOnlySpan<char> buffer)
    {
        List<string> parts = [];
        int start = 0;
        for (int i = 0; i < buffer.Length; i++)
        {
            if (buffer[i] != '\0')
            {
                continue;
            }

            if (i == start)
            {
                break;
            }

            parts.Add(new string(buffer[start..i]));
            start = i + 1;
        }

        return parts.Count switch
        {
            0 => [],
            1 => [parts[0]],
            _ => [.. parts.Skip(1).Select(file => Path.Combine(parts[0], file))],
        };
    }

    /// <summary>
    ///  The dialog's options (<c>FILEOPENDIALOGOPTIONS</c>) of a folder picker: folders of the file system that exist,
    ///  several with <see cref="PlatformSystemFileRequest.Multiselect"/>, hidden ones with
    ///  <see cref="PlatformSystemFileRequest.ShowHidden"/>.
    /// </summary>
    internal static uint FolderOptions(PlatformSystemFileRequest request)
    {
        uint options = 0x20 /* FOS_PICKFOLDERS */ | 0x40 /* FOS_FORCEFILESYSTEM */ | 0x800 /* FOS_PATHMUSTEXIST */
            | 0x1000 /* FOS_FILEMUSTEXIST */ | 0x8 /* FOS_NOCHANGEDIR */;
        if (request.Multiselect)
        {
            options |= 0x200; // FOS_ALLOWMULTISELECT
        }

        if (request.ShowHidden)
        {
            options |= 0x10000000; // FOS_FORCESHOWHIDDEN
        }

        return options;
    }

    /// <summary>
    ///  Shows the folder picker owned by <paramref name="owner"/>; null when Windows could not show it (no COM in a
    ///  single-threaded apartment on this thread: <c>[STAThread]</c> is missing on <c>Main</c>).
    /// </summary>
    public static PlatformSystemFileResult? ShowFolder(nint owner, PlatformSystemFileRequest request)
    {
        int initialized = Ole32.CoInitializeEx(0, 2 /* COINIT_APARTMENTTHREADED */);
        if (initialized < 0)
        {
            return null;
        }

        try
        {
            Guid clsid = s_clsidFileOpenDialog;
            Guid iid = s_iidFileOpenDialog;
            nint dialog;
            if (Ole32.CoCreateInstance(&clsid, 0, 1 /* CLSCTX_INPROC_SERVER */, &iid, &dialog) < 0 || dialog == 0)
            {
                return null;
            }

            try
            {
                Call(dialog, 9, FolderOptions(request)); // SetOptions
                if (!string.IsNullOrEmpty(request.Title))
                {
                    fixed (char* title = request.Title)
                    {
                        Call(dialog, 17, (nint)title); // SetTitle
                    }
                }

                string folder = request.StartDirectory;
                if (folder.Length > 0 && ItemFromPath(folder) is var item && item != 0)
                {
                    Call(dialog, 12, item); // SetFolder
                    Release(item);
                }

                int hr = ((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(dialog, 3))(dialog, owner); // Show
                if (hr == ErrorCancelled)
                {
                    return new PlatformSystemFileResult([], 0);
                }

                if (hr < 0)
                {
                    return null;
                }

                List<string> paths = [];
                nint array;
                if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(dialog, 27))(dialog, &array) >= 0 && array != 0) // GetResults
                {
                    uint count;
                    if (((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(array, 7))(array, &count) >= 0) // GetCount
                    {
                        for (uint i = 0; i < count; i++)
                        {
                            nint shellItem;
                            if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(array, 8))(array, i, &shellItem) >= 0 && shellItem != 0) // GetItemAt
                            {
                                AddPath(paths, shellItem);
                                Release(shellItem);
                            }
                        }
                    }

                    Release(array);
                }

                return new PlatformSystemFileResult([.. paths], 0);
            }
            finally
            {
                Release(dialog);
            }
        }
        finally
        {
            Ole32.CoUninitialize();
        }
    }

    private static void AddPath(List<string> paths, nint shellItem)
    {
        nint name;
        if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(shellItem, 5))(shellItem, SigdnFileSysPath, &name) >= 0 && name != 0) // GetDisplayName
        {
            string? path = Marshal.PtrToStringUni(name);
            Ole32.CoTaskMemFree(name);
            if (!string.IsNullOrEmpty(path))
            {
                paths.Add(path);
            }
        }
    }

    private static nint ItemFromPath(string path)
    {
        if (!Directory.Exists(path))
        {
            return 0;
        }

        Guid iid = s_iidShellItem;
        nint item;
        fixed (char* p = Path.GetFullPath(path))
        {
            return Shell32.SHCreateItemFromParsingName(p, 0, &iid, &item) >= 0 ? item : 0;
        }
    }

    private static nint Slot(nint obj, int index) => (*(nint**)obj)[index];

    private static void Call(nint obj, int slot, uint value) => ((delegate* unmanaged[Stdcall]<nint, uint, int>)Slot(obj, slot))(obj, value);

    private static void Call(nint obj, int slot, nint value) => ((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(obj, slot))(obj, value);

    private static void Release(nint obj) => ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(obj, 2))(obj);
}
