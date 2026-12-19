// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Reflection;

namespace System.Windows.Forms.Tests;

/// <summary>Guards the main rule of WinForms-NT: the controls assemblies (core and modern) contain no native interop.</summary>
public class NoNativeCodeTests
{
    public static TheoryData<string> ControlAssemblies => ["System.Windows.Forms", "System.Windows.Forms.WebView2"];

    private static Assembly Load(string name) => name switch
    {
        "System.Windows.Forms" => typeof(Control).Assembly,
        "System.Windows.Forms.WebView2" => typeof(Microsoft.Web.WebView2.WinForms.WebView2).Assembly,
        _ => typeof(ChipLabel).Assembly,
    };

    [Theory]
    [MemberData(nameof(ControlAssemblies))]
    public void Assembly_HasNoPlatformInvokeMethods(string name)
    {
        Assembly assembly = Load(name);
        List<string> pinvokes = [];
        foreach (Type type in assembly.GetTypes())
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0)
                {
                    pinvokes.Add($"{type.FullName}.{method.Name}");
                }
            }
        }

        Assert.Empty(pinvokes);
    }

    [Theory]
    [MemberData(nameof(ControlAssemblies))]
    public void Assembly_DoesNotReferenceWindowsOnlyAssemblies(string name)
    {
        string[] forbidden = ["Accessibility", "System.Windows.Forms.Primitives", "System.Private.Windows.Core"];
        AssemblyName[] references = Load(name).GetReferencedAssemblies();
        Assert.DoesNotContain(references, r => forbidden.Contains(r.Name));
    }
}
