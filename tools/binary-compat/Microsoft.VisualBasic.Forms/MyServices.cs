using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection.Metadata;
using System.Text;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using SearchOption = Microsoft.VisualBasic.FileIO.SearchOption;

namespace Microsoft.VisualBasic.MyServices
{
    /// <summary>My.Computer.Clipboard: the Windows Forms clipboard.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class ClipboardProxy
    {
        internal ClipboardProxy()
        {
        }

        public void Clear() => Clipboard.Clear();

        public bool ContainsAudio() => Clipboard.ContainsAudio();

        public bool ContainsData(string format) => Clipboard.ContainsData(format);

        public bool ContainsFileDropList() => Clipboard.ContainsFileDropList();

        public bool ContainsImage() => Clipboard.ContainsImage();

        public bool ContainsText() => Clipboard.ContainsText();

        public bool ContainsText(TextDataFormat format) => Clipboard.ContainsText(format);

        public Stream? GetAudioStream() => Clipboard.GetAudioStream();

        public object? GetData(string format) => Clipboard.GetData(format);

        [EditorBrowsable(EditorBrowsableState.Advanced)]
        public IDataObject? GetDataObject() => Clipboard.GetDataObject();

        public StringCollection GetFileDropList() => Clipboard.GetFileDropList();

        public Image? GetImage() => Clipboard.GetImage();

        public string GetText() => Clipboard.GetText();

        public string GetText(TextDataFormat format) => Clipboard.GetText(format);

        public void SetAudio(byte[] audioBytes) => Clipboard.SetAudio(audioBytes);

        public void SetAudio(Stream audioStream) => Clipboard.SetAudio(audioStream);

        public void SetData(string format, object data) => Clipboard.SetData(format, data);

        public void SetDataAsJson<T>(string format, T data) => Clipboard.SetDataAsJson(format, data);

        [EditorBrowsable(EditorBrowsableState.Advanced)]
        public void SetDataObject(DataObject data) => Clipboard.SetDataObject(data);

        public void SetFileDropList(StringCollection filePaths) => Clipboard.SetFileDropList(filePaths);

        public void SetImage(Image image) => Clipboard.SetImage(image);

        public void SetText(string text) => Clipboard.SetText(text);

        public void SetText(string text, TextDataFormat format) => Clipboard.SetText(text, format);

        public bool TryGetData<T>(string format, Func<TypeName, Type?> resolver, out T? data) => Clipboard.TryGetData(format, resolver, out data);

        public bool TryGetData<T>(string format, out T? data) => Clipboard.TryGetData(format, out data);
    }

    /// <summary>My.Computer.FileSystem: Microsoft.VisualBasic.FileIO.FileSystem (of the .NET runtime).</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class FileSystemProxy
    {
        private SpecialDirectoriesProxy? _specialDirectories;

        internal FileSystemProxy()
        {
        }

        public string CurrentDirectory
        {
            get => FileIO.FileSystem.CurrentDirectory;
            set => FileIO.FileSystem.CurrentDirectory = value;
        }

        public ReadOnlyCollection<DriveInfo> Drives => FileIO.FileSystem.Drives;

        public SpecialDirectoriesProxy SpecialDirectories => _specialDirectories ??= new SpecialDirectoriesProxy();

        public string CombinePath(string baseDirectory, string relativePath) => FileIO.FileSystem.CombinePath(baseDirectory, relativePath);

        public void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName) => FileIO.FileSystem.CopyDirectory(sourceDirectoryName, destinationDirectoryName);

        public void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName, bool overwrite) => FileIO.FileSystem.CopyDirectory(sourceDirectoryName, destinationDirectoryName, overwrite);

        public void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI) => FileIO.FileSystem.CopyDirectory(sourceDirectoryName, destinationDirectoryName, showUI);

        public void CopyDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI, UICancelOption onUserCancel) => FileIO.FileSystem.CopyDirectory(sourceDirectoryName, destinationDirectoryName, showUI, onUserCancel);

        public void CopyFile(string sourceFileName, string destinationFileName) => FileIO.FileSystem.CopyFile(sourceFileName, destinationFileName);

        public void CopyFile(string sourceFileName, string destinationFileName, bool overwrite) => FileIO.FileSystem.CopyFile(sourceFileName, destinationFileName, overwrite);

        public void CopyFile(string sourceFileName, string destinationFileName, UIOption showUI) => FileIO.FileSystem.CopyFile(sourceFileName, destinationFileName, showUI);

        public void CopyFile(string sourceFileName, string destinationFileName, UIOption showUI, UICancelOption onUserCancel) => FileIO.FileSystem.CopyFile(sourceFileName, destinationFileName, showUI, onUserCancel);

        public void CreateDirectory(string directory) => FileIO.FileSystem.CreateDirectory(directory);

        public void DeleteDirectory(string directory, DeleteDirectoryOption onDirectoryNotEmpty) => FileIO.FileSystem.DeleteDirectory(directory, onDirectoryNotEmpty);

        public void DeleteDirectory(string directory, UIOption showUI, RecycleOption recycle) => FileIO.FileSystem.DeleteDirectory(directory, showUI, recycle);

        public void DeleteDirectory(string directory, UIOption showUI, RecycleOption recycle, UICancelOption onUserCancel) => FileIO.FileSystem.DeleteDirectory(directory, showUI, recycle, onUserCancel);

        public void DeleteFile(string file) => FileIO.FileSystem.DeleteFile(file);

        public void DeleteFile(string file, UIOption showUI, RecycleOption recycle) => FileIO.FileSystem.DeleteFile(file, showUI, recycle);

        public void DeleteFile(string file, UIOption showUI, RecycleOption recycle, UICancelOption onUserCancel) => FileIO.FileSystem.DeleteFile(file, showUI, recycle, onUserCancel);

        public bool DirectoryExists(string directory) => FileIO.FileSystem.DirectoryExists(directory);

        public bool FileExists(string file) => FileIO.FileSystem.FileExists(file);

        public ReadOnlyCollection<string> FindInFiles(string directory, string containsText, bool ignoreCase, SearchOption searchType) => FileIO.FileSystem.FindInFiles(directory, containsText, ignoreCase, searchType);

        public ReadOnlyCollection<string> FindInFiles(string directory, string containsText, bool ignoreCase, SearchOption searchType, params string[] fileWildcards) => FileIO.FileSystem.FindInFiles(directory, containsText, ignoreCase, searchType, fileWildcards);

        public ReadOnlyCollection<string> GetDirectories(string directory) => FileIO.FileSystem.GetDirectories(directory);

        public ReadOnlyCollection<string> GetDirectories(string directory, SearchOption searchType, params string[] wildcards) => FileIO.FileSystem.GetDirectories(directory, searchType, wildcards);

        public DirectoryInfo GetDirectoryInfo(string directory) => FileIO.FileSystem.GetDirectoryInfo(directory);

        public DriveInfo GetDriveInfo(string drive) => FileIO.FileSystem.GetDriveInfo(drive);

        public FileInfo GetFileInfo(string file) => FileIO.FileSystem.GetFileInfo(file);

        public ReadOnlyCollection<string> GetFiles(string directory) => FileIO.FileSystem.GetFiles(directory);

        public ReadOnlyCollection<string> GetFiles(string directory, SearchOption searchType, params string[] wildcards) => FileIO.FileSystem.GetFiles(directory, searchType, wildcards);

        public string GetName(string path) => FileIO.FileSystem.GetName(path);

        public string GetParentPath(string path) => FileIO.FileSystem.GetParentPath(path);

        public string GetTempFileName() => FileIO.FileSystem.GetTempFileName();

        public void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName) => FileIO.FileSystem.MoveDirectory(sourceDirectoryName, destinationDirectoryName);

        public void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName, bool overwrite) => FileIO.FileSystem.MoveDirectory(sourceDirectoryName, destinationDirectoryName, overwrite);

        public void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI) => FileIO.FileSystem.MoveDirectory(sourceDirectoryName, destinationDirectoryName, showUI);

        public void MoveDirectory(string sourceDirectoryName, string destinationDirectoryName, UIOption showUI, UICancelOption onUserCancel) => FileIO.FileSystem.MoveDirectory(sourceDirectoryName, destinationDirectoryName, showUI, onUserCancel);

        public void MoveFile(string sourceFileName, string destinationFileName) => FileIO.FileSystem.MoveFile(sourceFileName, destinationFileName);

        public void MoveFile(string sourceFileName, string destinationFileName, bool overwrite) => FileIO.FileSystem.MoveFile(sourceFileName, destinationFileName, overwrite);

        public void MoveFile(string sourceFileName, string destinationFileName, UIOption showUI) => FileIO.FileSystem.MoveFile(sourceFileName, destinationFileName, showUI);

        public void MoveFile(string sourceFileName, string destinationFileName, UIOption showUI, UICancelOption onUserCancel) => FileIO.FileSystem.MoveFile(sourceFileName, destinationFileName, showUI, onUserCancel);

        public TextFieldParser OpenTextFieldParser(string file) => FileIO.FileSystem.OpenTextFieldParser(file);

        public TextFieldParser OpenTextFieldParser(string file, params string[] delimiters) => FileIO.FileSystem.OpenTextFieldParser(file, delimiters);

        public TextFieldParser OpenTextFieldParser(string file, params int[] fieldWidths) => FileIO.FileSystem.OpenTextFieldParser(file, fieldWidths);

        public StreamReader OpenTextFileReader(string file) => FileIO.FileSystem.OpenTextFileReader(file);

        public StreamReader OpenTextFileReader(string file, Encoding encoding) => FileIO.FileSystem.OpenTextFileReader(file, encoding);

        public StreamWriter OpenTextFileWriter(string file, bool append) => FileIO.FileSystem.OpenTextFileWriter(file, append);

        public StreamWriter OpenTextFileWriter(string file, bool append, Encoding encoding) => FileIO.FileSystem.OpenTextFileWriter(file, append, encoding);

        public byte[] ReadAllBytes(string file) => FileIO.FileSystem.ReadAllBytes(file);

        public string ReadAllText(string file) => FileIO.FileSystem.ReadAllText(file);

        public string ReadAllText(string file, Encoding encoding) => FileIO.FileSystem.ReadAllText(file, encoding);

        public void RenameDirectory(string directory, string newName) => FileIO.FileSystem.RenameDirectory(directory, newName);

        public void RenameFile(string file, string newName) => FileIO.FileSystem.RenameFile(file, newName);

        public void WriteAllBytes(string file, byte[] data, bool append) => FileIO.FileSystem.WriteAllBytes(file, data, append);

        public void WriteAllText(string file, string text, bool append) => FileIO.FileSystem.WriteAllText(file, text, append);

        public void WriteAllText(string file, string text, bool append, Encoding encoding) => FileIO.FileSystem.WriteAllText(file, text, append, encoding);
    }

    /// <summary>My.Computer.Registry: Microsoft.Win32.Registry (Windows only, as the registry is).</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class RegistryProxy
    {
        internal RegistryProxy()
        {
        }

        public RegistryKey ClassesRoot => Registry.ClassesRoot;

        public RegistryKey CurrentConfig => Registry.CurrentConfig;

        public RegistryKey CurrentUser => Registry.CurrentUser;

        public RegistryKey LocalMachine => Registry.LocalMachine;

        public RegistryKey PerformanceData => Registry.PerformanceData;

        public RegistryKey Users => Registry.Users;

        public object? GetValue(string keyName, string valueName, object defaultValue) => Registry.GetValue(keyName, valueName, defaultValue);

        public void SetValue(string keyName, string valueName, object value) => Registry.SetValue(keyName, valueName, value);

        public void SetValue(string keyName, string valueName, object value, RegistryValueKind valueKind) => Registry.SetValue(keyName, valueName, value, valueKind);
    }

    /// <summary>My.Computer.FileSystem.SpecialDirectories.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class SpecialDirectoriesProxy
    {
        internal SpecialDirectoriesProxy()
        {
        }

        public string AllUsersApplicationData => SpecialDirectories.AllUsersApplicationData;

        public string CurrentUserApplicationData => SpecialDirectories.CurrentUserApplicationData;

        public string Desktop => SpecialDirectories.Desktop;

        public string MyDocuments => SpecialDirectories.MyDocuments;

        public string MyMusic => SpecialDirectories.MyMusic;

        public string MyPictures => SpecialDirectories.MyPictures;

        public string ProgramFiles => SpecialDirectories.ProgramFiles;

        public string Programs => SpecialDirectories.Programs;

        public string Temp => SpecialDirectories.Temp;
    }
}

namespace Microsoft.VisualBasic.MyServices.Internal
{
    /// <summary>A value per thread: what the compiler-generated My code keeps My.Computer, My.User and My.Forms in.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public class ContextValue<T>
    {
        [ThreadStatic]
        private static Dictionary<string, object?>? t_values;

        private readonly string _key = Guid.NewGuid().ToString();

        public ContextValue()
        {
        }

        public T Value
        {
            get => t_values is not null && t_values.TryGetValue(_key, out object? value) ? (T)value! : default!;
            set => (t_values ??= [])[_key] = value;
        }
    }
}

namespace Microsoft.VisualBasic.CompilerServices
{
    /// <summary>The window that owns the dialogs of MsgBox and InputBox, when a host provides one.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface IVbHost
    {
        IWin32Window GetParentWindow();

        string GetWindowTitle();
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public sealed class HostServices
    {
        public HostServices()
        {
        }

        public static IVbHost? VBHost { get; set; }
    }
}
