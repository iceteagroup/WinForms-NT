// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>Obsoletion messages for the members kept only for source compatibility with Windows Forms.</summary>
internal static class NTObsoletions
{
    internal const string DiagnosticId = "WFNT0001";
    internal const string UrlFormat = "https://github.com/iceteagroup/WinForms-NT/blob/main/docs/COMPATIBILITY.md#{0}";

    internal const string Message =
        "WinForms-NT has no native windows and no window messages. This member is kept for source compatibility: "
        + "it is never called by the framework or it has no effect.";

    internal const string ActiveXMessage =
        "WinForms-NT has no COM: ActiveX controls cannot be hosted. AxHost is kept so that code compiles; creating an "
        + "ActiveX control throws PlatformNotSupportedException.";

    internal const string HandleMessage =
        "WinForms-NT controls have no native window handle. The value is a unique identifier that can only be used "
        + "with Control.FromHandle.";
}
