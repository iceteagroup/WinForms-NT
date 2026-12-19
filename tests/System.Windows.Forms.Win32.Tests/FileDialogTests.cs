// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>The names the Open dialog of Windows writes in its buffer (NativeUI.Dialogs).</summary>
public class FileDialogTests
{
    [Fact]
    public void OneFile_IsItsFullPath()
        => Assert.Equal([@"C:\Projects\App\banner.png"], Win32FileDialogs.Names(@"C:\Projects\App\banner.png" + "\0\0garbage"));

    [Fact]
    public void SeveralFiles_AreTheFolderAndTheNames()
        => Assert.Equal(
            [Path.Combine(@"C:\Projects\App", "a.png"), Path.Combine(@"C:\Projects\App", "b.svg")],
            Win32FileDialogs.Names(@"C:\Projects\App" + "\0a.png\0b.svg\0\0"));

    [Fact]
    public void Nothing_IsNoFile()
        => Assert.Empty(Win32FileDialogs.Names("\0\0"));
}
