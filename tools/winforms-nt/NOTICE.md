# What this package contains

`winforms-nt` (the package IceTeaGroup.WinForms-NT.Runner) is distributed under the MIT license (`LICENSE.txt`). A .NET tool
package cannot depend on other packages, so everything the launcher loads is inside it, in the `compat` folder:

| Files | What | License |
|---|---|---|
| `winforms-nt.dll` | the launcher | MIT (WinForms-NT, Ice Tea Group LLC) |
| `System.Windows.Forms.dll` and its `<culture>/` resources, `System.Windows.Forms.X11.dll`, `.Wayland.dll`, `.Sdl.dll`, `.Win32.dll`, `.Mac.dll`, `.Remote.dll` (with the page and scripts of its display client), `.WebView.Mac.dll`, `WinFormsNT.Compat.dll` | WinForms-NT, the same assemblies as the NuGet package IceTeaGroup.WinForms-NT; large parts come from dotnet/winforms | MIT (Ice Tea Group LLC; .NET Foundation and Contributors) |
| the Selawik font, embedded in `System.Windows.Forms.dll` | Copyright 2015 Microsoft Corporation, Reserved Font Name Selawik | SIL Open Font License 1.1 |
| `System.Drawing.Managed.dll` | System.Drawing.Managed (the NuGet package IceTeaGroup.SystemDrawing-NT), Ice Tea Group LLC, with the Liberation fonts and the Unicode ICU dictionaries it embeds. Its license and notices are next to it: `LICENSE-SystemDrawing-NT.txt`, `THIRD-PARTY-NOTICES-SystemDrawing-NT.txt`, `LICENSE-LiberationFonts.txt`, `LICENSE-Unicode-ICU-dictionaries.txt` | MIT (Ice Tea Group LLC); the fonts: SIL Open Font License 1.1; the ICU dictionaries: Unicode License v3 |
| `Microsoft.VisualBasic.Forms.dll`, `Accessibility.dll` | written for WinForms-NT from the public API. They carry the names a compiled application asks for; they are not Microsoft's assemblies and contain no Microsoft code | MIT (WinForms-NT) |
| `System.Drawing.Common.dll`, `System.Drawing.dll`, `System.Windows.Forms.Primitives.dll`, `System.Private.Windows.Core.dll`, `System.Private.Windows.GdiPlus.dll`, `System.Design.dll`, `System.Windows.Forms.Design.dll`, `System.Windows.Forms.Design.Editors.dll`, `System.Drawing.Design.dll`, `Microsoft.VisualBasic.dll` | facades generated for WinForms-NT: type forwards only, no code. The lists of type names were read from Microsoft's reference assemblies (Microsoft.WindowsDesktop.App.Ref, MIT), which are not in the package. Not Microsoft's assemblies, not signed | MIT (WinForms-NT) |
| `System.CodeDom.dll`, `System.Configuration.ConfigurationManager.dll`, `System.Diagnostics.EventLog.dll`, `System.Diagnostics.PerformanceCounter.dll`, `System.DirectoryServices.dll`, `System.Formats.Nrbf.dll`, `System.IO.Packaging.dll`, `System.Resources.Extensions.dll`, `System.Security.Cryptography.Pkcs.dll`, `.ProtectedData.dll`, `.Xml.dll`, `System.Security.Permissions.dll`, `System.Windows.Extensions.dll`, `Microsoft.Win32.Registry.AccessControl.dll`, `Microsoft.Win32.SystemEvents.dll`, and their Windows builds in `runtimes/win/lib` | the unmodified assemblies of Microsoft's NuGet packages of those names, version 10.0.15 (Microsoft.Win32.SystemEvents: 10.0.0) | MIT (.NET Foundation and Contributors) |
| `SDL3-CS.dll` | the C# binding of SDL3 (ppy.SDL3-CS); SDL 3 itself is not included: where the SDL3 backend runs (Wayland-only Linux sessions), the system's own is used | MIT (ppy Pty Ltd) |

Not in the package: Microsoft's Windows Desktop runtime (System.Windows.Forms, System.Drawing.Common, WPF), its
reference assemblies, and any application. Nothing is signed with a Microsoft key.

Running an application with `winforms-nt` does not change the application's own license: the tool loads the files
that are already on the machine and distributes nothing of them.
