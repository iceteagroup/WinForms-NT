// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections.ObjectModel;

namespace System.Windows.Forms;

/// <summary>
///  Represents an entry in a <see cref="FileDialog"/>'s custom place collection.
/// </summary>
public class FileDialogCustomPlace
{
    private string _path = string.Empty;
    private Guid _knownFolderGuid = Guid.Empty;

    public FileDialogCustomPlace(string? path)
    {
        Path = path;
    }

    public FileDialogCustomPlace(Guid knownFolderGuid)
    {
        KnownFolderGuid = knownFolderGuid;
    }

    [AllowNull]
    public string Path
    {
        get => _path ?? string.Empty;
        set
        {
            _path = value ?? string.Empty;
            _knownFolderGuid = Guid.Empty;
        }
    }

    public Guid KnownFolderGuid
    {
        get => _knownFolderGuid;
        set
        {
            _path = string.Empty;
            _knownFolderGuid = value;
        }
    }

    public override string ToString() => $"{base.ToString()} Path: {Path} KnownFolderGuid: {KnownFolderGuid}";

    /// <summary>
    ///  The folder of this place: the path, or the folder of a known folder GUID that has an equivalent
    ///  <see cref="Environment.SpecialFolder"/> (SHGetKnownFolderPath); <see langword="null"/> otherwise.
    /// </summary>
    internal string? NTGetPath()
    {
        if (!string.IsNullOrEmpty(_path))
        {
            return _path;
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? path = _knownFolderGuid.ToString("D").ToUpperInvariant() switch
        {
            "B4BFCC3A-DB2C-424C-B029-7FE99A87C641" => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "FDD39AD0-238F-46AF-ADB4-6C85480369C7" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "374DE290-123F-4565-9164-39C4925E467B" => System.IO.Path.Combine(home, "Downloads"),
            "4BD8D571-6D19-48D3-BE97-422220080E43" => Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
            "33E28130-4E1E-4676-835A-98395C3BC3BB" => Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
            "18989B1D-99B5-455B-841C-AB7C74E4DDFC" => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "5E6C858F-0E22-4760-9AFE-EA3317B67173" => home,
            "905E63B6-C1BF-494E-B29C-65B732D3D21A" => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "1AC14E77-02E7-4E5D-B744-2EB1AE5198B7" => Environment.GetFolderPath(Environment.SpecialFolder.System),
            "F38BF404-1D43-42F2-9305-67DE0B28FC23" => Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "62AB5D82-FDC1-4DC3-A9DD-070D1D495D97" => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "3EB685DB-65F9-4CF6-A03A-E3EF65729F3D" => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "F1B32785-6FBA-4FCF-9D55-7B8E7F157091" => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            _ => null,
        };

        return string.IsNullOrEmpty(path) ? null : path;
    }
}

/// <summary>
///  The custom places of a <see cref="FileDialog"/>'s navigation pane.
/// </summary>
public class FileDialogCustomPlacesCollection : Collection<FileDialogCustomPlace>
{
    public void Add(string? path) => Add(new FileDialogCustomPlace(path));

    public void Add(Guid knownFolderGuid) => Add(new FileDialogCustomPlace(knownFolderGuid));
}
