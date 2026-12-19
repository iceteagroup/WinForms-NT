// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO;

namespace System.Windows.Forms;

/// <summary>
///  The file of <see cref="Application.ExecutablePath"/> where the platform has none. In the browser (WebAssembly)
///  the assemblies are loaded from memory and the in-memory file system has no executable, yet applications read
///  it: <c>Icon.ExtractAssociatedIcon(Application.ExecutablePath)</c> (the form's icon, a common line in a form's
///  constructor), <c>FileVersionInfo.GetVersionInfo</c>, <c>File.GetLastWriteTime</c>. The browser backend creates it
///  as a minimal PE image without sections or resources, like an executable without an icon: SDM then gives the
///  default application icon, as Windows does for such a file, and the version information is empty.
/// </summary>
internal static class NTExecutableStub
{
    private const int PeOffset = 0x40;
    private const int OptionalHeaderSize = 224; // PE32: 96 bytes of fields and 16 data directories of 8 bytes.
    private const int FileSize = 0x200;

    /// <summary>Creates <paramref name="path"/> as a minimal PE image when no file exists there.</summary>
    /// <returns><see langword="true"/> when the file was created.</returns>
    public static bool EnsureExists(string? path)
    {
        if (string.IsNullOrEmpty(path) || File.Exists(path) || Directory.Exists(path))
        {
            return false;
        }

        try
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllBytes(path, Create());
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>A PE32 image of a GUI executable with headers only (no sections, no data directories).</summary>
    public static byte[] Create()
    {
        byte[] data = new byte[FileSize];
        Span<byte> span = data;

        // DOS header: "MZ" and the offset of the PE signature.
        span[0] = (byte)'M';
        span[1] = (byte)'Z';
        BinaryPrimitives.WriteInt32LittleEndian(span[0x3C..], PeOffset);

        // PE signature and COFF header: i386, no sections, an executable image for a 32-bit machine.
        span[PeOffset] = (byte)'P';
        span[PeOffset + 1] = (byte)'E';
        Span<byte> coff = span[(PeOffset + 4)..];
        BinaryPrimitives.WriteUInt16LittleEndian(coff, 0x014C);
        BinaryPrimitives.WriteUInt16LittleEndian(coff[2..], 0);
        BinaryPrimitives.WriteUInt16LittleEndian(coff[16..], OptionalHeaderSize);
        BinaryPrimitives.WriteUInt16LittleEndian(coff[18..], 0x0102);

        // Optional header (PE32): alignments, image base and sizes, the Windows GUI subsystem, 16 empty directories.
        Span<byte> optional = coff[20..];
        BinaryPrimitives.WriteUInt16LittleEndian(optional, 0x10B);
        BinaryPrimitives.WriteUInt32LittleEndian(optional[28..], 0x00400000); // ImageBase
        BinaryPrimitives.WriteUInt32LittleEndian(optional[32..], 0x1000); // SectionAlignment
        BinaryPrimitives.WriteUInt32LittleEndian(optional[36..], FileSize); // FileAlignment
        BinaryPrimitives.WriteUInt16LittleEndian(optional[40..], 4); // MajorOperatingSystemVersion
        BinaryPrimitives.WriteUInt16LittleEndian(optional[48..], 4); // MajorSubsystemVersion
        BinaryPrimitives.WriteUInt32LittleEndian(optional[56..], 0x1000); // SizeOfImage
        BinaryPrimitives.WriteUInt32LittleEndian(optional[60..], FileSize); // SizeOfHeaders
        BinaryPrimitives.WriteUInt16LittleEndian(optional[68..], 2); // Subsystem: Windows GUI
        BinaryPrimitives.WriteUInt32LittleEndian(optional[92..], 16); // NumberOfRvaAndSizes
        return data;
    }
}
