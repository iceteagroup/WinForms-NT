// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection.Metadata;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  Provides methods to place data on and retrieve data from the system Clipboard.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT keeps the last <see cref="IDataObject"/> set by the application in process (so every format and
///   object round-trips inside the application, like the OLE clipboard did) and publishes its text and image to the
///   platform clipboard (<see cref="IPlatformClipboard"/>) so other applications can paste them. When another
///   application changes the platform clipboard, <see cref="GetDataObject"/> returns its text and image.
///  </para>
/// </remarks>
public static class Clipboard
{
    private static IDataObject? s_dataObject;

    // What was published to the platform clipboard with s_dataObject, to detect changes made by other applications.
    private static string? s_publishedText;
    private static bool s_publishedImage;

    private static IPlatformClipboard? PlatformClipboard => NTPlatform.IsInitialized ? NTPlatform.Current.Clipboard : null;

    /// <summary>Places non-persistent data on the system <see cref="Clipboard"/>.</summary>
    public static void SetDataObject(object data) => SetDataObject(data, copy: false);

    /// <summary>Overload that uses default values for retryTimes and retryDelay.</summary>
    public static void SetDataObject(object data, bool copy) => SetDataObject(data, copy, retryTimes: 10, retryDelay: 100);

    /// <summary>
    ///  Places data on the system <see cref="Clipboard"/> and uses copy to specify whether the data
    ///  should remain on the <see cref="Clipboard"/> after the application exits.
    /// </summary>
    public static void SetDataObject(object data, bool copy, int retryTimes, int retryDelay)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(retryTimes);
        ArgumentOutOfRangeException.ThrowIfNegative(retryDelay);

        IDataObject dataObject = data as IDataObject ?? new DataObject(data);
        s_dataObject = dataObject;
        s_publishedText = null;
        s_publishedImage = false;

        if (PlatformClipboard is not { } platform)
        {
            return;
        }

        PlatformDataContent content = NTDragDrop.ToPlatformContent(dataObject);
        if (content.IsEmpty)
        {
            // Data that only this application understands: other applications see an empty clipboard.
            platform.Clear();
            return;
        }

        platform.SetContent(content);
        s_publishedImage = content.Png is not null;
        s_publishedText = content.Text;
    }

    /// <summary>Retrieves the data that is currently on the system <see cref="Clipboard"/>.</summary>
    public static IDataObject? GetDataObject()
    {
        IPlatformClipboard? platform = PlatformClipboard;
        if (platform is null)
        {
            return s_dataObject;
        }

        if (s_dataObject is not null && platform.IsOwnedByApplication is bool owned)
        {
            if (owned)
            {
                return s_dataObject;
            }
        }
        else
        {
            string? current = platform.ContainsText() ? platform.GetText() : null;
            if (s_dataObject is not null && OwnsPlatformClipboard(platform, current))
            {
                return s_dataObject;
            }
        }

        // Another application owns the clipboard.
        s_dataObject = null;
        DataObject result = new();
        string? text = platform.ContainsText() ? platform.GetText() : null;
        if (text is not null)
        {
            result.SetData(DataFormats.UnicodeText, autoConvert: true, text);
        }

        if (platform.GetImage() is { } png)
        {
            try
            {
                result.SetData(DataFormats.Bitmap, autoConvert: true, new Bitmap(new MemoryStream(png)));
            }
            catch (Exception ex) when (ex is ArgumentException or ExternalException)
            {
            }
        }

        if (platform.GetFileDropList() is { Count: > 0 } files)
        {
            result.SetData(DataFormats.FileDrop, autoConvert: true, files.ToArray());
        }

        if (platform.GetHtml() is { } html)
        {
            result.SetData(DataFormats.Html, autoConvert: false, html);
        }

        if (platform.GetRtf() is { } rtf)
        {
            result.SetData(DataFormats.Rtf, autoConvert: false, rtf);
        }

        return result;
    }

    private static bool OwnsPlatformClipboard(IPlatformClipboard platform, string? text)
    {
        if (s_publishedText is null && !s_publishedImage)
        {
            // Nothing was published: the clipboard is still ours while nobody put text or an image on it.
            return text is null && platform.GetImage() is null;
        }

        return s_publishedText is null ? text is null : string.Equals(text, s_publishedText, StringComparison.Ordinal);
    }

    /// <summary>Removes all data from the Clipboard.</summary>
    public static void Clear()
    {
        s_dataObject = null;
        s_publishedText = null;
        s_publishedImage = false;
        PlatformClipboard?.Clear();
    }

    /// <summary>Indicates whether there is data on the Clipboard in the <see cref="DataFormats.WaveAudio"/> format.</summary>
    public static bool ContainsAudio() => ContainsData(DataFormats.WaveAudio);

    /// <summary>
    ///  Indicates whether there is data on the Clipboard that is in the specified format or can be converted to that format.
    /// </summary>
    public static bool ContainsData(string? format) =>
        !string.IsNullOrWhiteSpace(format) && ContainsData(format, autoConvert: false);

    private static bool ContainsData(string format, bool autoConvert) =>
        GetDataObject() is IDataObject dataObject && dataObject.GetDataPresent(format, autoConvert: autoConvert);

    /// <summary>
    ///  Indicates whether there is data on the Clipboard that is in the <see cref="DataFormats.FileDrop"/> format
    ///  or can be converted to that format.
    /// </summary>
    public static bool ContainsFileDropList() => ContainsData(DataFormats.FileDrop, autoConvert: true);

    /// <summary>
    ///  Indicates whether there is data on the Clipboard that is in the <see cref="DataFormats.Bitmap"/> format
    ///  or can be converted to that format.
    /// </summary>
    public static bool ContainsImage() => ContainsData(DataFormats.Bitmap, autoConvert: true);

    /// <summary>Indicates whether there is text data on the Clipboard in <see cref="TextDataFormat.UnicodeText"/> format.</summary>
    public static bool ContainsText() => ContainsText(TextDataFormat.UnicodeText);

    /// <summary>
    ///  Indicates whether there is text data on the Clipboard in the format indicated by the specified
    ///  <see cref="TextDataFormat"/> value.
    /// </summary>
    public static bool ContainsText(TextDataFormat format)
    {
        SourceGenerated.EnumValidator.Validate(format, nameof(format));
        return ContainsData(ConvertToDataFormats(format), autoConvert: true);
    }

    /// <summary>Retrieves an audio stream from the <see cref="Clipboard"/>.</summary>
    public static Stream? GetAudioStream() => GetTypedDataIfAvailable<Stream>(DataFormats.WaveAudio);

    /// <summary>Retrieves data from the <see cref="Clipboard"/> in the specified format.</summary>
    [Obsolete(
        Obsoletions.ClipboardGetDataMessage,
        error: false,
        DiagnosticId = Obsoletions.ClipboardGetDataDiagnosticId,
        UrlFormat = Obsoletions.SharedUrlFormat)]
    public static object? GetData(string format) =>
        string.IsNullOrWhiteSpace(format) ? null : GetData(format, autoConvert: false);

    private static object? GetData(string format, bool autoConvert) =>
        GetDataObject() is IDataObject dataObject ? dataObject.GetData(format, autoConvert) : null;

    /// <summary>Retrieves data in the specified format if that data is of type <typeparamref name="T"/>.</summary>
    [CLSCompliant(false)]
    public static bool TryGetData<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(
        string format,
        Func<TypeName, Type?> resolver,
        [NotNullWhen(true), MaybeNullWhen(false)] out T data)
    {
        data = default;
        ArgumentNullException.ThrowIfNull(resolver);
        if (string.IsNullOrWhiteSpace(format) || GetDataObject() is not { } dataObject)
        {
            return false;
        }

        return dataObject is ITypedDataObject typed
            ? typed.TryGetData(format, resolver, autoConvert: false, out data)
            : TryCast(dataObject.GetData(format, autoConvert: false), out data);
    }

    /// <summary>Retrieves data in the specified format if that data is of type <typeparamref name="T"/>.</summary>
    public static bool TryGetData<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(
        string format,
        [NotNullWhen(true), MaybeNullWhen(false)] out T data)
    {
        data = default;
        if (string.IsNullOrWhiteSpace(format) || GetDataObject() is not { } dataObject)
        {
            return false;
        }

        return dataObject is ITypedDataObject typed
            ? typed.TryGetData(format, autoConvert: false, out data)
            : TryCast(dataObject.GetData(format, autoConvert: false), out data);
    }

    /// <summary>Retrieves data of type <typeparamref name="T"/> stored under the type's full name.</summary>
    public static bool TryGetData<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(
        [NotNullWhen(true), MaybeNullWhen(false)] out T data) => TryGetData(typeof(T).FullName!, out data);

    private static bool TryCast<T>(object? value, [NotNullWhen(true), MaybeNullWhen(false)] out T data)
    {
        if (value is T typed)
        {
            data = typed;
            return true;
        }

        data = default;
        return false;
    }

    /// <summary>Retrieves a collection of file names from the <see cref="Clipboard"/>.</summary>
    public static StringCollection GetFileDropList()
    {
        StringCollection result = [];
        if (GetTypedDataIfAvailable<string[]?>(DataFormats.FileDrop) is string[] strings)
        {
            result.AddRange(strings);
        }

        return result;
    }

    /// <summary>Retrieves an image from the <see cref="Clipboard"/>.</summary>
    public static Image? GetImage() => GetTypedDataIfAvailable<Image>(DataFormats.Bitmap);

    /// <summary>Retrieves text data from the <see cref="Clipboard"/> in the <see cref="TextDataFormat.UnicodeText"/> format.</summary>
    public static string GetText() => GetText(TextDataFormat.UnicodeText);

    /// <summary>
    ///  Retrieves text data from the <see cref="Clipboard"/> in the format indicated by the specified
    ///  <see cref="TextDataFormat"/> value.
    /// </summary>
    public static string GetText(TextDataFormat format)
    {
        SourceGenerated.EnumValidator.Validate(format, nameof(format));
        return GetTypedDataIfAvailable<string>(ConvertToDataFormats(format)) is string text ? text : string.Empty;
    }

    private static T? GetTypedDataIfAvailable<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(string format)
    {
        IDataObject? data = GetDataObject();
        bool autoConvert = format == DataFormats.Bitmap || format == DataFormats.FileDrop
            || format == DataFormats.UnicodeText || format == DataFormats.Text || format == DataFormats.StringFormat;

        if (data is ITypedDataObject typed)
        {
            return typed.TryGetData(format, autoConvert, out T? value) ? value : default;
        }

        return data is not null && data.GetData(format, autoConvert) is T result ? result : default;
    }

    /// <summary>Clears the <see cref="Clipboard"/> and then adds data in the <see cref="DataFormats.WaveAudio"/> format.</summary>
    public static void SetAudio(byte[] audioBytes) =>
        SetAudio(new MemoryStream(audioBytes ?? throw new ArgumentNullException(nameof(audioBytes))));

    /// <summary>Clears the <see cref="Clipboard"/> and then adds data in the <see cref="DataFormats.WaveAudio"/> format.</summary>
    public static void SetAudio(Stream audioStream) =>
        SetDataObject(new DataObject(DataFormats.WaveAudio, audioStream ?? throw new ArgumentNullException(nameof(audioStream))), copy: true);

    /// <summary>Clears the Clipboard and then adds data in the specified format.</summary>
    public static void SetData(string format, object data)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        ArgumentNullException.ThrowIfNull(data);
        SetDataObject(new DataObject(format, data), copy: true);
    }

    /// <summary>Clears the Clipboard and then adds data serialized as JSON in the specified format.</summary>
    [RequiresUnreferencedCode("Uses default System.Text.Json behavior which is not trim-compatible.")]
    public static void SetDataAsJson<T>(string format, T data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(format);

        DataObject dataObject = new();
        dataObject.SetDataAsJson(format, data);
        SetDataObject(dataObject, copy: true);
    }

    /// <summary>Clears the Clipboard and then adds a collection of file names in the <see cref="DataFormats.FileDrop"/> format.</summary>
    public static void SetFileDropList(StringCollection filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        if (filePaths.Count == 0)
        {
            throw new ArgumentException(SR.CollectionEmptyException);
        }

        DataObject dataObject = new();
        dataObject.SetFileDropList(filePaths);
        SetDataObject(dataObject, copy: true);
    }

    /// <summary>Clears the Clipboard and then adds an <see cref="Image"/> in the <see cref="DataFormats.Bitmap"/> format.</summary>
    public static void SetImage(Image image) =>
        SetDataObject(new DataObject(DataFormats.Bitmap, image ?? throw new ArgumentNullException(nameof(image))), copy: true);

    /// <summary>Clears the Clipboard and then adds text data in the <see cref="TextDataFormat.UnicodeText"/> format.</summary>
    public static void SetText(string text) => SetText(text, TextDataFormat.UnicodeText);

    /// <summary>
    ///  Clears the Clipboard and then adds text data in the format indicated by the specified
    ///  <see cref="TextDataFormat"/> value.
    /// </summary>
    public static void SetText(string text, TextDataFormat format)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        SourceGenerated.EnumValidator.Validate(format, nameof(format));
        DataObject dataObject = new();
        dataObject.SetText(text, format);
        SetDataObject(dataObject, copy: true);
    }

    private static string ConvertToDataFormats(TextDataFormat format) => format switch
    {
        TextDataFormat.Text => DataFormats.Text,
        TextDataFormat.Rtf => DataFormats.Rtf,
        TextDataFormat.Html => DataFormats.Html,
        TextDataFormat.CommaSeparatedValue => DataFormats.CommaSeparatedValue,
        _ => DataFormats.UnicodeText,
    };
}
