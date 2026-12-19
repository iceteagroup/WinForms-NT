// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>The general pasteboard (<see cref="UIPasteboard"/>): text and images (PNG).</summary>
internal sealed class IOSClipboard : IPlatformClipboard
{
    private static UIPasteboard Pasteboard => UIPasteboard.General;

    public string? GetText()
    {
        try
        {
            return Pasteboard.HasStrings ? Pasteboard.String : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void SetText(string text) => Pasteboard.String = text;

    public bool ContainsText() => Pasteboard.HasStrings;

    public byte[]? GetImage()
    {
        if (!Pasteboard.HasImages || Pasteboard.Image is not { } image)
        {
            return null;
        }

        using NSData? png = image.AsPNG();
        return png?.ToArray();
    }

    public void SetImage(byte[] png)
    {
        using NSData data = NSData.FromArray(png);
        if (UIImage.LoadFromData(data) is { } image)
        {
            Pasteboard.Image = image;
        }
    }

    /// <summary>Text and image together: one pasteboard item with both representations.</summary>
    public void SetContent(PlatformDataContent content)
    {
        if (content.Png is null && content.Text is null)
        {
            Clear();
            return;
        }

        NSMutableDictionary item = [];
        if (content.Text is not null)
        {
            item[(NSString)"public.utf8-plain-text"] = (NSString)content.Text;
        }

        if (content.Png is not null)
        {
            item[(NSString)"public.png"] = NSData.FromArray(content.Png);
        }

        Pasteboard.Items = [item];
    }

    public void Clear() => Pasteboard.Items = [];
}
