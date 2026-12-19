// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

// Empty namespaces for the using directives of the upstream tests. WinForms-NT has no Win32 interop (CsWin32 types,
// PInvoke, COM), so the members of the upstream tests that use these types do not compile and are excluded
// (category "native" in exclusions.txt); declaring the namespaces keeps the rest of each file.

#pragma warning disable SA1403 // File may only contain a single namespace

namespace Windows.Win32 { internal static class NamespaceShim { } }
namespace Windows.Win32.Foundation { internal static class NamespaceShim { } }
namespace Windows.Win32.Graphics.Dwm { internal static class NamespaceShim { } }
namespace Windows.Win32.Graphics.Gdi { internal static class NamespaceShim { } }
namespace Windows.Win32.Graphics.GdiPlus { internal static class NamespaceShim { } }
namespace Windows.Win32.System.Com { internal static class NamespaceShim { } }
namespace Windows.Win32.System.Com.StructuredStorage { internal static class NamespaceShim { } }
namespace Windows.Win32.System.Memory { internal static class NamespaceShim { } }
namespace Windows.Win32.System.Ole { internal static class NamespaceShim { } }
namespace Windows.Win32.System.Variant { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.Accessibility { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.Controls { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.Controls.Dialogs { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.Controls.RichEdit { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.HiDpi { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.Input.KeyboardAndMouse { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.Shell { internal static class NamespaceShim { } }
namespace Windows.Win32.UI.WindowsAndMessaging
{
    internal static class NamespaceShim { }

    /// <summary>
    ///  The extended window styles WinForms-NT honors in CreateParams (the right-to-left styles: reading order,
    ///  alignment, scroll bar side and mirroring, see Control.IsMirrored).
    /// </summary>
    [global::System.Flags]
    internal enum WINDOW_EX_STYLE : uint
    {
        WS_EX_RIGHT = 0x00001000,
        WS_EX_RTLREADING = 0x00002000,
        WS_EX_LEFTSCROLLBAR = 0x00004000,
        WS_EX_NOINHERITLAYOUT = 0x00100000,
        WS_EX_LAYOUTRTL = 0x00400000,
    }
}
namespace Windows.Win32.Web.MsHtml { internal static class NamespaceShim { } }
namespace System.Windows.Forms.Metafiles { internal static class NamespaceShim { } }
namespace Microsoft.DotNet.RemoteExecutor { internal static class NamespaceShim { } }
namespace Microsoft.DotNet.XUnitExtensions { internal static class NamespaceShim { } }
namespace System.Windows.Forms.Rendering.Button { internal static class NamespaceShim { } }
namespace System.Private.Windows.TestUtilities { internal static class NamespaceShim { } }

/// <summary>The RichEdit interop of the upstream tests (<c>using static Interop.Richedit</c>): empty, the members using it are excluded.</summary>
internal static partial class Interop
{
    internal static class Richedit { }
}
