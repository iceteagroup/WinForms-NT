using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace WinFormsNT.BinaryCompat;

/// <summary>What a file given to the launcher is.</summary>
internal enum FileKind
{
    /// <summary>Not a portable executable at all (a text file, a Linux binary...).</summary>
    NotPortableExecutable,

    /// <summary>A native Windows executable or library without .NET metadata (an apphost, a C++ program).</summary>
    Native,

    /// <summary>An apphost with the application bundled into it (PublishSingleFile).</summary>
    SingleFileBundle,

    /// <summary>A .NET assembly that also holds native code (C++/CLI): Windows only.</summary>
    MixedMode,

    /// <summary>A .NET assembly.</summary>
    Managed,
}

/// <summary>The identity of a file, read without loading it: enough to say why it cannot run before trying.</summary>
internal sealed record FileIdentity(FileKind Kind, string? AssemblyName, string? TargetFramework, bool HasEntryPoint, bool ReferencesMscorlib)
{
    /// <summary>".NETFramework,Version=v4.8", or an assembly without the attribute that references mscorlib alone.</summary>
    public bool IsNetFramework
        => TargetFramework is { } framework
            ? framework.StartsWith(".NETFramework", StringComparison.OrdinalIgnoreCase)
            : ReferencesMscorlib;

    /// <summary>The version of ".NETCoreApp,Version=v8.0" (null for other frameworks).</summary>
    public Version? NetCoreVersion
    {
        get
        {
            const string Prefix = ".NETCoreApp,Version=v";
            return TargetFramework is { } framework && framework.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
                && Version.TryParse(framework[Prefix.Length..], out Version? version)
                ? version
                : null;
        }
    }

    /// <summary>"net8.0", ".NET Framework 4.8"... for messages.</summary>
    public string FrameworkDisplay
    {
        get
        {
            if (TargetFramework is not { } framework)
            {
                return ReferencesMscorlib ? ".NET Framework" : "an unknown framework";
            }

            int at = framework.IndexOf(",Version=v", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                return framework;
            }

            string name = framework[..at];
            string version = framework[(at + ",Version=v".Length)..];
            int profile = version.IndexOf(',');
            if (profile >= 0)
            {
                version = version[..profile];
            }

            return name switch
            {
                ".NETCoreApp" when Version.TryParse(version, out Version? v) && v.Major >= 5 => ".NET " + version,
                ".NETCoreApp" => ".NET Core " + version,
                ".NETFramework" => ".NET Framework " + version,
                ".NETStandard" => ".NET Standard " + version,
                _ => framework,
            };
        }
    }
}

/// <summary>A P/Invoke declaration: the library and function a method imports.</summary>
internal sealed record PInvoke(string Library, string Function, string Method);

internal static class AppInspection
{
    // The marker of a single-file bundle in an apphost: the SHA-256 of ".net core bundle". The eight bytes before it
    // hold the offset of the bundle header, zero in an apphost that is not a bundle.
    private static readonly byte[] s_bundleSignature =
    [
        0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38, 0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32,
        0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18, 0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae,
    ];

    public static FileIdentity Identify(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        try
        {
            using var pe = new PEReader(new MemoryStream(bytes));
            if (!pe.HasMetadata)
            {
                return new FileIdentity(IsBundle(bytes) ? FileKind.SingleFileBundle : FileKind.Native, null, null, false, false);
            }

            MetadataReader md = pe.GetMetadataReader();
            if (!md.IsAssembly)
            {
                return new FileIdentity(FileKind.Native, null, null, false, false);
            }

            AssemblyDefinition definition = md.GetAssemblyDefinition();
            string? framework = null;
            foreach (CustomAttributeHandle handle in definition.GetCustomAttributes())
            {
                CustomAttribute attribute = md.GetCustomAttribute(handle);
                if (AttributeTypeName(md, attribute) == "System.Runtime.Versioning.TargetFrameworkAttribute")
                {
                    BlobReader reader = md.GetBlobReader(attribute.Value);
                    if (reader.RemainingBytes > 2 && reader.ReadUInt16() == 1)
                    {
                        framework = reader.ReadSerializedString();
                    }
                }
            }

            bool mscorlib = false, modern = false;
            foreach (AssemblyReferenceHandle handle in md.AssemblyReferences)
            {
                string name = md.GetString(md.GetAssemblyReference(handle).Name);
                mscorlib |= name == "mscorlib";
                modern |= name is "System.Runtime" or "System.Private.CoreLib" or "netstandard";
            }

            CorHeader? cor = pe.PEHeaders.CorHeader;
            bool ilOnly = cor is not null && (cor.Flags & CorFlags.ILOnly) != 0;
            bool entryPoint = cor is not null && cor.EntryPointTokenOrRelativeVirtualAddress != 0 && (cor.Flags & CorFlags.NativeEntryPoint) == 0;
            return new FileIdentity(ilOnly ? FileKind.Managed : FileKind.MixedMode, md.GetString(definition.Name), framework, entryPoint, mscorlib && !modern);
        }
        catch (BadImageFormatException)
        {
            return new FileIdentity(FileKind.NotPortableExecutable, null, null, false, false);
        }
    }

    private static bool IsBundle(byte[] bytes)
    {
        int at = bytes.AsSpan().IndexOf(s_bundleSignature);
        return at >= 8 && BitConverter.ToInt64(bytes, at - 8) != 0;
    }

    private static string? AttributeTypeName(MetadataReader md, CustomAttribute attribute)
    {
        EntityHandle type;
        switch (attribute.Constructor.Kind)
        {
            case HandleKind.MemberReference:
                type = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
                break;
            case HandleKind.MethodDefinition:
                type = md.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType();
                break;
            default:
                return null;
        }

        switch (type.Kind)
        {
            case HandleKind.TypeReference:
                TypeReference reference = md.GetTypeReference((TypeReferenceHandle)type);
                return md.GetString(reference.Namespace) + "." + md.GetString(reference.Name);
            case HandleKind.TypeDefinition:
                TypeDefinition definition = md.GetTypeDefinition((TypeDefinitionHandle)type);
                return md.GetString(definition.Namespace) + "." + md.GetString(definition.Name);
            default:
                return null;
        }
    }

    /// <summary>The simple names of the assemblies an assembly references.</summary>
    public static IEnumerable<string> References(Asm asm)
    {
        foreach (AssemblyReferenceHandle handle in asm.Md.AssemblyReferences)
        {
            yield return asm.Md.GetString(asm.Md.GetAssemblyReference(handle).Name);
        }
    }

    /// <summary>Every [DllImport] (and [LibraryImport], which compiles to one) of an assembly.</summary>
    public static List<PInvoke> PInvokes(Asm asm)
    {
        MetadataReader md = asm.Md;
        var result = new List<PInvoke>();
        foreach (MethodDefinitionHandle handle in md.MethodDefinitions)
        {
            MethodDefinition method = md.GetMethodDefinition(handle);
            if ((method.Attributes & MethodAttributes.PinvokeImpl) == 0)
            {
                continue;
            }

            MethodImport import = method.GetImport();
            if (import.Module.IsNil)
            {
                continue;
            }

            string library = md.GetString(md.GetModuleReference(import.Module).Name);
            string function = import.Name.IsNil ? md.GetString(method.Name) : md.GetString(import.Name);
            result.Add(new PInvoke(library, function, asm.FullName(method.GetDeclaringType()) + "." + md.GetString(method.Name)));
        }

        return result;
    }

    /// <summary>The classes and interfaces imported from COM ([ComImport]).</summary>
    public static List<string> ComImports(Asm asm)
    {
        var result = new List<string>();
        foreach (TypeDefinitionHandle handle in asm.Md.TypeDefinitions)
        {
            if ((asm.Md.GetTypeDefinition(handle).Attributes & TypeAttributes.Import) != 0)
            {
                result.Add(asm.FullName(handle));
            }
        }

        return result;
    }

    /// <summary>The types that override a method of that name (WndProc, get_CreateParams): "Namespace.Type".</summary>
    public static List<string> Overrides(Asm asm, string methodName)
    {
        MetadataReader md = asm.Md;
        var result = new List<string>();
        foreach (MethodDefinitionHandle handle in md.MethodDefinitions)
        {
            MethodDefinition method = md.GetMethodDefinition(handle);
            if ((method.Attributes & MethodAttributes.Virtual) != 0 && (method.Attributes & MethodAttributes.NewSlot) == 0
                && md.StringComparer.Equals(method.Name, methodName))
            {
                result.Add(asm.FullName(method.GetDeclaringType()));
            }
        }

        return result;
    }

    /// <summary>"user32" for "USER32.DLL", "User32" or "user32.dll".</summary>
    public static string NormalizeLibrary(string library)
    {
        string name = Path.GetFileName(library.Replace('\\', '/')).ToLowerInvariant();
        return name.EndsWith(".dll", StringComparison.Ordinal) ? name[..^4] : name;
    }

    private static readonly HashSet<string> s_windowsLibraries = new(StringComparer.Ordinal)
    {
        "user32", "gdi32", "gdi32full", "kernel32", "kernelbase", "ntdll", "advapi32", "shell32", "shlwapi", "shcore", "comctl32", "comdlg32",
        "ole32", "oleaut32", "oleacc", "olepro32", "dwmapi", "uxtheme", "imm32", "winmm", "gdiplus", "msvcrt", "ucrtbase", "version",
        "winspool.drv", "wininet", "winhttp", "urlmon", "ws2_32", "wsock32", "psapi", "setupapi", "netapi32", "secur32", "crypt32", "cryptui",
        "wtsapi32", "powrprof", "mpr", "hhctrl.ocx", "propsys", "userenv", "dbghelp", "iphlpapi", "wintrust", "msimg32", "usp10", "riched20",
        "riched32", "msftedit", "opengl32", "glu32", "avifil32", "msvfw32", "d3d9", "d3d11", "d2d1", "dwrite", "dxgi", "mscoree", "credui",
        "rstrtmgr", "pdh", "uiautomationcore", "msi", "cfgmgr32", "hid", "bcrypt", "ncrypt", "wer", "dnsapi", "rpcrt4", "mapi32", "odbc32",
        "user", "gdi", "kernel", "shfolder", "sensapi", "rasapi32", "winscard", "wlanapi", "bthprops.cpl", "comsvcs", "atl", "mscms",
        "windowscodecs", "mfplat", "mf", "avrt", "dsound", "dinput8", "xinput1_4", "xinput9_1_0", "ntoskrnl", "wevtapi", "virtdisk",
        "magnification", "dcomp", "twain_32", "wiaaut", "inetcomm", "icmp", "activeds", "ntdsapi", "authz", "aclui", "esent", "fltlib",
        "tapi32", "winusb", "newdev", "shdocvw", "mshtml", "ieframe", "msctf", "input", "sxs", "clr", "mscorwks", "fusion", "coredll",
    };

    /// <summary>True for a library that only Windows has (user32, gdi32, the api-ms-win-* sets...).</summary>
    public static bool IsWindowsLibrary(string library)
    {
        string name = NormalizeLibrary(library);
        return s_windowsLibraries.Contains(name)
            || name.StartsWith("api-ms-win-", StringComparison.Ordinal)
            || name.StartsWith("ext-ms-win-", StringComparison.Ordinal);
    }
}
