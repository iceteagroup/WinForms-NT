using System.Reflection.Metadata;

namespace WinFormsNT.BinaryCompat;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            return Usage();
        }

        var options = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var positional = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                string key = args[i][2..];
                if (!options.TryGetValue(key, out List<string>? values))
                {
                    options[key] = values = [];
                }

                if (key is not "public-sign" && i + 1 < args.Length)
                {
                    values.Add(args[++i]);
                }
            }
            else
            {
                positional.Add(args[i]);
            }
        }

        string? One(string key) => options.TryGetValue(key, out List<string>? values) && values.Count > 0 ? values[^1] : null;
        string framework = One("framework") ?? Path.GetDirectoryName(typeof(object).Assembly.Location)!;

        switch (args[0])
        {
            case "facades":
            {
                if (!options.TryGetValue("ref", out List<string>? references) || One("impl") is not { } impl)
                {
                    return Usage();
                }

                var results = FacadeGenerator.Generate(references, impl, framework, One("out") ?? impl, options.ContainsKey("public-sign"));
                using TextWriter report = One("report") is { } reportPath ? new StreamWriter(reportPath) : Console.Out;
                foreach (FacadeGenerator.Result result in results)
                {
                    string targets = string.Join(", ", result.Targets.OrderByDescending(t => t.Value).Select(t => $"{t.Value} to {t.Key}"));
                    report.WriteLine($"{result.Assembly}: {result.Forwarded} types forwarded ({targets}), {result.Missing.Count} missing");
                    foreach (string missing in result.Missing)
                    {
                        report.WriteLine("  missing  " + missing);
                    }
                }

                return 0;
            }

            case "apidiff":
            {
                if (One("ref") is not { } reference || One("impl") is not { } impl || One("out") is not { } output)
                {
                    return Usage();
                }

                var implementation = new Universe();
                implementation.AddDirectory(impl);
                implementation.AddDirectory(framework);
                var references = new Universe();
                references.AddDirectory(reference);
                var diff = new ApiDiff(implementation, references);
                foreach (Asm asm in references.Assemblies.OrderBy(a => a.Name, StringComparer.Ordinal))
                {
                    if (!FacadeGenerator.IsWpf(asm.Name))
                    {
                        diff.Compare(asm);
                    }
                }

                string tfm = One("tfm") ?? Path.GetFileName(reference.TrimEnd('/', '\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
                File.WriteAllText(output, diff.Report(
                    tfm,
                    One("pack") ?? "Microsoft.WindowsDesktop.App.Ref",
                    references.Assemblies.Select(a => a.Name).Where(FacadeGenerator.IsWpf).OrderBy(n => n, StringComparer.Ordinal)));
                foreach ((string assembly, ApiDiff.AssemblyCounts counts) in diff.Counts)
                {
                    if (counts.Types == 0)
                    {
                        continue;
                    }

                    var diffs = diff.Diffs.Where(d => d.Assembly == assembly).ToList();
                    Console.WriteLine($"{tfm} {assembly}: {counts.Types} types ({diffs.Count(d => d.Category == "type")} missing), {counts.Members} members "
                        + $"({counts.MembersOfMissingTypes} in missing types, {diffs.Count(d => d.Category == "missing")} missing, {diffs.Count(d => d.Category == "signature")} other signature)");
                }

                return 0;
            }

            case "appcheck":
            {
                if (One("impl") is not { } impl || positional.Count == 0)
                {
                    return Usage();
                }

                var implementation = new Universe();
                implementation.AddDirectory(impl);
                implementation.AddDirectory(framework);

                // In scope: the assemblies of the compat directory (WinForms-NT, SDM, facades, packages), not the runtime's.
                var scope = new HashSet<string>(
                    Directory.GetFiles(impl, "*.dll").Select(Path.GetFileNameWithoutExtension)!,
                    StringComparer.OrdinalIgnoreCase);
                var files = positional.SelectMany(p => Directory.Exists(p) ? Directory.GetFiles(p, "*.dll") : [p])
                    .Where(f => !scope.Contains(Path.GetFileNameWithoutExtension(f)));
                int problems = AppCheck.Run(files, implementation, scope.Contains, Console.Out);
                return problems == 0 ? 0 : 2;
            }

            case "refs":
            {
                foreach (string path in positional)
                {
                    var asm = new Asm(path);
                    Console.WriteLine($"{asm.Name}, Version={asm.Version}, PublicKeyToken={(asm.PublicKey.Length == 0 ? "null" : Text.Hex(asm.PublicKeyToken))}");
                    foreach (AssemblyReferenceHandle handle in asm.Md.AssemblyReferences)
                    {
                        AssemblyReference reference = asm.Md.GetAssemblyReference(handle);
                        byte[] token = asm.Md.GetBlobBytes(reference.PublicKeyOrToken);
                        Console.WriteLine($"  -> {asm.Md.GetString(reference.Name)}, Version={reference.Version}, PublicKeyToken={(token.Length == 0 ? "null" : Text.Hex(token))}");
                    }
                }

                return 0;
            }

            case "types":
            {
                foreach (string path in positional)
                {
                    var asm = new Asm(path);
                    Console.WriteLine($"{asm.Name} {asm.Version}: {asm.Types.Count} types, {asm.Forwards.Count} forwards");
                    foreach (string type in asm.Types.Keys.OrderBy(t => t, StringComparer.Ordinal))
                    {
                        Console.WriteLine("  " + type);
                    }

                    foreach (var forward in asm.Forwards.OrderBy(t => t.Key, StringComparer.Ordinal))
                    {
                        Console.WriteLine($"  {forward.Key} -> {forward.Value}");
                    }
                }

                return 0;
            }

            case "api":
            {
                foreach (string path in positional)
                {
                    var asm = new Asm(path);
                    foreach (var entry in asm.Types.OrderBy(t => t.Key, StringComparer.Ordinal))
                    {
                        TypeModel type = asm.Model(entry.Value);
                        string flags = (type.IsAbstract ? "abstract " : "") + (type.IsSealed ? "sealed " : "");
                        Console.WriteLine($"{flags}{type.Kind.ToString().ToLowerInvariant()} {type.FullName} : {type.Base}{string.Concat(type.Interfaces.Select(i => ", " + i))}");
                        foreach (Member member in type.Members)
                        {
                            string modifiers = (member.IsPublic ? "public " : "protected ") + (member.IsAbstract ? "abstract " : member.IsOverridable ? "virtual " : "");
                            Console.WriteLine($"    {modifiers}{member.Display}{(member.Constant is null ? "" : " = " + member.Constant)}");
                        }
                    }
                }

                return 0;
            }

            default:
                return Usage();
        }
    }

    private static int Usage()
    {
        Console.Error.WriteLine("""
            compat-tool facades  --ref <refdir> [--ref <refdir>...] --impl <compatdir> [--out <dir>] [--framework <dir>] [--public-sign] [--report <file>]
            compat-tool apidiff  --ref <refdir> --impl <compatdir> --out <report.md> [--tfm net8.0] [--pack <text>] [--framework <dir>]
            compat-tool appcheck --impl <compatdir> [--framework <dir>] <App.dll or folder>...
            compat-tool refs     <assembly>...
            compat-tool types    <assembly>...
            compat-tool api      <assembly>...
            """);
        return 1;
    }
}
