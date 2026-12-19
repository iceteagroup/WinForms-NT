// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Declares the <see cref="IPlatform"/> of a backend assembly: <c>[assembly: WinFormsPlatform(typeof(SdlPlatform))]</c>.
///  WinForms-NT finds a backend by loading the assembly <c>System.Windows.Forms.&lt;Name&gt;</c> and reading this
///  attribute (docs/ARCHITECTURE.md, "Choosing the platform"); the type needs a public parameterless constructor, which
///  throws <see cref="PlatformNotSupportedException"/> when the backend cannot run here (no display, a native library
///  missing), so that the next backend is tried.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false)]
public sealed class WinFormsPlatformAttribute : Attribute
{
    /// <summary>Declares <paramref name="platformType"/> as the backend of the assembly.</summary>
    public WinFormsPlatformAttribute([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type platformType)
    {
        ArgumentNullException.ThrowIfNull(platformType);
        PlatformType = platformType;
    }

    /// <summary>The type that implements <see cref="IPlatform"/>, with a public parameterless constructor.</summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public Type PlatformType { get; }
}
