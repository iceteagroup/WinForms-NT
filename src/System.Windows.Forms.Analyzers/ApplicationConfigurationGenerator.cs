// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
// Portions derived from Windows Forms (Licensed to the .NET Foundation under the MIT license): the behavior, the
// diagnostics and the generated code of its ApplicationConfigurationGenerator (System.Windows.Forms.Analyzers.CSharp).

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace System.Windows.Forms.NT.Analyzers;

/// <summary>
///  Generates the <c>ApplicationConfiguration</c> class that projects made by <c>dotnet new winforms</c> call in Main
///  (<c>ApplicationConfiguration.Initialize()</c>), as Microsoft's Windows Forms SDK does: from the MSBuild properties
///  <c>ApplicationVisualStyles</c> (default true), <c>ApplicationUseCompatibleTextRendering</c> (default false),
///  <c>ApplicationHighDpiMode</c> (default SystemAware) and <c>ApplicationDefaultFont</c> (default: none; a font
///  in the format of FontConverter, "name[, size[units][, style=style1[, style2...]]]", the size 9 when omitted;
///  created with the family name, so that a family missing on the platform falls back to the default one).
///  The class is generated only when code calls it, in the namespace of the first such call (a block-bodied
///  namespace; the global namespace otherwise), and only for applications (WFO0001 otherwise; an Android application,
///  which Android compiles as a library, is one). Invalid property values
///  are WFO0002. A project that declares <c>ApplicationConfiguration.Initialize</c> itself (written before the package
///  had this generator) keeps its own: nothing is generated then.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ApplicationConfigurationGenerator : IIncrementalGenerator
{
    private const string Category = "ApplicationConfiguration";

    private static readonly DiagnosticDescriptor s_unsupportedProjectType = new(
        "WFO0001", "Unsupported project type", "Only projects with 'OutputType={0}' supported", Category,
        DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_propertyValue = new(
        "WFO0002", "Unsupported property value", "ArgumentException: Project property '{0}' cannot be set to '{1}'", Category,
        DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_propertyValueWithReason = new(
        "WFO0002", "Unsupported property value", "ArgumentException: Project property '{0}' cannot be set to '{1}'. Reason: {2}.", Category,
        DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly string[] s_highDpiModes = ["DpiUnaware", "SystemAware", "PerMonitor", "PerMonitorV2", "DpiUnawareGdiScaled"];

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<ImmutableArray<string?>> calls = context.SyntaxProvider.CreateSyntaxProvider(
            predicate: static (node, _) => IsInitializeCall(node),
            transform: static (syntax, _) => GetNamespace(syntax.Node)).Collect();

        IncrementalValueProvider<(Config? Config, Diagnostic? Diagnostic)> config =
            context.AnalyzerConfigOptionsProvider.Select(static (options, _) => ReadConfig(options.GlobalOptions));

        // Android compiles an application's code as a library (OutputType Library, AndroidApplication true).
        IncrementalValueProvider<bool> androidApplication = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            string.Equals(Read(options.GlobalOptions, "AndroidApplication"), "true", StringComparison.OrdinalIgnoreCase));

        IncrementalValueProvider<(OutputKind OutputKind, ImmutableArray<string> Declared)> compilation =
            context.CompilationProvider.Select(static (compilation, _) => (compilation.Options.OutputKind, DeclaredInitialize(compilation)));

        context.RegisterSourceOutput(calls.Combine(config).Combine(compilation).Combine(androidApplication), static (context, input) =>
        {
            ImmutableArray<string?> namespaces = input.Left.Left.Left;
            (Config? config, Diagnostic? diagnostic) = input.Left.Left.Right;
            (OutputKind outputKind, ImmutableArray<string> declared) = input.Left.Right;
            bool android = input.Right;
            if (namespaces.IsEmpty)
            {
                return;
            }

            string ns = namespaces[0] ?? string.Empty;
            if (declared.Contains(ns))
            {
                return;
            }

            if (config is null)
            {
                if (diagnostic is not null)
                {
                    context.ReportDiagnostic(diagnostic);
                }

                return;
            }

            if (outputKind is not OutputKind.WindowsApplication and not OutputKind.ConsoleApplication && !android)
            {
                context.ReportDiagnostic(Diagnostic.Create(s_unsupportedProjectType, Location.None, nameof(OutputKind.WindowsApplication)));
                return;
            }

            context.AddSource("ApplicationConfiguration.g.cs", Generate(ns, config));
        });
    }

    // ApplicationConfiguration.Initialize() or X.ApplicationConfiguration.Initialize(), without arguments.
    private static bool IsInitializeCall(SyntaxNode node) =>
        node is InvocationExpressionSyntax
        {
            ArgumentList.Arguments.Count: 0,
            Expression: MemberAccessExpressionSyntax
            {
                Name.Identifier.ValueText: "Initialize",
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ApplicationConfiguration" }
                    or IdentifierNameSyntax { Identifier.ValueText: "ApplicationConfiguration" },
            },
        };

    // As Microsoft's generator: the innermost block-bodied namespace of the call (a file-scoped namespace, or none: the
    // global namespace).
    private static string? GetNamespace(SyntaxNode node) =>
        node.Ancestors().OfType<NamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();

    // The namespaces ("" for the global one) where the project's own code declares ApplicationConfiguration.Initialize().
    private static ImmutableArray<string> DeclaredInitialize(Compilation compilation)
    {
        ImmutableArray<string>.Builder result = ImmutableArray.CreateBuilder<string>();
        foreach (ISymbol symbol in compilation.GetSymbolsWithName("ApplicationConfiguration", SymbolFilter.Type))
        {
            if (symbol is INamedTypeSymbol { ContainingType: null } type
                && type.GetMembers("Initialize").OfType<IMethodSymbol>().Any(m => m.IsStatic && m.Parameters.IsEmpty))
            {
                result.Add(type.ContainingNamespace.IsGlobalNamespace ? string.Empty : type.ContainingNamespace.ToDisplayString());
            }
        }

        return result.ToImmutable();
    }

    private static (Config?, Diagnostic?) ReadConfig(AnalyzerConfigOptions options)
    {
        if (!TryReadBool(options, "ApplicationVisualStyles", true, out bool visualStyles, out Diagnostic? diagnostic)
            || !TryReadBool(options, "ApplicationUseCompatibleTextRendering", false, out bool compatibleTextRendering, out diagnostic))
        {
            return (null, diagnostic);
        }

        string? font = null;
        if (Read(options, "ApplicationDefaultFont") is { } fontText)
        {
            try
            {
                font = ParseFont(fontText);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
            {
                return (null, Diagnostic.Create(s_propertyValueWithReason, Location.None, "ApplicationDefaultFont", fontText, ex.Message));
            }
        }

        string highDpiMode = "SystemAware";
        if (Read(options, "ApplicationHighDpiMode") is { } modeText)
        {
            string? mode = s_highDpiModes.FirstOrDefault(m => string.Equals(m, modeText.Trim(), StringComparison.OrdinalIgnoreCase));
            if (mode is null && int.TryParse(modeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value >= 0 && value < s_highDpiModes.Length)
            {
                mode = s_highDpiModes[value];
            }

            if (mode is null)
            {
                return (null, Diagnostic.Create(s_propertyValue, Location.None, "ApplicationHighDpiMode", modeText));
            }

            highDpiMode = mode;
        }

        return (new Config(visualStyles, compatibleTextRendering, highDpiMode, font), null);
    }

    // The value of an MSBuild property made visible to the compiler (CompilerVisibleProperty), or null when it is unset or empty.
    private static string? Read(AnalyzerConfigOptions options, string name) =>
        options.TryGetValue("build_property." + name, out string? value) && !string.IsNullOrEmpty(value) ? value : null;

    private static bool TryReadBool(AnalyzerConfigOptions options, string name, bool defaultValue, out bool value, out Diagnostic? diagnostic)
    {
        value = defaultValue;
        diagnostic = null;
        if (Read(options, name) is not { } text)
        {
            return true;
        }

        if (bool.TryParse(text, out value))
        {
            return true;
        }

        value = defaultValue;
        diagnostic = Diagnostic.Create(s_propertyValue, Location.None, name, text);
        return false;
    }

    // "name[, size[units][, style=style1[, style2...]]]" (FontConverter's invariant format) as the C# expression that
    // creates the font; null for an empty value.
    private static string? ParseFont(string text)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        const char separator = ',';
        string name = text;
        float size = 9f;
        int style = 0;
        int unit = 3; // GraphicsUnit.Point
        int nameEnd = text.IndexOf(separator);
        if (nameEnd >= 0)
        {
            name = text.Substring(0, nameEnd);
            string? styleText = null;
            string sizeText;
            int styleIndex = CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, "style=", CompareOptions.IgnoreCase);
            if (styleIndex != -1)
            {
                styleText = text.Substring(styleIndex + "style=".Length);
                sizeText = text.Substring(nameEnd + 1, Math.Max(0, styleIndex - nameEnd - 1));
            }
            else
            {
                sizeText = text.Substring(nameEnd + 1);
            }

            sizeText = sizeText.Trim();
            int split = 0;
            while (split < sizeText.Length && !char.IsLetter(sizeText[split]))
            {
                split++;
            }

            string number = sizeText.Substring(0, split).Trim(separator, ' ');
            string units = sizeText.Substring(split).TrimEnd(separator, ' ');
            if (number.Length > 0)
            {
                if (!float.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out size))
                {
                    throw new ArgumentException($"Text \"{text}\" cannot be parsed. The expected text format is \"name, size[units[, style=style1[, style2, ...]]]\"");
                }
            }

            if (units.Length > 0)
            {
                unit = units switch
                {
                    "world" => 0,
                    "px" => 2,
                    "pt" => 3,
                    "in" => 4,
                    "doc" => 5,
                    "mm" => 6,
                    _ => throw new ArgumentException($"'{units}' is not a valid value for 'units'"),
                };
            }

            if (styleText is not null)
            {
                foreach (string token in styleText.Split(separator))
                {
                    style |= token.Trim().ToLowerInvariant() switch
                    {
                        "regular" => 0,
                        "bold" => 1,
                        "italic" => 2,
                        "underline" => 4,
                        "strikeout" => 8,
                        _ => throw new ArgumentException($"'{token.Trim()}' is not a valid value for 'style'"),
                    };
                }
            }
        }

        // As Microsoft's generator: only letters, digits and spaces of the name; no name, the family of Control.DefaultFont.
        // Unlike it, a named family is passed by name (Font(string, ...)), not as new FontFamily(name): a font of
        // Windows (Segoe UI, Tahoma, Microsoft Sans Serif) may be missing on Linux, Android or in a page, where
        // new FontFamily(name) throws and the font constructor falls back to the default family instead.
        string family = Regex.Replace(name, @"[^\w\d ]", string.Empty);
        string familyCode = string.IsNullOrWhiteSpace(family)
            ? "global::System.Windows.Forms.Control.DefaultFont.FontFamily"
            : $"\"{family}\"";
        return $"new global::System.Drawing.Font({familyCode}, {size.ToString(CultureInfo.InvariantCulture)}f, (global::System.Drawing.FontStyle){style}, (global::System.Drawing.GraphicsUnit){unit})";
    }

    private static string Generate(string ns, Config config)
    {
        bool global = ns.Length == 0;
        string indent = global ? string.Empty : "    ";
        StringBuilder calls = new();
        const string application = "global::System.Windows.Forms.Application.";
        if (config.VisualStyles)
        {
            calls.Append(application).Append("EnableVisualStyles();\n");
        }

        calls.Append(application).Append("SetCompatibleTextRenderingDefault(").Append(config.CompatibleTextRendering ? "true" : "false").Append(");\n");
        calls.Append(application).Append("SetHighDpiMode(global::System.Windows.Forms.HighDpiMode.").Append(config.HighDpiMode).Append(");\n");
        // After the DPI mode, which affects how the font is scaled.
        if (config.DefaultFont is not null)
        {
            calls.Append(application).Append("SetDefaultFont(").Append(config.DefaultFont).Append(");\n");
        }

        string[] lines = calls.ToString().TrimEnd('\n').Split('\n');
        StringBuilder code = new();
        code.Append("// <auto-generated />\n");
        code.Append("// Generated by WinForms-NT from the project's Application* properties (docs/PACKAGING.md).\n\n");
        code.Append("#nullable enable\n\n");
        if (!global)
        {
            code.Append("namespace ").Append(ns).Append("\n{\n");
        }

        code.Append(indent).Append("/// <summary>\n");
        code.Append(indent).Append("///  Bootstrap the application configuration.\n");
        code.Append(indent).Append("/// </summary>\n");
        code.Append(indent).Append("[global::System.Runtime.CompilerServices.CompilerGenerated]\n");
        code.Append(indent).Append("internal static partial class ApplicationConfiguration\n");
        code.Append(indent).Append("{\n");
        code.Append(indent).Append("    /// <summary>\n");
        code.Append(indent).Append("    ///  Bootstrap the application as follows:\n");
        code.Append(indent).Append("    ///  <code>\n");
        foreach (string line in lines)
        {
            code.Append(indent).Append("    ///  ").Append(line).Append('\n');
        }

        code.Append(indent).Append("    /// </code>\n");
        code.Append(indent).Append("    /// </summary>\n");
        code.Append(indent).Append("    public static void Initialize()\n");
        code.Append(indent).Append("    {\n");
        foreach (string line in lines)
        {
            code.Append(indent).Append("        ").Append(line).Append('\n');
        }

        code.Append(indent).Append("    }\n");
        code.Append(indent).Append("}\n");
        if (!global)
        {
            code.Append("}\n");
        }

        return code.ToString();
    }

    private sealed record Config(bool VisualStyles, bool CompatibleTextRendering, string HighDpiMode, string? DefaultFont);
}
