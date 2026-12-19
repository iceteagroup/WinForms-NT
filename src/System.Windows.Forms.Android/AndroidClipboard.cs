// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using AClipboardManager = Android.Content.ClipboardManager;
using AClipData = Android.Content.ClipData;
using AContext = Android.Content.Context;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
///  The system clipboard (<see cref="AClipboardManager"/>) for text; images stay in the process (Android shares images
///  through content URIs, which WinForms data objects cannot express).
/// </summary>
internal sealed class AndroidClipboard : IPlatformClipboard
{
    private readonly AContext _context;
    private byte[]? _image;

    internal AndroidClipboard(AContext context) => _context = context;

    private AClipboardManager? Manager => _context.GetSystemService(AContext.ClipboardService) as AClipboardManager;

    public string? GetText()
    {
        try
        {
            AClipData? clip = Manager?.PrimaryClip;
            if (clip is null || clip.ItemCount == 0)
            {
                return null;
            }

            return clip.GetItemAt(0)?.CoerceToText(_context)?.ToString();
        }
        catch (Java.Lang.Exception)
        {
            return null;
        }
    }

    public void SetText(string text)
    {
        _image = null;
        try
        {
            Manager!.PrimaryClip = AClipData.NewPlainText("text", text);
        }
        catch (Java.Lang.Exception)
        {
        }
    }

    public bool ContainsText()
    {
        try
        {
            return Manager?.HasPrimaryClip == true && Manager.PrimaryClipDescription?.HasMimeType("text/*") == true;
        }
        catch (Java.Lang.Exception)
        {
            return false;
        }
    }

    public byte[]? GetImage() => _image;

    public void SetImage(byte[] png)
    {
        _image = png;
    }

    public void Clear()
    {
        _image = null;
        try
        {
            if (global::Android.OS.Build.VERSION.SdkInt >= global::Android.OS.BuildVersionCodes.P)
            {
                Manager?.ClearPrimaryClip();
            }
            else
            {
                Manager!.PrimaryClip = AClipData.NewPlainText(string.Empty, string.Empty);
            }
        }
        catch (Java.Lang.Exception)
        {
        }
    }
}
