// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Specialized;
using System.Drawing;
using System.Reflection.Metadata;
using System.Runtime.Serialization;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>
///  Implements a basic data transfer mechanism: an in-memory store of data by format, used by
///  <see cref="Clipboard"/> and drag and drop. Unlike Windows Forms it is not a COM data object; the platform
///  exchanges text, images and file lists with other applications.
/// </summary>
public class DataObject : ITypedDataObject
{
    private readonly Dictionary<string, (object? Data, bool AutoConvert)> _data = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _order = [];

    public DataObject()
    {
    }

    public DataObject(object data)
    {
        if (data is IDataObject source && data is not DataObject)
        {
            foreach (string format in source.GetFormats(autoConvert: false))
            {
                SetData(format, source.GetData(format, autoConvert: false));
            }
        }
        else if (data is DataObject other)
        {
            foreach (string format in other._order)
            {
                _data[format] = other._data[format];
                _order.Add(format);
            }
        }
        else
        {
            SetData(data);
        }
    }

    public DataObject(string format, object data) => SetData(format, data);

    public virtual object? GetData(string format, bool autoConvert)
    {
        if (_data.TryGetValue(format, out (object? Data, bool AutoConvert) entry))
        {
            return entry.Data;
        }

        if (!autoConvert)
        {
            return null;
        }

        foreach (string alias in GetMappedFormats(format))
        {
            if (_data.TryGetValue(alias, out entry) && entry.AutoConvert)
            {
                return entry.Data;
            }
        }

        return null;
    }

    public virtual object? GetData(string format) => GetData(format, autoConvert: true);

    public virtual object? GetData(Type format) => format is null ? null : GetData(format.FullName!);

    public virtual bool GetDataPresent(string format, bool autoConvert)
        => _data.ContainsKey(format) || (autoConvert && GetMappedFormats(format).Any(_data.ContainsKey));

    public virtual bool GetDataPresent(string format) => GetDataPresent(format, autoConvert: true);

    public virtual bool GetDataPresent(Type format) => format is not null && GetDataPresent(format.FullName!);

    public virtual string[] GetFormats(bool autoConvert)
    {
        if (!autoConvert)
        {
            return [.. _order];
        }

        List<string> formats = [];
        foreach (string format in _order)
        {
            if (!formats.Contains(format, StringComparer.OrdinalIgnoreCase))
            {
                formats.Add(format);
            }

            if (_data[format].AutoConvert)
            {
                foreach (string mapped in GetMappedFormats(format))
                {
                    if (!formats.Contains(mapped, StringComparer.OrdinalIgnoreCase))
                    {
                        formats.Add(mapped);
                    }
                }
            }
        }

        return [.. formats];
    }

    public virtual string[] GetFormats() => GetFormats(autoConvert: true);

    public virtual void SetData(string format, bool autoConvert, object? data)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        if (!_data.ContainsKey(format))
        {
            _order.Add(format);
        }

        _data[format] = (data, autoConvert);
    }

    public virtual void SetData(string format, object? data) => SetData(format, autoConvert: true, data);

    public virtual void SetData(Type format, object? data)
    {
        ArgumentNullException.ThrowIfNull(format);
        SetData(format.FullName!, data);
    }

    public virtual void SetData(object? data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data is ISerializable && !GetDataPresent(DataFormats.Serializable))
        {
            SetData(DataFormats.Serializable, data);
        }

        SetData(data is string ? DataFormats.UnicodeText : data is Bitmap ? DataFormats.Bitmap : data.GetType().FullName!, data);
    }

    public void SetDataAsJson<T>(string format, T data) => SetData(format, autoConvert: false, JsonSerializer.Serialize(data));

    public void SetDataAsJson<T>(T data) => SetDataAsJson(typeof(T).FullName!, data);

    public bool TryGetData<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>([NotNullWhen(true), MaybeNullWhen(false)] out T data)
        => TryGetDataCore(typeof(T).FullName!, null, autoConvert: true, out data);

    public bool TryGetData<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(string format, [NotNullWhen(true), MaybeNullWhen(false)] out T data)
        => TryGetDataCore(format, null, autoConvert: true, out data);

    public bool TryGetData<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(string format, bool autoConvert, [NotNullWhen(true), MaybeNullWhen(false)] out T data)
        => TryGetDataCore(format, null, autoConvert, out data);

    public bool TryGetData<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(string format, Func<TypeName, Type?> resolver, bool autoConvert, [NotNullWhen(true), MaybeNullWhen(false)] out T data)
        => TryGetDataCore(format, resolver, autoConvert, out data);

    [RequiresUnreferencedCode("Data may be deserialized from JSON.")]
    protected virtual bool TryGetDataCore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T>(
        string format,
        Func<TypeName, Type?>? resolver,
        bool autoConvert,
        [NotNullWhen(true), MaybeNullWhen(false)] out T data)
    {
        object? value = GetData(format, autoConvert);
        switch (value)
        {
            case T typed:
                data = typed;
                return true;
            case string json when typeof(T) != typeof(string):
                try
                {
                    data = JsonSerializer.Deserialize<T>(json)!;
                    return data is not null;
                }
                catch (JsonException)
                {
                    break;
                }
        }

        data = default;
        return false;
    }

    public virtual bool ContainsAudio() => GetDataPresent(DataFormats.WaveAudio, autoConvert: false);

    public virtual bool ContainsFileDropList() => GetDataPresent(DataFormats.FileDrop, autoConvert: true);

    public virtual bool ContainsImage() => GetDataPresent(DataFormats.Bitmap, autoConvert: true);

    public virtual bool ContainsText() => ContainsText(TextDataFormat.UnicodeText);

    public virtual bool ContainsText(TextDataFormat format) => GetDataPresent(ConvertToDataFormats(format), autoConvert: false);

    public virtual Stream? GetAudioStream() => GetData(DataFormats.WaveAudio, autoConvert: false) as Stream;

    public virtual StringCollection GetFileDropList()
    {
        StringCollection result = [];
        if (GetData(DataFormats.FileDrop, autoConvert: true) is string[] files)
        {
            result.AddRange(files);
        }

        return result;
    }

    public virtual Image? GetImage() => GetData(DataFormats.Bitmap, autoConvert: true) as Image;

    public virtual string GetText() => GetText(TextDataFormat.UnicodeText);

    public virtual string GetText(TextDataFormat format) => GetData(ConvertToDataFormats(format), autoConvert: false) as string ?? string.Empty;

    public virtual void SetAudio(byte[] audioBytes) => SetAudio(new MemoryStream(audioBytes ?? throw new ArgumentNullException(nameof(audioBytes))));

    public virtual void SetAudio(Stream audioStream) => SetData(DataFormats.WaveAudio, autoConvert: false, audioStream ?? throw new ArgumentNullException(nameof(audioStream)));

    public virtual void SetFileDropList(StringCollection filePaths)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        string[] files = new string[filePaths.Count];
        filePaths.CopyTo(files, 0);
        SetData(DataFormats.FileDrop, autoConvert: true, files);
    }

    public virtual void SetImage(Image image) => SetData(DataFormats.Bitmap, autoConvert: true, image ?? throw new ArgumentNullException(nameof(image)));

    public virtual void SetText(string textData) => SetText(textData, TextDataFormat.UnicodeText);

    public virtual void SetText(string textData, TextDataFormat format)
    {
        ArgumentException.ThrowIfNullOrEmpty(textData);
        SetData(ConvertToDataFormats(format), autoConvert: false, textData);
    }

    private static string ConvertToDataFormats(TextDataFormat format) => format switch
    {
        TextDataFormat.Text => DataFormats.Text,
        TextDataFormat.Rtf => DataFormats.Rtf,
        TextDataFormat.Html => DataFormats.Html,
        TextDataFormat.CommaSeparatedValue => DataFormats.CommaSeparatedValue,
        _ => DataFormats.UnicodeText,
    };

    /// <summary>The formats a format converts to (the auto conversion rules of Windows Forms).</summary>
    private static string[] GetMappedFormats(string format)
    {
        if (format == DataFormats.Text || format == DataFormats.UnicodeText || format == DataFormats.StringFormat)
        {
            return [DataFormats.StringFormat, DataFormats.UnicodeText, DataFormats.Text];
        }

        if (format == DataFormats.FileDrop || format == "FileName" || format == "FileNameW")
        {
            return [DataFormats.FileDrop, "FileNameW", "FileName"];
        }

        if (format == DataFormats.Bitmap || format == typeof(Bitmap).FullName)
        {
            return [typeof(Bitmap).FullName!, DataFormats.Bitmap];
        }

        return [format];
    }
}
