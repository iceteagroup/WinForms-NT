// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Reflection.PortableExecutable;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The stub of Application.ExecutablePath that the browser backend creates in its in-memory file system
///  (NTExecutableStub): OxyPlot's example browser calls Icon.ExtractAssociatedIcon(Application.ExecutablePath) in
///  its form's constructor, which threw FileNotFoundException in the page.
/// </summary>
public class ExecutableStubTests
{
    [Fact]
    public void Stub_IsAPeImageWithoutResources_GivesTheApplicationIconAndEmptyVersionInfo()
    {
        string directory = Path.Combine(Path.GetTempPath(), "wfnt-stub-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "sub", "App");
        try
        {
            Assert.True(NTExecutableStub.EnsureExists(path));
            Assert.True(File.Exists(path));

            using (FileStream stream = File.OpenRead(path))
            using (PEReader reader = new(stream))
            {
                Assert.Equal(Machine.I386, reader.PEHeaders.CoffHeader.Machine);
                Assert.Equal(PEMagic.PE32, reader.PEHeaders.PEHeader!.Magic);
                Assert.Equal(Subsystem.WindowsGui, reader.PEHeaders.PEHeader.Subsystem);
                Assert.Empty(reader.PEHeaders.SectionHeaders);
                Assert.False(reader.HasMetadata);
            }

            // Like an executable without an icon on Windows: the default application icon, at the large icon size.
            using Icon? icon = Icon.ExtractAssociatedIcon(path);
            Assert.NotNull(icon);
            Assert.Equal(new Size(32, 32), icon.Size);

            FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
            Assert.True(string.IsNullOrEmpty(info.FileVersion));

            // An existing file is left alone.
            File.WriteAllText(path, "keep");
            Assert.False(NTExecutableStub.EnsureExists(path));
            Assert.Equal("keep", File.ReadAllText(path));
            Assert.False(NTExecutableStub.EnsureExists(null));
            Assert.False(NTExecutableStub.EnsureExists(""));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
