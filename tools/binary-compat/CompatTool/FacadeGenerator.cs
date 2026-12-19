using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

namespace WinFormsNT.BinaryCompat;

/// <summary>
///  Writes the facades of the binary compatibility layer: for every assembly of Microsoft's Windows Desktop reference
///  pack (the Windows Forms part) that WinForms-NT does not provide under the same name, an assembly of that name that
///  only forwards types to where WinForms-NT, SDM or the .NET runtime define them. The type lists come from the
///  reference assemblies of every target framework given, so a facade serves applications compiled for any of them.
/// </summary>
internal static class FacadeGenerator
{
    /// <summary>The WPF part of the Windows Desktop framework: not provided.</summary>
    public static readonly string[] WpfAssemblies =
    [
        "PresentationCore", "PresentationFramework", "PresentationFramework.Aero", "PresentationFramework.Aero2",
        "PresentationFramework.AeroLite", "PresentationFramework.Classic", "PresentationFramework.Luna",
        "PresentationFramework.Royale", "PresentationFramework.Fluent", "PresentationUI", "ReachFramework",
        "System.Printing", "System.Windows.Controls.Ribbon", "System.Windows.Input.Manipulations",
        "System.Windows.Presentation", "System.Xaml", "UIAutomationClient", "UIAutomationClientSideProviders",
        "UIAutomationProvider", "UIAutomationTypes", "WindowsBase", "WindowsFormsIntegration", "DirectWriteForwarder",
        "System.Windows.Primitives",
    ];

    public static bool IsWpf(string assemblyName) => WpfAssemblies.Contains(assemblyName, StringComparer.OrdinalIgnoreCase);

    public sealed record Result(string Assembly, int Forwarded, List<string> Missing, Dictionary<string, int> Targets);

    public static List<Result> Generate(
        IReadOnlyList<string> referenceDirectories,
        string implementationDirectory,
        string frameworkDirectory,
        string outputDirectory,
        bool publicSign)
    {
        // Where the types really are: the compat directory (WinForms-NT, SDM, the real packages), then the runtime.
        var implementation = new Universe();
        implementation.AddDirectory(implementationDirectory);
        implementation.AddDirectory(frameworkDirectory);

        var references = referenceDirectories.Select(directory =>
        {
            var universe = new Universe();
            universe.AddDirectory(directory);
            return universe;
        }).ToList();

        var results = new List<Result>();
        Directory.CreateDirectory(outputDirectory);
        foreach (string name in references.SelectMany(u => u.Assemblies).Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.Ordinal))
        {
            if (IsWpf(name))
            {
                continue;
            }

            // A real assembly of that name (System.Windows.Forms itself, System.Configuration.ConfigurationManager from
            // its package...): nothing to forward. A previous run's facade is written again.
            if (implementation.Assembly(name) is { IsFacade: false })
            {
                continue;
            }

            var versions = references.Select(u => u.Assembly(name)).OfType<Asm>().ToList();
            Asm newest = versions.OrderByDescending(a => a.Version).First();
            var typeNames = new SortedSet<string>(StringComparer.Ordinal);
            foreach (Asm version in versions)
            {
                typeNames.UnionWith(version.Types.Keys.Where(t => !t.Contains('+')));
                typeNames.UnionWith(version.Forwards.Keys.Where(t => !t.Contains('+')));
            }

            var forwards = new List<(string TypeName, Asm Target)>();
            var missing = new List<string>();
            foreach (string typeName in typeNames)
            {
                Asm? target = implementation.FindAssemblyOf(typeName);
                if (target is null)
                {
                    missing.Add(typeName);
                }
                else
                {
                    forwards.Add((typeName, target));
                }
            }

            string path = Path.Combine(outputDirectory, name + ".dll");
            Write(path, name, newest.Version, publicSign ? newest.PublicKey : [], forwards);
            results.Add(new Result(
                name,
                forwards.Count,
                missing,
                forwards.GroupBy(f => f.Target.Name).ToDictionary(g => g.Key, g => g.Count())));
        }

        return results;
    }

    private static void Write(string path, string name, Version version, byte[] publicKey, List<(string TypeName, Asm Target)> forwards)
    {
        var metadata = new MetadataBuilder();
        metadata.AddAssembly(
            metadata.GetOrAddString(name),
            version,
            default,
            publicKey.Length > 0 ? metadata.GetOrAddBlob(publicKey) : default,
            publicKey.Length > 0 ? AssemblyFlags.PublicKey : 0,
            AssemblyHashAlgorithm.Sha1);

        // A deterministic module version id: the same facade for the same content.
        var identity = new StringBuilder(name).Append('|').Append(version);
        foreach ((string typeName, Asm target) in forwards)
        {
            identity.Append('|').Append(typeName).Append('>').Append(target.Name);
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString()));
        metadata.AddModule(0, metadata.GetOrAddString(name + ".dll"), metadata.GetOrAddGuid(new Guid(hash.AsSpan(0, 16))), default, default);
        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));

        // The attributes that say what this assembly is: WinForms-NT's, not Microsoft's.
        AssemblyReferenceHandle runtime = metadata.AddAssemblyReference(
            metadata.GetOrAddString("System.Runtime"),
            new Version(10, 0, 0, 0),
            default,
            metadata.GetOrAddBlob(new byte[] { 0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a }),
            0,
            default);
        AddAttribute(metadata, runtime, "AssemblyCompanyAttribute", "WinForms-NT");
        AddAttribute(metadata, runtime, "AssemblyProductAttribute", "WinForms-NT binary compatibility facade");
        AddAttribute(metadata, runtime, "AssemblyDescriptionAttribute",
            $"Type forwards from the assembly name {name} to WinForms-NT and System.Drawing.Managed (docs/BINARY-COMPAT.md). "
            + "Generated by tools/binary-compat/CompatTool. This is not Microsoft's assembly and contains no Microsoft code.");

        var targets = new Dictionary<string, AssemblyReferenceHandle>(StringComparer.Ordinal);
        foreach ((string typeName, Asm target) in forwards)
        {
            if (!targets.TryGetValue(target.Name, out AssemblyReferenceHandle reference))
            {
                byte[] token = target.PublicKeyToken;
                targets[target.Name] = reference = metadata.AddAssemblyReference(
                    metadata.GetOrAddString(target.Name),
                    target.Version,
                    default,
                    token.Length > 0 ? metadata.GetOrAddBlob(token) : default,
                    0,
                    default);
            }

            int dot = typeName.LastIndexOf('.');
            ExportedTypeHandle exported = metadata.AddExportedType(
                TypeAttributes.NotPublic | (TypeAttributes)0x00200000, // forwarder
                dot < 0 ? default : metadata.GetOrAddString(typeName[..dot]),
                metadata.GetOrAddString(typeName[(dot + 1)..]),
                reference,
                0);

            // The nested types, as a compiler writes them: each one under its declaring type's row.
            var rows = new Dictionary<string, ExportedTypeHandle>(StringComparer.Ordinal) { [typeName] = exported };
            foreach (string nested in target.Types.Keys.Where(t => t.StartsWith(typeName + "+", StringComparison.Ordinal)).OrderBy(t => t.Length).ThenBy(t => t, StringComparer.Ordinal))
            {
                int plus = nested.LastIndexOf('+');
                if (rows.TryGetValue(nested[..plus], out ExportedTypeHandle parent))
                {
                    rows[nested] = metadata.AddExportedType(TypeAttributes.NestedPublic, default, metadata.GetOrAddString(nested[(plus + 1)..]), parent, 0);
                }
            }
        }

        bool signed = publicKey.Length > 0;
        var builder = new ManagedPEBuilder(
            new PEHeaderBuilder(imageCharacteristics: Characteristics.ExecutableImage | Characteristics.Dll),
            new MetadataRootBuilder(metadata),
            new BlobBuilder(),
            // Public signing: the public key and the "signed" flag, and a signature of zeros. No private key exists here.
            strongNameSignatureSize: signed ? 256 : 0,
            flags: CorFlags.ILOnly | (signed ? CorFlags.StrongNameSigned : 0),
            deterministicIdProvider: content => new BlobContentId(new Guid(hash.AsSpan(0, 16)), BitConverter.ToUInt32(hash, 16) | 0x80000000));
        var image = new BlobBuilder();
        builder.Serialize(image);
        using FileStream stream = File.Create(path);
        image.WriteContentTo(stream);
    }

    private static void AddAttribute(MetadataBuilder metadata, AssemblyReferenceHandle runtime, string attribute, string value)
    {
        TypeReferenceHandle type = metadata.AddTypeReference(runtime, metadata.GetOrAddString("System.Reflection"), metadata.GetOrAddString(attribute));

        // instance void .ctor(string)
        var signature = new BlobBuilder();
        new BlobEncoder(signature).MethodSignature(isInstanceMethod: true).Parameters(1, returnType => returnType.Void(), parameters => parameters.AddParameter().Type().String());
        MemberReferenceHandle constructor = metadata.AddMemberReference(type, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));

        var blob = new BlobBuilder();
        new BlobEncoder(blob).CustomAttributeSignature(fixedArguments => fixedArguments.AddArgument().Scalar().Constant(value), namedArguments => namedArguments.Count(0));
        metadata.AddCustomAttribute(EntityHandle.AssemblyDefinition, constructor, metadata.GetOrAddBlob(blob));
    }
}
