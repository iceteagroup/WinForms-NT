// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms.Devices;
using Foundation;
using PhotosUI;
using UIKit;
using UniformTypeIdentifiers;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  Photos and videos: the system photo picker (<c>PHPickerViewController</c>, no permission needed; the files are copied
///  to <c>Library/Caches/media</c>) and the camera (<c>UIImagePickerController</c>; not available in the simulator,
///  where <see cref="CaptureSupported"/> is <see langword="false"/>).
/// </summary>
internal sealed class IOSMedia : IPlatformMedia
{
    private readonly IOSDevice _device;

    internal IOSMedia(IOSDevice device) => _device = device;

    public bool CaptureSupported => UIImagePickerController.IsSourceTypeAvailable(UIImagePickerControllerSourceType.Camera);

    public Task<IReadOnlyList<FileResult>?> PickAsync(PlatformMediaKind kind, int maximumCount)
    {
        TaskCompletionSource<IReadOnlyList<FileResult>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<PHPickerFilter> filters = [];
        if ((kind & PlatformMediaKind.Photo) != 0)
        {
            filters.Add(PHPickerFilter.ImagesFilter);
        }

        if ((kind & PlatformMediaKind.Video) != 0)
        {
            filters.Add(PHPickerFilter.VideosFilter);
        }

        PHPickerConfiguration configuration = new()
        {
            SelectionLimit = Math.Max(0, maximumCount),
            Filter = filters.Count == 1 ? filters[0] : PHPickerFilter.GetAnyFilterMatchingSubfilters([.. filters]),
            PreferredAssetRepresentationMode = PHPickerConfigurationAssetRepresentationMode.Compatible,
        };
        PHPickerViewController picker = new(configuration);
        picker.Delegate = new PickerDelegate(this, completion);
        _device.Present(picker, () => completion.TrySetResult(null));
        return completion.Task;
    }

    private sealed class PickerDelegate : PHPickerViewControllerDelegate
    {
        private readonly IOSMedia _media;
        private readonly TaskCompletionSource<IReadOnlyList<FileResult>?> _completion;

        internal PickerDelegate(IOSMedia media, TaskCompletionSource<IReadOnlyList<FileResult>?> completion)
        {
            _media = media;
            _completion = completion;
        }

        public override async void DidFinishPicking(PHPickerViewController picker, PHPickerResult[] results)
        {
            _media._device.OnPresentedFinished();
            picker.DismissViewController(true, null);
            if (results.Length == 0)
            {
                _completion.TrySetResult(null);
                return;
            }

            List<FileResult> files = [];
            foreach (PHPickerResult result in results)
            {
                if (await CopyAsync(result.ItemProvider) is { } file)
                {
                    files.Add(file);
                }
            }

            _completion.TrySetResult(files);
        }
    }

    /// <summary>Copies the file of a picked item to the cache (the provider deletes its own copy after the callback).</summary>
    private static Task<FileResult?> CopyAsync(NSItemProvider provider)
    {
        TaskCompletionSource<FileResult?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string? type = provider.RegisteredTypeIdentifiers.FirstOrDefault(t => UTType.CreateFromIdentifier(t) is { } u
            && (u.ConformsTo(UTTypes.Image) || u.ConformsTo(UTTypes.Movie)));
        if (type is null)
        {
            completion.SetResult(null);
            return completion.Task;
        }

        provider.LoadFileRepresentation(type, (url, error) =>
        {
            try
            {
                if (url?.Path is not { } source)
                {
                    IOSDevice.Log($"Cannot load the picked item: {error?.LocalizedDescription}");
                    completion.TrySetResult(null);
                    return;
                }

                string name = provider.SuggestedName is { Length: > 0 } suggested && Path.GetExtension(suggested).Length == 0
                    ? suggested + Path.GetExtension(source)
                    : Path.GetFileName(source);
                string target = IOSDevice.UniquePath(IOSDevice.CacheDirectory("media"), name);
                File.Copy(source, target);
                string? mime = UTType.CreateFromIdentifier(type)?.PreferredMimeType;
                completion.TrySetResult(new FileResult(target, mime) { ContentUri = url.AbsoluteString });
            }
            catch (Exception ex)
            {
                IOSDevice.Log($"Cannot copy the picked item: {ex.Message}");
                completion.TrySetResult(null);
            }
        });
        return completion.Task;
    }

    public Task<FileResult?> CaptureAsync(PlatformMediaKind kind)
    {
        TaskCompletionSource<FileResult?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!CaptureSupported || !IOSDevice.HasInfoKey("NSCameraUsageDescription"))
        {
            completion.SetResult(null);
            return completion.Task;
        }

        bool video = kind == PlatformMediaKind.Video;
        UIImagePickerController camera = new()
        {
            SourceType = UIImagePickerControllerSourceType.Camera,
            MediaTypes = [video ? UTTypes.Movie.Identifier : UTTypes.Image.Identifier],
        };
        camera.FinishedPickingMedia += (s, e) =>
        {
            _device.OnPresentedFinished();
            camera.DismissViewController(true, null);
            try
            {
                string directory = IOSDevice.CacheDirectory("media");
                if (video && e.MediaUrl?.Path is { } movie)
                {
                    string target = IOSDevice.UniquePath(directory, $"VID_{DateTime.Now:yyyyMMdd_HHmmss}{Path.GetExtension(movie)}");
                    File.Copy(movie, target);
                    completion.TrySetResult(new FileResult(target));
                }
                else if (e.OriginalImage?.AsJPEG(0.9f) is { } jpeg)
                {
                    string target = IOSDevice.UniquePath(directory, $"IMG_{DateTime.Now:yyyyMMdd_HHmmss}.jpg");
                    File.WriteAllBytes(target, jpeg.ToArray());
                    completion.TrySetResult(new FileResult(target, "image/jpeg"));
                }
                else
                {
                    completion.TrySetResult(null);
                }
            }
            catch (Exception ex)
            {
                IOSDevice.Log($"Cannot save the capture: {ex.Message}");
                completion.TrySetResult(null);
            }
        };
        camera.Canceled += (s, e) =>
        {
            _device.OnPresentedFinished();
            camera.DismissViewController(true, null);
            completion.TrySetResult(null);
        };
        _device.Present(camera, () => completion.TrySetResult(null));
        return completion.Task;
    }
}

/// <summary>
///  The document picker (<c>UIDocumentPickerViewController</c>) behind the file dialogs: open (the MIME types of the
///  dialog filter as content types; copies in the app's temporary folder), save (an empty file with the proposed name
///  is exported to the chosen folder, and <see cref="FileResult.FullPath"/> is the exported file, writable while the
///  app runs) and folders (the path of the chosen folder, with security-scoped access).
/// </summary>
internal sealed class IOSFilePicker : IPlatformFilePicker
{
    private readonly IOSDevice _device;

    internal IOSFilePicker(IOSDevice device) => _device = device;

    /// <summary>The content types of MIME types (<c>image/*</c>, <c>*/*</c>, <c>text/plain</c>...).</summary>
    internal static UTType[] ContentTypes(IEnumerable<string> mimeTypes)
    {
        List<UTType> types = [];
        foreach (string mime in mimeTypes)
        {
            UTType? type = mime switch
            {
                "*/*" or "" => UTTypes.Item,
                "image/*" => UTTypes.Image,
                "video/*" => UTTypes.Movie,
                "audio/*" => UTTypes.Audio,
                "text/*" => UTTypes.Text,
                "application/*" => UTTypes.Data,
                _ => UTType.CreateFromMimeType(mime),
            };
            if (type is not null && !types.Any(t => t.Identifier == type.Identifier))
            {
                types.Add(type);
            }
        }

        return types.Count > 0 ? [.. types] : [UTTypes.Item];
    }

    public Task<IReadOnlyList<FileResult>?> OpenAsync(PlatformFileOpenRequest request)
    {
        TaskCompletionSource<IReadOnlyList<FileResult>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UIDocumentPickerViewController picker = new(ContentTypes(request.ContentTypes), asCopy: true)
        {
            AllowsMultipleSelection = request.Multiple,
        };
        picker.Delegate = new PickerDelegate(_device, urls => completion.TrySetResult(urls is null ? null : [.. urls.Select(u => new FileResult(u.Path!) { ContentUri = u.AbsoluteString })]));
        _device.Present(picker, () => completion.TrySetResult(null));
        return completion.Task;
    }

    public Task<FileResult?> SaveAsync(PlatformFileSaveRequest request)
    {
        TaskCompletionSource<FileResult?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string name = string.IsNullOrEmpty(request.SuggestedName) ? "untitled" : Path.GetFileName(request.SuggestedName);
        string directory = Path.Combine(IOSDevice.CacheDirectory("save"), Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(directory);
        string placeholder = Path.Combine(directory, name);
        File.WriteAllBytes(placeholder, []);

        // The picker moves the file to the chosen folder (asCopy: false): the result is the document itself.
        UIDocumentPickerViewController picker = new([NSUrl.FromFilename(placeholder)], asCopy: false);
        picker.Delegate = new PickerDelegate(_device, urls =>
        {
            if (urls is not { Length: > 0 } || urls[0].Path is not { } path)
            {
                completion.TrySetResult(null);
                return;
            }

            urls[0].StartAccessingSecurityScopedResource();
            completion.TrySetResult(new FileResult(path, request.ContentType, Path.GetFileName(path)) { ContentUri = urls[0].AbsoluteString });
        });
        _device.Present(picker, () => completion.TrySetResult(null));
        return completion.Task;
    }

    public Task<FileResult?> PickFolderAsync(string? title)
    {
        TaskCompletionSource<FileResult?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UIDocumentPickerViewController picker = new([UTTypes.Folder], asCopy: false);
        picker.Delegate = new PickerDelegate(_device, urls =>
        {
            if (urls is not { Length: > 0 } || urls[0].Path is not { } path)
            {
                completion.TrySetResult(null);
                return;
            }

            // Kept for the life of the process: the application reads and writes the folder through its path.
            urls[0].StartAccessingSecurityScopedResource();
            completion.TrySetResult(new FileResult(path, "inode/directory", Path.GetFileName(path.TrimEnd('/'))) { ContentUri = urls[0].AbsoluteString });
        });
        _device.Present(picker, () => completion.TrySetResult(null));
        return completion.Task;
    }

    private sealed class PickerDelegate : UIDocumentPickerDelegate
    {
        private readonly IOSDevice _device;
        private readonly Action<NSUrl[]?> _done;

        internal PickerDelegate(IOSDevice device, Action<NSUrl[]?> done)
        {
            _device = device;
            _done = done;
        }

        public override void DidPickDocument(UIDocumentPickerViewController controller, NSUrl[] urls)
        {
            _device.OnPresentedFinished();
            _done(urls);
        }

        public override void WasCancelled(UIDocumentPickerViewController controller)
        {
            _device.OnPresentedFinished();
            _done(null);
        }
    }
}
