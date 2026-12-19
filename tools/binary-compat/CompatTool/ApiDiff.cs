using System.Reflection.Metadata;
using System.Text;

namespace WinFormsNT.BinaryCompat;

/// <summary>
///  Compares the public and protected API of Microsoft's reference assemblies with what the compat directory
///  (WinForms-NT, SDM, the facades) provides, as the runtime binds it: types by full name wherever a facade forwards
///  them, methods and fields by name and exact signature (return type, parameter types, custom modifiers, static),
///  looked up through the base types.
/// </summary>
internal sealed class ApiDiff
{
    public sealed record Diff(string Assembly, string Namespace, string Type, string Category, string Text);

    public sealed class AssemblyCounts
    {
        public int Types;
        public int Members;
        public int MembersOfMissingTypes;
    }

    private readonly Universe _implementation;
    private readonly Universe _references;

    public ApiDiff(Universe implementation, Universe references)
    {
        _implementation = implementation;
        _references = references;
    }

    public List<Diff> Diffs { get; } = [];
    public SortedDictionary<string, AssemblyCounts> Counts { get; } = new(StringComparer.Ordinal);
    public Dictionary<(string Assembly, string Namespace), AssemblyCounts> NamespaceCounts { get; } = [];

    /// <summary>The categories that break a compiled application (the others are informative).</summary>
    public static readonly string[] Categories =
    [
        "type", "kind", "base", "interface", "sealed", "abstract", "missing", "signature", "access", "virtual", "value", "const",
    ];

    public static string Describe(string category) => category switch
    {
        "type" => "type missing",
        "kind" => "class/struct/interface/enum differs",
        "base" => "base type differs",
        "interface" => "interface not implemented",
        "sealed" => "sealed here, inheritable there",
        "abstract" => "abstract here, concrete there",
        "missing" => "member missing",
        "signature" => "member has another signature",
        "access" => "protected here, public there",
        "virtual" => "not virtual here",
        "value" => "constant has another value",
        "const" => "constant missing (compile time only)",
        _ => category,
    };

    public void Compare(Asm reference)
    {
        var counts = new AssemblyCounts();
        Counts[reference.Name] = counts;
        foreach ((string fullName, TypeDefinitionHandle handle) in reference.Types.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            TypeModel expected = reference.Model(handle);
            if (!NamespaceCounts.TryGetValue((reference.Name, expected.Namespace), out AssemblyCounts? namespaceCounts))
            {
                NamespaceCounts[(reference.Name, expected.Namespace)] = namespaceCounts = new AssemblyCounts();
            }

            int members = expected.Members.Count(m => !m.IsLiteral);
            counts.Types++;
            counts.Members += members;
            namespaceCounts.Types++;
            namespaceCounts.Members += members;

            TypeModel? actual = _implementation.Find(fullName);
            if (actual is null)
            {
                // A nested type of a missing type is not listed again.
                if (!fullName.Contains('+') || _implementation.Find(fullName[..fullName.LastIndexOf('+')]) is not null)
                {
                    Add(expected, "type", $"{expected.Kind.ToString().ToLowerInvariant()}, {members} members");
                }

                counts.MembersOfMissingTypes += members;
                namespaceCounts.MembersOfMissingTypes += members;
                continue;
            }

            CompareType(expected, actual);
        }
    }

    private void Add(TypeModel type, string category, string text)
        => Diffs.Add(new Diff(type.Asm.Name, type.Namespace, type.FullName, category, text));

    private void CompareType(TypeModel expected, TypeModel actual)
    {
        if (expected.Kind != actual.Kind)
        {
            Add(expected, "kind", $"{expected.Kind} there, {actual.Kind} here");
            return;
        }

        if (expected.Kind == TypeKind.Enum && expected.EnumType != actual.EnumType)
        {
            Add(expected, "kind", $"enum of {expected.EnumType} there, of {actual.EnumType} here");
        }

        if (!expected.IsSealed && actual.IsSealed)
        {
            Add(expected, "sealed", "");
        }

        if (!expected.IsAbstract && actual.IsAbstract)
        {
            Add(expected, "abstract", "");
        }

        var hierarchy = _implementation.Hierarchy(actual, withInterfaces: true).ToList();
        if (expected.Kind == TypeKind.Class && expected.Base is not null and not "object")
        {
            string expectedBase = TypeModel.DefinitionName(expected.Base);
            if (!hierarchy.Any(t => t.Kind != TypeKind.Interface && t.FullName == expectedBase)
                && !hierarchy.Any(t => t.Base is not null && TypeModel.DefinitionName(t.Base) == expectedBase))
            {
                Add(expected, "base", $"{expected.Base} there, {actual.Base} here");
            }
        }

        var interfaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (TypeModel type in hierarchy)
        {
            if (type.Kind == TypeKind.Interface)
            {
                interfaces.Add(type.FullName);
            }

            foreach (string name in type.Interfaces)
            {
                interfaces.Add(TypeModel.DefinitionName(name));
            }
        }

        foreach (string name in expected.Interfaces)
        {
            // Reference assemblies keep the internal interfaces of public types (Windows.Win32...IAccessible.Interface):
            // an application cannot name them.
            if (_references.Find(name) is null && _implementation.Find(name) is null)
            {
                continue;
            }

            if (!interfaces.Contains(TypeModel.DefinitionName(name)))
            {
                Add(expected, "interface", name);
            }
        }

        // The members the runtime finds from this type: its own, its base types' and, for an interface, its interfaces'.
        ILookup<string, (Member Member, bool Own)> candidates = _implementation
            .Hierarchy(actual, withInterfaces: false)
            .SelectMany(t => t.Members.Select(m => (Member: m, Own: ReferenceEquals(t, actual))))
            .ToLookup(m => m.Member.Name, StringComparer.Ordinal);

        foreach (Member member in expected.Members)
        {
            var named = candidates[member.Name]
                .Where(c => c.Member.Kind == member.Kind && (c.Own || member.Name is not (".ctor" or ".cctor")))
                .Select(c => c.Member)
                .ToList();
            if (named.Count == 0)
            {
                Add(expected, member.IsLiteral ? "const" : "missing", member.Display);
                continue;
            }

            Member? match = named.FirstOrDefault(c => c.Signature == member.Signature);
            if (match is null)
            {
                if (member.IsLiteral)
                {
                    Add(expected, "const", member.Display);
                    continue;
                }

                // A literal there can be a static readonly field here and the reverse: only the type matters then.
                string have = string.Join(" | ", named.Select(c => c.Display).Distinct().Take(3));
                Add(expected, "signature", $"{member.Display}  [here: {have}]");
                continue;
            }

            if (member.IsPublic && !match.IsPublic)
            {
                Add(expected, "access", member.Display);
            }

            if (member.IsOverridable && !match.IsOverridable && !actual.IsSealed)
            {
                Add(expected, "virtual", member.Display);
            }

            if (member.IsLiteral && match.Constant is not null && member.Constant != match.Constant)
            {
                Add(expected, "value", $"{member.Display} = {member.Constant} there, {match.Constant} here");
            }
        }
    }

    public static bool Breaks(string category) => category != "const";

    /// <summary>The Markdown report: counts per assembly and namespace, then every difference in a compact form.</summary>
    public string Report(string targetFramework, string referencePack, IEnumerable<string> notProvided)
    {
        var text = new StringBuilder();
        text.AppendLine($"# API diff: {targetFramework}");
        text.AppendLine();
        text.AppendLine($"Generated by `tools/binary-compat/apidiff.sh` (tools/binary-compat/CompatTool, `apidiff`). Reference: {referencePack}.");
        text.AppendLine("Compared with: the compat directory of `winforms-nt` (WinForms-NT's System.Windows.Forms, System.Drawing.Managed,");
        text.AppendLine("the facades and the real packages) and the .NET 10 runtime. See [docs/BINARY-COMPAT.md](../BINARY-COMPAT.md).");
        text.AppendLine();
        text.AppendLine("What is compared is what the runtime binds when it loads a compiled application: every public and protected type");
        text.AppendLine("(by full name, wherever a facade forwards it), method (constructors, property and event accessors and operators");
        text.AppendLine("included) and field, by name and exact signature. Properties and events are not bound by the runtime; their accessors");
        text.AppendLine("are. Constants are compiled into the application: a missing one does not break a binary and is counted apart.");
        text.AppendLine();

        var byAssembly = Diffs.GroupBy(d => d.Assembly).ToDictionary(g => g.Key, g => g.ToList());
        int Count(string assembly, params string[] categories)
            => byAssembly.TryGetValue(assembly, out List<Diff>? list) ? list.Count(d => categories.Contains(d.Category)) : 0;

        text.AppendLine("## Summary");
        text.AppendLine();
        text.AppendLine("| Assembly | Types | Missing types | Members | In missing types | Missing | Other signature | Type shape | Not virtual / less accessible | Constant value | Compatible members |");
        text.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        int totalTypes = 0, totalMissingTypes = 0, totalMembers = 0, totalInMissing = 0, totalMissing = 0, totalSignature = 0;
        foreach ((string assembly, AssemblyCounts counts) in Counts)
        {
            if (counts.Types == 0)
            {
                continue;
            }

            int missingTypes = Diffs.Count(d => d.Assembly == assembly && d.Category == "type") + NestedMissing(assembly);
            int missing = Count(assembly, "missing");
            int signature = Count(assembly, "signature");
            int broken = counts.MembersOfMissingTypes + missing + signature;
            text.AppendLine($"| {assembly} | {counts.Types} | {missingTypes} | {counts.Members} | {counts.MembersOfMissingTypes} | {missing} | {signature} | {Count(assembly, "kind", "base", "interface", "sealed", "abstract")} | {Count(assembly, "virtual", "access")} | {Count(assembly, "value")} | {Percent(counts.Members - broken, counts.Members)} |");
            totalTypes += counts.Types;
            totalMissingTypes += missingTypes;
            totalMembers += counts.Members;
            totalInMissing += counts.MembersOfMissingTypes;
            totalMissing += missing;
            totalSignature += signature;
        }

        text.AppendLine($"| **Total** | {totalTypes} | {totalMissingTypes} | {totalMembers} | {totalInMissing} | {totalMissing} | {totalSignature} | | | | {Percent(totalMembers - totalInMissing - totalMissing - totalSignature, totalMembers)} |");
        text.AppendLine();
        text.AppendLine("Members: methods and non-constant fields. \"In missing types\": the members of the missing types (not listed one by one below).");
        text.AppendLine("\"Type shape\": another kind (class, struct, interface, enum), base type, a missing interface, sealed or abstract here only.");
        text.AppendLine();

        string[] absent = notProvided.ToArray();
        if (absent.Length > 0)
        {
            text.AppendLine("Not provided at all (the WPF part of the Windows Desktop framework): " + string.Join(", ", absent) + ".");
            text.AppendLine();
        }

        text.AppendLine("## By namespace");
        text.AppendLine();
        text.AppendLine("| Assembly | Namespace | Types | Missing types | Members | In missing types | Missing | Other signature |");
        text.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|");
        foreach (var entry in NamespaceCounts.OrderBy(e => e.Key.Assembly, StringComparer.Ordinal).ThenBy(e => e.Key.Namespace, StringComparer.Ordinal))
        {
            var diffs = Diffs.Where(d => d.Assembly == entry.Key.Assembly && d.Namespace == entry.Key.Namespace).ToList();
            int missingTypes = diffs.Count(d => d.Category == "type");
            int missing = diffs.Count(d => d.Category == "missing");
            int signature = diffs.Count(d => d.Category == "signature");
            if (missingTypes + missing + signature == 0)
            {
                continue;
            }

            text.AppendLine($"| {entry.Key.Assembly} | {entry.Key.Namespace} | {entry.Value.Types} | {missingTypes} | {entry.Value.Members} | {entry.Value.MembersOfMissingTypes} | {missing} | {signature} |");
        }

        text.AppendLine();
        text.AppendLine("Namespaces without a difference are not listed.");
        text.AppendLine();
        text.AppendLine("## Differences");
        text.AppendLine();
        text.AppendLine("Signatures are written as the metadata has them: `!0` is the first generic parameter of the type, `!!0` of the method,");
        text.AppendLine("`T&` a `ref`/`out`/`in` parameter. Property accessors are `get_Name`/`set_Name`, event accessors `add_Name`/`remove_Name`.");
        text.AppendLine();

        foreach ((string assembly, List<Diff> diffs) in byAssembly.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            text.AppendLine($"### {assembly}");
            text.AppendLine();
            var types = diffs.Where(d => d.Category == "type").ToList();
            if (types.Count > 0)
            {
                text.AppendLine($"**Missing types ({types.Count})**");
                text.AppendLine();
                foreach (var group in types.GroupBy(d => d.Namespace).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    text.AppendLine($"- `{group.Key}`: " + string.Join(", ", group.Select(d => $"{Short(d.Type, d.Namespace)} ({d.Text})")));
                }

                text.AppendLine();
            }

            foreach (string category in Categories.Where(c => c != "type"))
            {
                var list = diffs.Where(d => d.Category == category).ToList();
                if (list.Count == 0)
                {
                    continue;
                }

                text.AppendLine($"**{char.ToUpperInvariant(Describe(category)[0])}{Describe(category)[1..]} ({list.Count})**");
                text.AppendLine();
                foreach (var group in list.GroupBy(d => d.Type).OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    string members = string.Join("; ", group.Select(d => d.Text).Where(t => t.Length > 0));
                    text.AppendLine(members.Length > 0 ? $"- `{group.Key}`: {Escape(members)}" : $"- `{group.Key}`");
                }

                text.AppendLine();
            }
        }

        return text.ToString();
    }

    private int NestedMissing(string assembly) => 0;

    private static string Percent(int part, int whole) => whole == 0 ? "" : (100.0 * part / whole).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " %";

    private static string Short(string type, string ns) => ns.Length > 0 && type.StartsWith(ns + ".", StringComparison.Ordinal) ? type[(ns.Length + 1)..] : type;

    private static string Escape(string text) => text.Replace("<", "\\<").Replace("|", "\\|").Replace("*", "\\*").Replace("`", "\\`");
}

/// <summary>
///  What a compiled application needs: every type and member reference of its assemblies into the Windows Desktop
///  assemblies, checked against the compat directory. The static counterpart of winforms-nt --log-missing.
/// </summary>
internal static class AppCheck
{
    /// <summary>The references of one assembly into the assemblies in scope, and those that are missing.</summary>
    public sealed record Result(string Assembly, int Types, int Members, SortedSet<string> MissingTypes, SortedSet<string> MissingMembers);

    public static Result Analyze(Asm asm, Universe implementation, Func<string, bool> inScope)
    {
        MetadataReader md = asm.Md;
        var names = new SignatureNames(asm);
        var missingTypes = new SortedSet<string>(StringComparer.Ordinal);
        var missingMembers = new SortedSet<string>(StringComparer.Ordinal);
        int typeCount = 0, memberCount = 0;

        foreach (TypeReferenceHandle handle in md.TypeReferences)
        {
            string? scope = asm.Scope(handle);
            if (scope is null || !inScope(scope))
            {
                continue;
            }

            typeCount++;
            string name = asm.FullName(handle);
            if (implementation.Find(name) is null)
            {
                missingTypes.Add($"[{scope}] {name}");
            }
        }

        foreach (MemberReferenceHandle handle in md.MemberReferences)
        {
            MemberReference member = md.GetMemberReference(handle);
            string? scope = ScopeOf(asm, member.Parent);
            if (scope is null || !inScope(scope))
            {
                continue;
            }

            memberCount++;
            string typeName = TypeModel.DefinitionName(names.TypeName(member.Parent));
            TypeModel? type = implementation.Find(typeName);
            if (type is null)
            {
                continue; // reported as a missing type
            }

            string name = md.GetString(member.Name);
            string signature;
            bool isField = member.GetKind() == MemberReferenceKind.Field;
            if (isField)
            {
                signature = member.DecodeFieldSignature(names, null) + " " + name;
            }
            else
            {
                MethodSignature<string> method = member.DecodeMethodSignature(names, null);
                signature = (method.Header.IsInstance ? "" : "static ")
                    + method.ReturnType + " " + name + (method.GenericParameterCount > 0 ? "<" + method.GenericParameterCount + ">" : "")
                    + "(" + string.Join(", ", method.ParameterTypes) + ")";
            }

            bool isArray = typeName.EndsWith(']');
            bool found = isArray || implementation
                .Hierarchy(type, withInterfaces: false)
                .Where(t => name != ".ctor" || ReferenceEquals(t, type))
                .SelectMany(t => t.Members)
                .Any(m => m.Name == name && (m.Signature == signature || isField && m.Signature == "static " + signature));
            if (!found)
            {
                missingMembers.Add($"{typeName}: {signature}");
            }
        }

        return new Result(asm.Name, typeCount, memberCount, missingTypes, missingMembers);
    }

    public static int Run(IEnumerable<string> applicationAssemblies, Universe implementation, Func<string, bool> inScope, TextWriter output)
    {
        int problems = 0;
        foreach (string path in applicationAssemblies)
        {
            Asm asm;
            try
            {
                asm = new Asm(path);
            }
            catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException)
            {
                continue;
            }

            Result result = Analyze(asm, implementation, inScope);
            if (result.Types + result.Members == 0)
            {
                continue;
            }

            output.WriteLine($"{asm.Name}: {result.Types} types and {result.Members} members of the Windows Desktop assemblies referenced; {result.MissingTypes.Count} types and {result.MissingMembers.Count} members missing");
            foreach (string type in result.MissingTypes)
            {
                output.WriteLine("  type    " + type);
            }

            foreach (string member in result.MissingMembers)
            {
                output.WriteLine("  member  " + member);
            }

            problems += result.MissingTypes.Count + result.MissingMembers.Count;
        }

        return problems;
    }

    private static string? ScopeOf(Asm asm, EntityHandle parent)
    {
        switch (parent.Kind)
        {
            case HandleKind.TypeReference:
                return asm.Scope((TypeReferenceHandle)parent);
            case HandleKind.TypeSpecification:
                // The generic type definition or array element type decides; a scan of the blob for the first type
                // reference is enough here.
                BlobReader reader = asm.Md.GetBlobReader(asm.Md.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);
                while (reader.RemainingBytes > 0)
                {
                    SignatureTypeCode code = reader.ReadSignatureTypeCode();
                    if (code == SignatureTypeCode.TypeHandle)
                    {
                        EntityHandle handle = reader.ReadTypeHandle();
                        return handle.Kind == HandleKind.TypeReference ? asm.Scope((TypeReferenceHandle)handle) : null;
                    }

                    if (code is not (SignatureTypeCode.GenericTypeInstance or SignatureTypeCode.SZArray or SignatureTypeCode.Pointer or SignatureTypeCode.ByReference))
                    {
                        return null;
                    }
                }

                return null;
            default:
                return null;
        }
    }
}
