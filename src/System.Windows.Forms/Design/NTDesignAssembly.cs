// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Design;

/// <summary>
///  WinForms-NT: the design assembly, <c>System.Windows.Forms.Design</c> (src/System.Windows.Forms.Design), as in
///  dotnet/winforms: the type editors (<c>ColorEditor</c>, <c>AnchorEditor</c>, the collection editors...) and the
///  designers of the controls. Applications ship it with System.Windows.Forms.
/// </summary>
/// <remarks>
///  <para>
///   The [Editor] attributes and the table of <see cref="Drawing.Design.UITypeEditor"/> name the editors as Windows
///   Forms does, in <c>System.Design</c> and <c>System.Drawing.Design</c>. On .NET those names are facades that forward
///   to System.Windows.Forms.Design; here a request for one of them that nothing else answers loads the design
///   assembly, where the editors have the same full names.
///  </para>
///  <para>
///   <see cref="AppDomain.AssemblyResolve"/>, not <c>AssemblyLoadContext.Resolving</c>: only the former may answer
///   with an assembly of another name. The facades of the runner (docs/BINARY-COMPAT.md) answer first where they
///   exist. The design assembly's own name is not in the list: a failed load of it would ask again.
///  </para>
/// </remarks>
internal static class NTDesignAssembly
{
    /// <summary>The name of the design assembly.</summary>
    internal const string Name = "System.Windows.Forms.Design";

    private static readonly string[] s_names =
    [
        "System.Design",
        "System.Drawing.Design",
        "System.Windows.Forms.Design.Editors",
    ];

#pragma warning disable CA2255 // The ModuleInitializer attribute should not be used in libraries: the names must resolve before the first property asks for its editor.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize() => AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

    private static Assembly? OnAssemblyResolve(object? sender, ResolveEventArgs args)
    {
        string? name = new AssemblyName(args.Name).Name;
        if (name is null || Array.IndexOf(s_names, name) < 0)
        {
            return null;
        }

        try
        {
            return Assembly.Load(Name);
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException)
        {
            // Not shipped (a trimmed application without type editors): no editor, as before.
            return null;
        }
    }
}
