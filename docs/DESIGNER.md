# The design assembly: the type editors

The design assembly of WinForms-NT is `src/System.Windows.Forms.Design` (assembly `System.Windows.Forms.Design`),
as in dotnet/winforms. It is laid out as dotnet/winforms' `src/System.Windows.Forms.Design/src`,
with the same namespaces and type names:

| Folder | What |
|---|---|
| `System/ComponentModel/Design` | `CollectionEditor`, `ArrayEditor`, `BinaryEditor`, `DateTimeEditor`, `MultilineStringEditor` |
| `System/Drawing/Design` | `ColorEditor`, `FontEditor`, `ContentAlignmentEditor`, `CursorEditor`, `ImageEditor` (`BitmapEditor`, `IconEditor`) |
| `System/Windows/Forms/Design` | `AnchorEditor`, `DockEditor`, `FileNameEditor`, `FolderNameEditor`, `FormatStringEditor`, `ShortcutKeysEditor`, the string, collection, image, tree node and data member editors... ([design-editors.md](design-editors.md)) |

What stays in System.Windows.Forms is what dotnet/winforms keeps there: `UITypeEditor`, `IWindowsFormsEditorService`,
`IUIService`, `PaintValueEventArgs`, `PropertyTab`, `EventsTab`, `ComponentEditorForm`, `WindowsFormsComponentEditor`...

**Applications ship the design assembly** (`lib/` of the package, next to System.Windows.Forms.dll): the `PropertyGrid`
of an application has the editors, as on .NET, where System.Windows.Forms.Design.dll is part of the Windows Desktop
runtime.

## The type editors

The `[Editor]` attributes of the controls and the table of `UITypeEditor` name the editors as Windows Forms does, in
`System.Design` and `System.Drawing.Design`:

```csharp
[Editor($"System.Windows.Forms.Design.ShortcutKeysEditor, {Assemblies.SystemDesign}", typeof(UITypeEditor))]
```

On .NET those assemblies are facades that forward to System.Windows.Forms.Design. In WinForms-NT, System.Windows.Forms
resolves the names `System.Design`, `System.Drawing.Design` and `System.Windows.Forms.Design.Editors` to the design
assembly (`Design/NTDesignAssembly.cs`: an `AppDomain.AssemblyResolve`
handler installed by a module initializer), so `Type.GetType` and `TypeDescriptor` find the editors under those names.
System.Windows.Forms does not reference the design assembly; the design assembly references System.Windows.Forms and
reads its internals (`InternalsVisibleTo`) and its resource strings (`SR`, translated with the rest: LOCALIZATION.md), as
dotnet/winforms' design assembly does.

- **Trimming:** only names refer to the editors, so the `DynamicDependency` attributes of
  `UITypeEditor.NTKeepEditorsFoundByName` keep them (with their constructors) in a trimmed application;
  `DesignValueEditorTests.EveryEditorTheAttributesName_IsKeptInATrimmedApplication` checks the list. Without the design
  assembly (an application that leaves it out), a property simply has no editor.
- **The runner** (`winforms-nt`, BINARY-COMPAT.md) ships the design assembly in `compat/`, and its facades
  `System.Design`, `System.Drawing.Design` and `System.Windows.Forms.Design.Editors` forward the editors to it: an application compiled for .NET that names `typeof(ColorEditor)` binds to it.

## Designers

WinForms-NT has no designers of its own, and does not reference the designer's API. The
[WinForms-NT designer](https://github.com/iceteagroup/WinForms-NT-Designer) designs every control: its built-in
designers (`src/WinFormsNT.Designer.Designers` there) include those of the `DataRepeater` and its item template (smart
tag, item size of a new repeater, a template resized along the list only, the hint of an empty template), and a
control library brings its own in a design assembly (`docs/EXTENDING.md` in the designer repository). See
[DATAREPEATER.md](DATAREPEATER.md), "Designing", for what the control itself does while it is designed.

The `[Designer]` attributes kept from dotnet/winforms name designers that WinForms-NT does not have
(`ControlDesigner, System.Design`...): the designer does not load them.

**The package carries the design assembly** in `lib/<tfm>/`, next to System.Windows.Forms.dll (one build, the same in the
`net10.0`, Android and iOS folders). Both packages do: the one of `tools/pack.sh` (`packaging/WinForms-NT.nuspec`) and the
one packed from `src/System.Windows.Forms` (the project builds the design project when it is packed,
`-p:NTPackDesignAssembly=false` leaves it out). Only .NET code goes in the design assembly (no native calls).

## Adding an editor

1. Write it in the folder of its namespace in `src/System.Windows.Forms.Design/System`, where dotnet/winforms has it.
2. Name it as Windows Forms does: `[Editor($"<full name>, {Assemblies.SystemDesign}", typeof(UITypeEditor))]` on the
   property (or `Assemblies.SystemDrawingDesign` for `System.Drawing.Design`), or in the table of `UITypeEditor` for a
   type of value.
3. Add it to the `DynamicDependency` attributes of `UITypeEditor.NTKeepEditorsFoundByName` (a test fails otherwise), and
   to [design-editors.md](design-editors.md).

