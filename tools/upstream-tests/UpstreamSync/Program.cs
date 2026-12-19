// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

// Generates the upstream test sources of tests/System.Windows.Forms.UpstreamTests from a dotnet/winforms checkout
// and maintains the exclusion list. See docs/HARDENING.md.
//
//   UpstreamSync generate <project dir> <upstream root>
//       Copies every file of upstream-files.txt (relative to <upstream root>/src) to <project dir>/Upstream and wraps
//       the members listed in exclusions.txt in "#if UPSTREAM_EXCLUDED" (the code is kept, not compiled).
//   UpstreamSync exclude-errors <project dir> <build log>
//       Adds the members that contain the compiler errors of the build log to exclusions.txt (category from the
//       error, see Categorize).
//   UpstreamSync exclude-tests <project dir> <file with failed test names> <category> <reason>
//       Adds the test methods (Namespace.Class.Method, one per line) to exclusions.txt.
//   UpstreamSync list <project dir>
//       Prints the test methods that are compiled (not excluded): file, type, method, attribute.

using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

internal static class Program
{
    private const string ExcludedSymbol = "UPSTREAM_EXCLUDED";

    private static readonly CSharpParseOptions s_parseOptions = CSharpParseOptions.Default
        .WithLanguageVersion(LanguageVersion.Preview)
        .WithPreprocessorSymbols("NET", "NETCOREAPP", "NET5_0_OR_GREATER", "NET6_0_OR_GREATER", "NET7_0_OR_GREATER",
            "NET8_0_OR_GREATER", "NET9_0_OR_GREATER", "NET10_0_OR_GREATER", "DEBUG");

    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: UpstreamSync generate|exclude-errors|exclude-tests|list <project dir> ...");
            return 2;
        }

        string project = Path.GetFullPath(args[1]);
        return args[0] switch
        {
            "generate" => Generate(project, args[2]),
            "exclude-errors" => ExcludeErrors(project, args[2]),
            "exclude-tests" => ExcludeTests(project, args[2], args[3], args[4]),
            "list" => List(project),
            "recategorize" => Recategorize(project),
            "stats" => Stats(project, args[2], args.Length > 3 ? args[3] : null),
            _ => 2
        };
    }

    // ---------------------------------------------------------------- exclusions file

    private sealed record Exclusion(string File, string Key, string Category, string Reason);

    private static string ExclusionsPath(string project) => Path.Combine(project, "exclusions.txt");

    private static List<Exclusion> ReadExclusions(string project)
    {
        List<Exclusion> list = [];
        string path = ExclusionsPath(project);
        if (!File.Exists(path))
        {
            return list;
        }

        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            string[] parts = line.Split('\t');
            string[] target = parts[0].Split("::");
            list.Add(new Exclusion(target[0], target[1], parts.Length > 1 ? parts[1] : "unknown", parts.Length > 2 ? parts[2] : ""));
        }

        return list;
    }

    private static void AppendExclusions(string project, IEnumerable<Exclusion> added)
    {
        using StreamWriter writer = File.AppendText(ExclusionsPath(project));
        foreach (Exclusion e in added)
        {
            writer.WriteLine($"{e.File}::{e.Key}\t{e.Category}\t{e.Reason}");
        }
    }

    private static IEnumerable<string> ReadFileList(string project)
        => File.ReadAllLines(Path.Combine(project, "upstream-files.txt"))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'));

    // ---------------------------------------------------------------- syntax helpers

    private static string? NameOf(MemberDeclarationSyntax member) => member switch
    {
        BaseTypeDeclarationSyntax t => t.Identifier.Text,
        DelegateDeclarationSyntax d => d.Identifier.Text,
        MethodDeclarationSyntax m => m.Identifier.Text,
        ConstructorDeclarationSyntax c => c.Modifiers.Any(SyntaxKind.StaticKeyword) ? ".cctor" : ".ctor",
        DestructorDeclarationSyntax => "Finalize",
        PropertyDeclarationSyntax p => p.Identifier.Text,
        EventDeclarationSyntax e => e.Identifier.Text,
        IndexerDeclarationSyntax => "this[]",
        BaseFieldDeclarationSyntax f => f.Declaration.Variables[0].Identifier.Text,
        OperatorDeclarationSyntax o => "op_" + o.OperatorToken.Text,
        ConversionOperatorDeclarationSyntax c => "op_" + c.ImplicitOrExplicitKeyword.Text,
        _ => null
    };

    /// <summary>The key of a member: the type path and the member name ("ButtonTests.Button_Ctor", "Outer.Inner").</summary>
    private static string KeyOf(MemberDeclarationSyntax member)
    {
        List<string> parts = [NameOf(member) ?? "?"];
        for (SyntaxNode? node = member.Parent; node is not null; node = node.Parent)
        {
            if (node is BaseTypeDeclarationSyntax type)
            {
                parts.Insert(0, type.Identifier.Text);
            }
        }

        return string.Join('.', parts);
    }

    private static bool IsMember(SyntaxNode node)
        => node is MemberDeclarationSyntax and not BaseNamespaceDeclarationSyntax and not GlobalStatementSyntax
            && NameOf((MemberDeclarationSyntax)node) is not null;

    private static IEnumerable<MemberDeclarationSyntax> Members(SyntaxNode root)
        => root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
            .OfType<MemberDeclarationSyntax>()
            .Where(IsMember);

    /// <summary>The member to exclude for an error at <paramref name="position"/>, or null (a using directive...).</summary>
    private static MemberDeclarationSyntax? MemberAt(SyntaxNode root, int position)
    {
        SyntaxToken token = root.FindToken(position);
        MemberDeclarationSyntax? member = token.Parent?.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault(IsMember);
        return member is null ? null : Wrappable(member);
    }

    /// <summary>Escalates to the enclosing member when the member shares its first or last line with other code.</summary>
    private static MemberDeclarationSyntax? Wrappable(MemberDeclarationSyntax member)
    {
        for (MemberDeclarationSyntax? m = member; m is not null; m = m.Parent?.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault(IsMember))
        {
            if (OwnsLines(m))
            {
                return m;
            }
        }

        return null;
    }

    private static bool OwnsLines(MemberDeclarationSyntax member)
    {
        SourceText text = member.SyntaxTree.GetText();
        TextLine first = text.Lines.GetLineFromPosition(member.SpanStart);
        TextLine last = text.Lines.GetLineFromPosition(member.Span.End);
        string before = text.ToString(TextSpan.FromBounds(first.Start, member.SpanStart));
        string after = text.ToString(TextSpan.FromBounds(member.Span.End, last.End)).Trim();
        return before.Trim().Length == 0 && (after.Length == 0 || after.StartsWith("//"));
    }

    private static SyntaxTree Parse(string text, string path) => CSharpSyntaxTree.ParseText(text, s_parseOptions, path);

    // ---------------------------------------------------------------- generate

    private static int Generate(string project, string upstreamRoot)
    {
        string output = Path.Combine(project, "Upstream");
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        List<Exclusion> exclusions = ReadExclusions(project);
        HashSet<Exclusion> used = [];
        string commit = File.Exists(Path.Combine(project, "upstream-commit.txt"))
            ? File.ReadAllText(Path.Combine(project, "upstream-commit.txt")).Trim()
            : "unknown";

        int files = 0, wrapped = 0;
        foreach (string file in ReadFileList(project))
        {
            string source = Path.Combine(upstreamRoot, "src", file);
            string text = File.ReadAllText(source);
            List<Exclusion> forFile = exclusions.Where(e => e.File == file).ToList();
            string result;

            Exclusion? whole = forFile.FirstOrDefault(e => e.Key == "*");
            if (whole is not null)
            {
                used.Add(whole);
                result = $"#if {ExcludedSymbol} // {whole.Category}: {whole.Reason}\n{text}\n#endif\n";
            }
            else
            {
                SyntaxTree tree = Parse(text, source);
                SourceText sourceText = tree.GetText();
                List<(int Start, int End, Exclusion Why)> regions = [];
                foreach (MemberDeclarationSyntax member in Members(tree.GetRoot()))
                {
                    string key = KeyOf(member);
                    Exclusion? exclusion = forFile.FirstOrDefault(e => e.Key == key);
                    if (exclusion is null)
                    {
                        continue;
                    }

                    used.Add(exclusion);
                    if (!OwnsLines(member))
                    {
                        Console.Error.WriteLine($"warning: {file}::{key} shares a line with other code, not excluded");
                        continue;
                    }

                    int start = sourceText.Lines.GetLineFromPosition(member.SpanStart).LineNumber;
                    int end = sourceText.Lines.GetLineFromPosition(member.Span.End).LineNumber;

                    // Nested exclusions (a member of an excluded type) are covered by the outer region.
                    if (regions.Any(r => r.Start <= start && r.End >= end))
                    {
                        continue;
                    }

                    regions.RemoveAll(r => r.Start >= start && r.End <= end);
                    regions.Add((start, end, exclusion));
                }

                List<string> lines = sourceText.Lines.Select(l => l.ToString()).ToList();
                foreach ((int start, int end, Exclusion why) in regions.OrderByDescending(r => r.Start))
                {
                    lines.Insert(end + 1, "#endif");
                    lines.Insert(start, $"#if {ExcludedSymbol} // {why.Category}: {why.Reason}");
                    wrapped++;
                }

                result = string.Join('\n', lines);
            }

            string header = $"// <auto-generated>\n// Generated by tools/upstream-tests from dotnet/winforms {commit}: src/{file}\n"
                + "// Do not edit: change upstream-files.txt or exclusions.txt and run tools/upstream-tests/sync.sh.\n// </auto-generated>\n";
            string target = Path.Combine(output, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, header + result.TrimStart('﻿'));
            files++;
        }

        foreach (Exclusion stale in exclusions.Except(used))
        {
            Console.Error.WriteLine($"warning: stale exclusion {stale.File}::{stale.Key}");
        }

        Console.WriteLine($"generated {files} files, {wrapped} excluded regions");
        return 0;
    }

    // ---------------------------------------------------------------- exclude-errors

    private static readonly Regex s_error = new(
        @"^(?<path>[^(]+)\((?<line>\d+),(?<col>\d+)\): error (?<code>[A-Z]+\d+): (?<msg>.*?)(?: \[[^\]]*\])?$",
        RegexOptions.Compiled);

    /// <summary>
    ///  The category of an excluded helper the error refers to ("The name 'ClickItem' does not exist": the test uses
    ///  a helper excluded before).
    /// </summary>
    private static string? Inherited(string message, List<Exclusion> exclusions)
    {
        Match name = Regex.Match(message, @"(?:The name|definition for|type or namespace name) '(?<name>[A-Za-z0-9_]+)");
        if (!name.Success)
        {
            return null;
        }

        string suffix = "." + name.Groups["name"].Value;
        Exclusion? helper = exclusions.FirstOrDefault(e => e.Key.EndsWith(suffix, StringComparison.Ordinal) || e.Key == name.Groups["name"].Value);
        return helper is null ? null : helper.Category is "api-difference" or "compile" ? "depends-on-excluded" : helper.Category;
    }

    private static string Categorize(string code, string message)
    {
        if (message.Contains("ActiveIssue"))
        {
            return "upstream-disabled";
        }

        // .NET 11 additions (WinForms-NT implements the .NET 10 API): visual styles modes, modern renderers.
        if (Regex.IsMatch(message, @"SystemVisualSettings|ModernControl|ModernCombo|VisualStylesMode|GlyphRenderer|Rendering\.|Rendering'|DarkMode|ModernAdapter|ModernButtonGroup|VisualStylesPadding|ScrollBarPadding|RoundedChrome|FocusBorderMetrics|BackColorAnimator|SemiBoldFamily|ModernDropDown|ImmersiveDarkMode|AnimationManager|AnimatedControl|ToggleSwitch|FormRevealMode|FormScreenCaptureMode|ScreenCaptureMode"))
        {
            return "net11-api";
        }

        if (Regex.IsMatch(message, @"Uia|UIA_|IRawElementProvider|AccessibleObject|UiaCore|Automation|IAccessible|AccessibilityObject|ProviderOptions|UIA\b|FirstPageButton|LastPageButton|AnnounceColumnHeader"))
        {
            return "uia";
        }

        if (Regex.IsMatch(message, @"\bHWND\b|\bLRESULT\b|\bWPARAM\b|\bLPARAM\b|PInvoke|\bWM_|\bMSG\b|SendMessage|WndProc|\bHDC\b|\bHBRUSH\b|\bHFONT\b|\bHBITMAP\b|\bHGDIOBJ\b|\bHICON\b|\bHMENU\b|\bHIMAGELIST\b|HandleRef|GetWindow|NativeWindow|\bNM[A-Z]|\bTV[A-Z_]|\bLV[A-Z_]|\bTCITEM|\bWINDOW_|\bCOMCTL|\bTOOLINFO|ComScope|IUnknown|\bVARIANT\b|IDispatch|Windows\.Win32|ComTypes|\bBSTR\b|\bRECT\b|SCROLLINFO|DefWndProc|\bDLGC|\bHRESULT\b|\bComHelpers|\bCOM\b|\bInterop\b|EmfScope|Metafile|\bGdi\b|DeviceContextHdc|\bHdc\b|ScreenDc|GetDC|User32|Kernel32|\bPARAM\b|MessageId|DpiAwareness|DPI_|FromHwnd|ToolInfo|GetItemRectResult|GetInsertMarkRect|MsgInternal|GdiCache|ScreenHdc|IsWindowsIoTCore|IconResourceAsBestMatch"))
        {
            return "native";
        }

        // CsWin32 types and constants (COMBOBOXINFO, TREE_VIEW_ITEM_STATE_FLAGS...).
        if (message.Contains("CreateParams") || Regex.IsMatch(message, @"'[A-Z][A-Z0-9_]{3,}'"))
        {
            return "native";
        }

        if (Regex.IsMatch(message, "RemoteExecutor|RemoteInvoke|AxHost|BinaryFormatterScope|ServicePointManager|DropTargetMock|XunitConstants|AssertExtensions|'TestControl'|IsToolTracked"))
        {
            return "infrastructure";
        }

        // A member that uses one excluded before (theory data, helpers).
        if (Regex.IsMatch(message, @"_TestData'|TestData'"))
        {
            return "depends-on-excluded";
        }

        if (code is "CS1061" or "CS0117" or "CS0122" or "CS0103" or "CS0246" or "CS0234" or "CS1501" or "CS7036" or "CS1503")
        {
            return "api-difference";
        }

        return "compile";
    }

    private static int ExcludeErrors(string project, string log)
    {
        string upstreamDir = Path.Combine(project, "Upstream") + Path.DirectorySeparatorChar;
        List<Exclusion> existingList = ReadExclusions(project);
        HashSet<string> existing = existingList.Select(e => e.File + "::" + e.Key).ToHashSet();
        Dictionary<string, Exclusion> added = [];
        Dictionary<string, SyntaxTree> trees = [];
        int unmapped = 0;

        foreach (string line in File.ReadAllLines(log).Distinct())
        {
            Match match = s_error.Match(line.Trim());
            if (!match.Success)
            {
                continue;
            }

            string path = match.Groups["path"].Value.Trim();
            if (!path.StartsWith(upstreamDir, StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"error outside the generated sources: {line.Trim()}");
                unmapped++;
                continue;
            }

            string file = path[upstreamDir.Length..].Replace('\\', '/');
            if (!trees.TryGetValue(file, out SyntaxTree? tree))
            {
                trees[file] = tree = Parse(File.ReadAllText(path), path);
            }

            SourceText text = tree.GetText();
            int lineNumber = int.Parse(match.Groups["line"].Value) - 1;
            int column = int.Parse(match.Groups["col"].Value) - 1;
            int position = text.Lines[lineNumber].Start + column;
            MemberDeclarationSyntax? member = MemberAt(tree.GetRoot(), position);
            if (member is null)
            {
                Console.Error.WriteLine($"unmapped (not in a member): {line.Trim()}");
                unmapped++;
                continue;
            }

            string key = KeyOf(member);
            if (existing.Contains(file + "::" + key) || added.ContainsKey(file + "::" + key))
            {
                continue;
            }

            string code = match.Groups["code"].Value;
            string message = match.Groups["msg"].Value;
            string reason = $"{code} {message}".Replace('\t', ' ');
            if (reason.Length > 160)
            {
                reason = reason[..160] + "...";
            }

            added[file + "::" + key] = new Exclusion(file, key, Inherited(message, existingList) ?? Categorize(code, message), reason);
        }

        AppendExclusions(project, added.Values.OrderBy(e => e.File).ThenBy(e => e.Key));
        Console.WriteLine($"added {added.Count} exclusions, {unmapped} unmapped errors");
        return unmapped > 0 && added.Count == 0 ? 1 : 0;
    }

    /// <summary>Recomputes the category of the compile-time exclusions (after a change of <see cref="Categorize"/>).</summary>
    private static int Recategorize(string project)
    {
        string path = ExclusionsPath(project);
        List<Exclusion> all = ReadExclusions(project);
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            string[] parts = lines[i].Split('\t');
            Match match = Regex.Match(parts.Length > 2 ? parts[2] : "", @"^(?<code>CS\d+) (?<msg>.*)$");
            if (!lines[i].StartsWith('#') && match.Success)
            {
                parts[1] = Categorize(match.Groups["code"].Value, match.Groups["msg"].Value);
                if (parts[1] is "api-difference" or "compile" or "depends-on-excluded")
                {
                    parts[1] = Inherited(match.Groups["msg"].Value, all) ?? parts[1];
                }
                lines[i] = string.Join('\t', parts);
            }
        }

        File.WriteAllLines(path, lines);
        return 0;
    }

    // ---------------------------------------------------------------- exclude-tests / list

    private static List<(string File, SyntaxTree Tree)> LoadGenerated(string project)
    {
        string upstreamDir = Path.Combine(project, "Upstream");
        return ReadFileList(project)
            .Select(f => (f, Parse(File.ReadAllText(Path.Combine(upstreamDir, f)), Path.Combine(upstreamDir, f))))
            .ToList();
    }

    private static int ExcludeTests(string project, string namesFile, string category, string reason)
    {
        List<(string File, SyntaxTree Tree)> trees = LoadGenerated(project);
        List<(string File, MethodDeclarationSyntax Method)> methods = trees
            .SelectMany(t => t.Tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Select(m => (t.File, m)))
            .ToList();
        List<(string File, BaseTypeDeclarationSyntax Type)> types = trees
            .SelectMany(t => t.Tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Select(c => (t.File, c)))
            .ToList();
        HashSet<string> existing = ReadExclusions(project).Select(e => e.File + "::" + e.Key).ToHashSet();
        Dictionary<string, Exclusion> added = [];
        int unresolved = 0;

        foreach (string raw in File.ReadAllLines(namesFile))
        {
            string name = raw.Trim();
            int paren = name.IndexOf('(');
            if (paren >= 0)
            {
                name = name[..paren];
            }

            if (name.Length == 0)
            {
                continue;
            }

            int dot = name.LastIndexOf('.');
            string methodName = name[(dot + 1)..];
            string className = name[..dot];
            className = className[(className.LastIndexOfAny(['.', '+']) + 1)..];

            // The class and its base classes (abstract test bases declare tests run by derived classes).
            List<(string File, MethodDeclarationSyntax Method)> found = [];
            for (string? current = className; current is not null && found.Count == 0;)
            {
                found = methods.Where(m => m.Method.Identifier.Text == methodName
                    && m.Method.Parent is BaseTypeDeclarationSyntax t && t.Identifier.Text == current).ToList();
                BaseTypeDeclarationSyntax? declaration = types.FirstOrDefault(t => t.Type.Identifier.Text == current).Type;
                current = declaration?.BaseList?.Types.FirstOrDefault()?.Type switch
                {
                    GenericNameSyntax g => g.Identifier.Text,
                    SimpleNameSyntax s => s.Identifier.Text,
                    QualifiedNameSyntax q => q.Right.Identifier.Text,
                    _ => null
                };
            }

            if (found.Count == 0)
            {
                found = methods.Where(m => m.Method.Identifier.Text == methodName).ToList();
                if (found.Select(f => f.File + KeyOf(f.Method)).Distinct().Count() != 1)
                {
                    Console.Error.WriteLine($"unresolved: {raw.Trim()} ({found.Count} candidates)");
                    unresolved++;
                    continue;
                }
            }

            foreach ((string file, MethodDeclarationSyntax method) in found)
            {
                MemberDeclarationSyntax? member = Wrappable(method);
                if (member is null)
                {
                    continue;
                }

                string key = KeyOf(member);
                if (!existing.Contains(file + "::" + key))
                {
                    added.TryAdd(file + "::" + key, new Exclusion(file, key, category, reason));
                }
            }
        }

        AppendExclusions(project, added.Values.OrderBy(e => e.File).ThenBy(e => e.Key));
        Console.WriteLine($"added {added.Count} exclusions, {unresolved} unresolved");
        return 0;
    }

    // ---------------------------------------------------------------- stats

    private static readonly (string Area, Regex Files)[] s_areas =
    [
        ("DataGridView", new("DataGridView")),
        ("ToolStrip family", new("ToolStrip|MenuStrip|StatusStrip|ContextMenuStrip")),
        ("ListView", new("ListView|ColumnHeader|ColumnClick|CacheVirtual|RetrieveVirtual|SearchForVirtual|LabelEdit|ItemDrag")),
        ("TreeView", new("TreeView|TreeNode|NodeLabel")),
        ("TabControl", new("TabControl|TabPage")),
        ("Layout engines", new("TableLayout|FlowLayout|ColumnStyle|RowStyle|LayoutEngine|LayoutSettings|LayoutEventArgs")),
        ("Data binding", new("Binding|PropertyManager|ConvertEventArgs|CurrencyManager")),
        ("Control", new(@"^Control|ReadOnlyControlCollection|TypedControlCollection")),
        ("Form", new("^Form")),
        ("Containers", new("ScrollableControl|ContainerControl|UserControl|Panel|GroupBox|Split|DockPadding")),
        ("Buttons", new("Button|CheckBox|RadioButton")),
        ("TextBox family", new("TextBox|AutoComplete")),
        ("List controls", new("ListBox|ComboBox|Combobox|ListControl|ItemCheck|DrawItem|MeasureItem")),
        ("UpDown", new("UpDown")),
        ("TrackBar/ProgressBar/ScrollBar", new("TrackBar|ProgressBar|ScrollBar|ScrollProperties|ScrollEvent")),
        ("Label/LinkLabel", new("Label|Link")),
        ("Other (Timer, Padding, ImageList, event args...)", new("."))
    ];

    private static string AreaOf(string file)
    {
        string name = Path.GetFileName(file);
        return s_areas.First(a => a.Files.IsMatch(name)).Area;
    }

    private static bool IsTestFile(string file) => file.StartsWith("test/unit/", StringComparison.Ordinal);

    private static IEnumerable<MethodDeclarationSyntax> TestMethods(SyntaxNode root)
        => root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.AttributeLists
            .SelectMany(l => l.Attributes)
            .Any(a => a.Name.ToString() is { } n && (n.EndsWith("Fact") || n.EndsWith("Theory"))));

    /// <summary>
    ///  Per area: upstream test methods, compiled, excluded by category; with a TRX file, the passed/failed/skipped
    ///  test cases (theory rows count separately).
    /// </summary>
    private static int Stats(string project, string upstreamRoot, string? trx)
    {
        List<Exclusion> exclusions = ReadExclusions(project);
        SortedDictionary<string, Dictionary<string, int>> table = [];
        Dictionary<string, string> classToFile = [];
        void Add(string area, string column, int count = 1)
        {
            if (!table.TryGetValue(area, out Dictionary<string, int>? row))
            {
                table[area] = row = [];
            }

            row[column] = row.GetValueOrDefault(column) + count;
        }

        foreach (string file in ReadFileList(project).Where(IsTestFile))
        {
            string area = AreaOf(file);
            SyntaxTree original = Parse(File.ReadAllText(Path.Combine(upstreamRoot, "src", file)), file);
            SyntaxTree generated = Parse(File.ReadAllText(Path.Combine(project, "Upstream", file)), file);
            foreach (BaseTypeDeclarationSyntax type in generated.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            {
                classToFile.TryAdd(type.Identifier.Text, file);
            }

            HashSet<string> compiled = TestMethods(generated.GetRoot()).Select(KeyOf).ToHashSet();
            List<Exclusion> forFile = exclusions.Where(e => e.File == file).ToList();
            foreach (MethodDeclarationSyntax method in TestMethods(original.GetRoot()))
            {
                string key = KeyOf(method);
                Add(area, "upstream");
                if (compiled.Contains(key))
                {
                    Add(area, "compiled");
                    continue;
                }

                // The exclusion of the method itself, or of an enclosing type, or of the whole file.
                Exclusion? why = forFile.FirstOrDefault(e => e.Key == key)
                    ?? forFile.Where(e => e.Key == "*" || key.StartsWith(e.Key + ".", StringComparison.Ordinal))
                        .OrderByDescending(e => e.Key.Length).FirstOrDefault();
                Add(area, "excluded:" + (why?.Category ?? "unknown"));
            }
        }

        if (trx is not null)
        {
            foreach (Match result in Regex.Matches(File.ReadAllText(trx), "<UnitTestResult [^>]*testName=\"(?<name>[^\"]*)\"[^>]*outcome=\"(?<outcome>[^\"]*)\""))
            {
                string name = result.Groups["name"].Value;
                int paren = name.IndexOf('(');
                string method = paren >= 0 ? name[..paren] : name;
                string type = method[..method.LastIndexOf('.')];
                type = type[(type.LastIndexOfAny(['.', '+']) + 1)..];
                string area = classToFile.TryGetValue(type, out string? file) ? AreaOf(file) : "(unknown)";
                Add(area, "cases:" + result.Groups["outcome"].Value);
            }
        }

        List<string> columns = table.Values.SelectMany(r => r.Keys).Distinct()
            .OrderBy(c => c switch { "upstream" => 0, "compiled" => 1, _ when c.StartsWith("cases:") => 2, _ => 3 })
            .ThenBy(c => c).ToList();
        StringBuilder output = new();
        output.AppendLine("| Area | " + string.Join(" | ", columns) + " |");
        output.AppendLine("|---|" + string.Concat(columns.Select(_ => "---:|")));
        foreach ((string area, Dictionary<string, int> row) in table.OrderBy(r => Array.FindIndex(s_areas, a => a.Area == r.Key)))
        {
            output.AppendLine($"| {area} | " + string.Join(" | ", columns.Select(c => row.GetValueOrDefault(c).ToString())) + " |");
        }

        output.AppendLine("| **Total** | " + string.Join(" | ", columns.Select(c => table.Values.Sum(r => r.GetValueOrDefault(c)).ToString())) + " |");
        Console.Write(output);
        return 0;
    }

    private static int List(string project)
    {
        StringBuilder output = new();
        foreach ((string file, SyntaxTree tree) in LoadGenerated(project))
        {
            foreach (MethodDeclarationSyntax method in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                string? attribute = method.AttributeLists.SelectMany(l => l.Attributes)
                    .Select(a => a.Name.ToString())
                    .FirstOrDefault(n => n.EndsWith("Fact") || n.EndsWith("Theory"));
                if (attribute is not null)
                {
                    output.Append(file).Append('\t').Append(KeyOf(method)).Append('\t').AppendLine(attribute);
                }
            }
        }

        Console.Write(output);
        return 0;
    }
}
