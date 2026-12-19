// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT: what the images collection editor (Design/ImageCollectionEditor.cs) needs from the list: the images
// as they were added, while the list still has them.
public sealed partial class ImageList
{
    /// <summary>
    ///  Per image of the list, the image it was added as (in its own size, before it is scaled to
    ///  <see cref="ImageSize"/>), or <see langword="null"/> where the list no longer has it: once the images are
    ///  drawn the list keeps scaled copies only, and icons, strips and images with their own transparent color are
    ///  not single images. Reading this does not make the list give up its originals, as reading an image does.
    /// </summary>
    internal Image?[] NTSourceImages()
    {
        Image?[] sources = new Image?[Images.Count];
        if (_originals is null)
        {
            return sources;
        }

        int index = 0;
        foreach (Original original in _originals)
        {
            if (original._nImages == 1 && original._options == OriginalOptions.Default && original._image is Image image && index < sources.Length)
            {
                sources[index] = image;
            }

            index += original._nImages;
        }

        return sources;
    }

    public sealed partial class ImageCollection
    {
        /// <summary>The list the images belong to.</summary>
        internal ImageList NTOwner => _owner;
    }
}
