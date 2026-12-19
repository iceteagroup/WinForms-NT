using System.Runtime.InteropServices;
using WinFormsNT.BinaryCompat;

namespace WinFormsNT.Run;

/// <summary>
///  winforms-nt --check: what an application needs that it will not find, read from the metadata of its assemblies
///  without loading or running anything. The static counterpart of --log-missing.
/// </summary>
internal static class Check
{
    private static readonly string[] s_wpf =
    [
        "PresentationCore", "PresentationFramework", "PresentationUI", "WindowsBase", "System.Xaml", "WindowsFormsIntegration", "ReachFramework",
        "System.Printing", "UIAutomationClient", "UIAutomationClientSideProviders", "UIAutomationProvider", "UIAutomationTypes",
        "System.Windows.Controls.Ribbon", "System.Windows.Presentation", "System.Windows.Input.Manipulations", "PresentationFramework.Aero",
        "PresentationFramework.Aero2", "PresentationFramework.Classic", "PresentationFramework.Luna", "PresentationFramework.Royale",
        "DirectWriteForwarder", "System.Windows.Primitives",
    ];

    public static int Run(string given, string compat, bool verbose, TextWriter output)
    {
        // What to read: the folder of the application; the application itself when one was named.
        string directory;
        string? main = null;
        if (Directory.Exists(given))
        {
            directory = Path.GetFullPath(given);
            string[] configs = ApplicationLocator.RuntimeConfigs(directory);
            if (configs.Length == 1)
            {
                main = configs[0][..^".runtimeconfig.json".Length] + ".dll";
            }
        }
        else
        {
            string full = Path.GetFullPath(given);
            if (!File.Exists(full) && File.Exists(full + ".dll"))
            {
                full += ".dll";
            }

            if (!File.Exists(full))
            {
                Console.Error.WriteLine(Program.Prefix + $"'{given}' was not found.");
                return ExitCodes.CannotStart;
            }

            directory = Path.GetDirectoryName(full)!;
            main = full;
            if (!full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                // App.exe: the apphost of App.dll, or a managed executable itself.
                string assembly = Path.ChangeExtension(full, ".dll");
                FileIdentity executable = AppInspection.Identify(full);
                if (executable.Kind is FileKind.Managed or FileKind.MixedMode)
                {
                    main = full;
                }
                else if (File.Exists(assembly))
                {
                    main = assembly;
                }
                else if (File.Exists(full + ".dll"))
                {
                    main = full + ".dll";
                }
            }
        }

        string framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var implementation = new Universe();
        implementation.AddDirectory(compat);
        implementation.AddDirectory(framework);
        var compatNames = new HashSet<string>(Directory.GetFiles(compat, "*.dll").Select(Path.GetFileNameWithoutExtension)!, StringComparer.OrdinalIgnoreCase);
        var runtimeNames = new HashSet<string>(Directory.GetFiles(framework, "*.dll").Select(Path.GetFileNameWithoutExtension)!, StringComparer.OrdinalIgnoreCase);

        string system = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsLinux() ? "Linux" : "this system";
        output.WriteLine($"winforms-nt run --check: {main ?? directory}");
        output.WriteLine($"  checked against WinForms-NT {Program.Version} on .NET {Environment.Version}, {RuntimeInformation.RuntimeIdentifier}");
        output.WriteLine();

        int blocking = 0;

        // The application itself: can it be started at all?
        if (main is not null)
        {
            FileIdentity identity = AppInspection.Identify(main);
            string? problem = identity switch
            {
                { Kind: FileKind.SingleFileBundle } => "a single-file application: its assemblies are packed inside the executable and cannot be read. Publish it without PublishSingleFile.",
                { Kind: FileKind.Native } => "a native executable, not a .NET assembly, and its App.dll is not next to it.",
                { Kind: FileKind.NotPortableExecutable } => "not a .NET assembly.",
                { IsNetFramework: true } => $"a {identity.FrameworkDisplay} application: only applications compiled for .NET 6 or later (net6.0-windows ... net10.0-windows) can be run.",
                { NetCoreVersion: { } version } when version.Major > Environment.Version.Major => $"compiled for {identity.FrameworkDisplay}; this is the .NET {Environment.Version} runtime: install the .NET {version.Major} runtime.",
                _ => null,
            };
            if (problem is not null)
            {
                output.WriteLine($"Cannot be run: {Path.GetFileName(main)} is {problem}");
                return identity.Kind is FileKind.Managed or FileKind.MixedMode ? ExitCodes.Missing : ExitCodes.CannotStart;
            }

            if (!identity.HasEntryPoint)
            {
                output.WriteLine($"Note: {Path.GetFileName(main)} is a library (no entry point); it is checked, but only an application can be run.");
                output.WriteLine();
            }
        }

        // The assemblies of the folder that the application would load from there: not those that the compat directory
        // or the runtime replace (Microsoft's System.Windows.Forms.dll of a self-contained application, the runtime).
        var assemblies = new List<(Asm Asm, FileIdentity Identity)>();
        var nativeFiles = new List<string>();
        int replaced = 0;
        foreach (string path in Directory.GetFiles(directory).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".dll" or ".exe"))
            {
                continue;
            }

            string name = Path.GetFileNameWithoutExtension(path);
            if (compatNames.Contains(name) || runtimeNames.Contains(name))
            {
                replaced++;
                continue;
            }

            try
            {
                FileIdentity identity = AppInspection.Identify(path);
                if (identity.Kind is FileKind.Managed or FileKind.MixedMode)
                {
                    assemblies.Add((new Asm(path), identity));
                }
                else if (extension == ".dll")
                {
                    nativeFiles.Add(Path.GetFileName(path));
                }
            }
            catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException or IOException)
            {
            }
        }

        if (assemblies.Count == 0)
        {
            Console.Error.WriteLine(Program.Prefix + $"no .NET assembly in '{directory}'.");
            return ExitCodes.CannotStart;
        }

        // With an application named: what it can reach through its references. The other assemblies of the folder
        // (the WPF assemblies of a self-contained application, other applications) are not its concern.
        int unrelated = 0;
        if (main is not null && assemblies.FirstOrDefault(a => string.Equals(a.Asm.Path, main, StringComparison.OrdinalIgnoreCase)).Asm is { } entry)
        {
            var byName = assemblies.ToDictionary(a => a.Asm.Name, a => a, StringComparer.OrdinalIgnoreCase);
            var reached = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { entry.Name };
            var pending = new Queue<Asm>([entry]);
            while (pending.Count > 0)
            {
                foreach (string reference in AppInspection.References(pending.Dequeue()))
                {
                    if (byName.TryGetValue(reference, out var found) && reached.Add(reference))
                    {
                        pending.Enqueue(found.Asm);
                    }
                }
            }

            unrelated = assemblies.RemoveAll(a => !reached.Contains(a.Asm.Name));
        }

        var applicationNames = new HashSet<string>(assemblies.Select(a => a.Asm.Name), StringComparer.OrdinalIgnoreCase);

        // 1. Types and members.
        var results = assemblies.Select(a => AppCheck.Analyze(a.Asm, implementation, compatNames.Contains)).ToList();
        output.WriteLine($"Assemblies of the application: {assemblies.Count}" + (replaced > 0 ? $" ({replaced} more files of the folder are replaced by WinForms-NT or by the runtime)" : "")
            + (unrelated > 0 ? $" ({unrelated} assemblies of the folder are not referenced by the application: name the folder's files one by one to check them)" : ""));
        int width = Math.Min(40, assemblies.Max(a => Path.GetFileName(a.Asm.Path).Length));
        for (int i = 0; i < assemblies.Count; i++)
        {
            (Asm asm, FileIdentity identity) = assemblies[i];
            AppCheck.Result result = results[i];
            string uses = result.Types + result.Members == 0
                ? "no reference to Windows Forms or System.Drawing"
                : $"{result.Types} types and {result.Members} members of Windows Forms and System.Drawing referenced, "
                    + (result.MissingTypes.Count + result.MissingMembers.Count == 0 ? "all present" : $"{Count(result.MissingTypes.Count, "type")} and {Count(result.MissingMembers.Count, "member")} MISSING");
            output.WriteLine($"  {Path.GetFileName(asm.Path).PadRight(width)}  {identity.FrameworkDisplay,-18} {uses}");
        }

        output.WriteLine();
        int missing = results.Sum(r => r.MissingTypes.Count + r.MissingMembers.Count);
        if (missing == 0)
        {
            output.WriteLine("Missing types and members: none");
        }
        else
        {
            blocking += missing;
            output.WriteLine($"Missing types and members: {missing}");
            output.WriteLine("  The method that uses one of them fails when it is first run (MissingMethodException, TypeLoadException).");
            foreach (AppCheck.Result result in results.Where(r => r.MissingTypes.Count + r.MissingMembers.Count > 0))
            {
                output.WriteLine($"  {result.Assembly}");
                foreach (string type in result.MissingTypes)
                {
                    output.WriteLine("    type    " + type);
                }

                foreach (string member in result.MissingMembers)
                {
                    output.WriteLine("    member  " + member);
                }
            }
        }

        output.WriteLine();

        // 2. Assemblies that are nowhere: WPF, and whatever the folder lacks.
        var notFound = new SortedDictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach ((Asm asm, FileIdentity _) in assemblies)
        {
            foreach (string reference in AppInspection.References(asm))
            {
                if (compatNames.Contains(reference) || runtimeNames.Contains(reference) || applicationNames.Contains(reference)
                    || File.Exists(Path.Combine(directory, reference + ".dll")))
                {
                    continue;
                }

                if (!notFound.TryGetValue(reference, out SortedSet<string>? users))
                {
                    notFound[reference] = users = new SortedSet<string>(StringComparer.Ordinal);
                }

                users.Add(asm.Name);
            }
        }

        if (notFound.Count == 0)
        {
            output.WriteLine("Referenced assemblies that are not available: none");
        }
        else
        {
            blocking += notFound.Count;
            output.WriteLine($"Referenced assemblies that are not available: {notFound.Count}");
            output.WriteLine("  Code that uses a type of one of them fails with FileNotFoundException.");
            foreach ((string reference, SortedSet<string> users) in notFound)
            {
                string what = s_wpf.Contains(reference, StringComparer.OrdinalIgnoreCase) ? " (WPF: not provided)"
                    : reference.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase) ? " (ASP.NET Core: not loaded by the launcher)"
                    : " (not in the application's folder)";
                output.WriteLine($"    {reference}{what}, referenced by {string.Join(", ", users)}");
            }
        }

        output.WriteLine();

        // 3. P/Invoke.
        var imports = new List<(PInvoke Import, string Assembly)>();
        foreach ((Asm asm, FileIdentity _) in assemblies)
        {
            imports.AddRange(AppInspection.PInvokes(asm).Select(p => (p, asm.Name)));
        }

        var windows = new List<IGrouping<string, (PInvoke Import, string Assembly)>>();
        var shipped = new List<(IGrouping<string, (PInvoke Import, string Assembly)> Group, string[] Files, bool Here)>();
        var other = new List<IGrouping<string, (PInvoke Import, string Assembly)>>();
        foreach (var group in imports.GroupBy(i => AppInspection.NormalizeLibrary(i.Import.Library), StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            string[] files = NativeFiles(directory, group.Key, out bool here);
            if (files.Length > 0)
            {
                shipped.Add((group, files, here));
            }
            else if (AppInspection.IsWindowsLibrary(group.Key))
            {
                windows.Add(group);
            }
            else
            {
                other.Add(group);
            }
        }

        int windowsFunctions = windows.Sum(g => g.Select(i => i.Import.Function).Distinct(StringComparer.Ordinal).Count());
        if (imports.Count == 0)
        {
            output.WriteLine("Native libraries (P/Invoke): none");
        }
        else
        {
            output.WriteLine($"Native libraries (P/Invoke): {imports.Select(i => i.Import.Function + "@" + AppInspection.NormalizeLibrary(i.Import.Library)).Distinct().Count()} functions of {windows.Count + shipped.Count + other.Count} libraries");
            if (windows.Count > 0)
            {
                output.WriteLine();
                output.WriteLine($"  Libraries of Windows: {windowsFunctions} functions of {windows.Count} libraries");
                output.WriteLine(OperatingSystem.IsWindows()
                    ? "  They exist on this system, but WinForms-NT has no HWND, HDC or window messages: calls that take a window or GDI handle do not do what they do under Microsoft's Windows Forms."
                    : $"  They do not exist on {system}: a call throws DllNotFoundException. The application runs as long as it does not reach one, or catches the exception.");
                foreach (var group in windows)
                {
                    PrintLibrary(output, group, verbose);
                }
            }

            if (shipped.Count > 0)
            {
                output.WriteLine();
                output.WriteLine("  Libraries that come with the application:");
                foreach ((var group, string[] files, bool here) in shipped)
                {
                    PrintLibrary(output, group, verbose);
                    output.WriteLine(here
                        ? $"      found for this system: {string.Join(", ", files)}"
                        : $"      NOT found for {RuntimeInformation.RuntimeIdentifier}; only: {string.Join(", ", files)}");
                }
            }

            if (other.Count > 0)
            {
                output.WriteLine();
                output.WriteLine("  Other libraries (looked up by the system's loader when called):");
                foreach (var group in other)
                {
                    PrintLibrary(output, group, verbose);
                }
            }
        }

        output.WriteLine();

        // 4. Techniques that bind but do not do on WinForms-NT what they do on Windows.
        var notes = new List<string>();
        foreach ((Asm asm, FileIdentity identity) in assemblies)
        {
            if (identity.Kind == FileKind.MixedMode)
            {
                blocking++;
                notes.Add($"{Path.GetFileName(asm.Path)} is a mixed-mode (C++/CLI) assembly: it contains native Windows code and cannot be loaded outside Windows.");
            }

            if (identity.IsNetFramework)
            {
                notes.Add($"{Path.GetFileName(asm.Path)} is compiled for {identity.FrameworkDisplay}: a library of the .NET Framework is loaded as it is and works as far as it only uses API that .NET has too. Not tested.");
            }

            List<string> wndProc = AppInspection.Overrides(asm, "WndProc");
            if (wndProc.Count > 0)
            {
                notes.Add($"{asm.Name}: WndProc is overridden in {Count(wndProc.Count, "type")} ({Shorten(wndProc)}). WinForms-NT has no window messages: the override is never called, so behavior implemented there is absent.");
            }

            List<string> createParams = AppInspection.Overrides(asm, "get_CreateParams");
            if (createParams.Count > 0)
            {
                notes.Add($"{asm.Name}: CreateParams is overridden in {Count(createParams.Count, "type")} ({Shorten(createParams)}). Window styles set there have no effect.");
            }

            List<string> com = AppInspection.ComImports(asm);
            if (com.Count > 0)
            {
                notes.Add($"{asm.Name}: {Count(com.Count, "COM type")} imported ({Shorten(com)}). COM does not exist outside Windows: creating or casting to one of them fails.");
            }
        }

        if (nativeFiles.Count > 0)
        {
            notes.Add($"The folder has {Count(nativeFiles.Count, "native Windows library", "native Windows libraries")} ({Shorten(nativeFiles)}): they cannot be loaded outside Windows.");
        }

        if (notes.Count > 0)
        {
            output.WriteLine("Windows-only techniques:");
            foreach (string note in notes)
            {
                output.WriteLine("  - " + note);
            }

            output.WriteLine();
        }

        // The verdict.
        bool windowsCalls = windowsFunctions > 0 && !OperatingSystem.IsWindows();
        if (blocking > 0)
        {
            output.WriteLine($"Result: {Count(blocking, "reference")} cannot be satisfied. The application may start, and fails where the code that needs them runs"
                + (windowsCalls ? $"; it also declares {Count(windowsFunctions, "function")} of Windows libraries." : "."));
        }
        else if (windowsCalls)
        {
            output.WriteLine($"Result: every type and member is present. The application declares {Count(windowsFunctions, "function")} of Windows libraries: it runs until it calls one "
                + "(run it with --log-missing to see which are reached).");
        }
        else
        {
            output.WriteLine("Result: nothing is missing. Whether it behaves as on Windows is for a run to show (winforms-nt run --log-missing <application>).");
        }

        output.WriteLine("What each finding means: " + Program.Documentation + "#what-does-not-work");
        return blocking > 0 ? ExitCodes.Missing : windowsCalls ? ExitCodes.WindowsLibraries : 0;
    }

    private static string Count(int count, string singular, string? plural = null) => count == 1 ? "1 " + singular : $"{count} {plural ?? singular + "s"}";

    private static string Shorten(List<string> names)
        => names.Count <= 4 ? string.Join(", ", names) : string.Join(", ", names.Take(4)) + $", and {names.Count - 4} more";

    private static void PrintLibrary(TextWriter output, IGrouping<string, (PInvoke Import, string Assembly)> group, bool verbose)
    {
        var functions = group.GroupBy(i => i.Import.Function, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        string spelled = group.First().Import.Library;
        output.WriteLine($"    {spelled} ({functions.Count} function{(functions.Count == 1 ? "" : "s")})");
        foreach (var function in functions)
        {
            var methods = function.Select(i => verbose ? $"{i.Import.Method} [{i.Assembly}]" : i.Import.Method).Distinct(StringComparer.Ordinal).ToList();
            output.WriteLine($"      {function.Key,-34} {string.Join(", ", verbose ? methods : methods.Take(2))}{(!verbose && methods.Count > 2 ? $", and {methods.Count - 2} more" : "")}".TrimEnd());
        }
    }

    /// <summary>The files of the application's folder that a P/Invoke library name can stand for, and whether one is for this system.</summary>
    private static string[] NativeFiles(string directory, string library, out bool here)
    {
        string[] names = [library, library + ".dll", library + ".so", "lib" + library + ".so", library + ".dylib", "lib" + library + ".dylib"];
        string[] mine = OperatingSystem.IsWindows()
            ? [library, library + ".dll"]
            : OperatingSystem.IsMacOS() ? [library, library + ".dylib", "lib" + library + ".dylib"] : [library, library + ".so", "lib" + library + ".so"];
        string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : OperatingSystem.IsLinux() ? "linux" : "unix";
        string architecture = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        string[] rids = [RuntimeInformation.RuntimeIdentifier, $"{os}-{architecture}", os, "unix"];

        var found = new List<string>();
        here = false;
        var candidates = new List<string>(Directory.GetFiles(directory));
        string runtimes = Path.Combine(directory, "runtimes");
        if (Directory.Exists(runtimes))
        {
            candidates.AddRange(Directory.GetFiles(runtimes, "*", SearchOption.AllDirectories));
        }

        foreach (string path in candidates)
        {
            string file = Path.GetFileName(path);
            if (!names.Contains(file, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            // A managed assembly of that name is not the native library.
            try
            {
                if (AppInspection.Identify(path).Kind is FileKind.Managed or FileKind.MixedMode)
                {
                    continue;
                }
            }
            catch (IOException)
            {
                continue;
            }

            string relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
            found.Add(relative);
            if (mine.Contains(file, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal))
            {
                string[] parts = relative.Split('/');
                here |= parts.Length == 1 || (parts.Length >= 3 && parts[0] == "runtimes" && rids.Contains(parts[1], StringComparer.OrdinalIgnoreCase));
            }
        }

        return [.. found.OrderBy(f => f, StringComparer.Ordinal)];
    }
}
