# Native AOT

Status: **works for markup applications**, from a spike on `samples/FluentMarkup` (Linux x64, .NET 10.0.405 SDK,
ILCompiler 10.0.16).

```sh
dotnet publish samples/FluentMarkup -c Release -r linux-x64 -p:PublishAot=true -p:_DesignerHostSupport=true
```

| | Self-contained JIT | Native AOT |
| --- | --- | --- |
| Size | 114 MB (folder) | 31 MB (one file) |
| Start to first frame and exit (`-shot`, headless, 3 runs) | 1.19 s | 0.84 s |
| Frame | reference | the same pixels |

## What it took

- **Markup bindings** keep the public properties of the bound control type, and of the source type for typed
  bindings (`[DynamicallyAccessedMembers]` on `Bind`/`BindCommand`). Without it the trimmer removes `KpiPanel.Value`
  and data binding throws "Cannot bind to the property 'Value'". Typed bindings (`.Bind((Customer c) => c.Name)`) are
  what make a view model's properties survive trimming, so prefer them in AOT applications.
- **The default binding property** is read from `DefaultBindingPropertyAttribute` directly. `TypeDescriptor.GetAttributes`
  builds every attribute of the type, and `ToolboxItemAttribute` throws when designer support is off, which is the
  default for trimmed applications.
- **`_DesignerHostSupport=true`**: `System.Windows.Forms.Binding.CheckBinding` (the data binding engine, not the
  markup layer) calls `TypeDescriptor.GetAttributes` on the control, which hits the same `ToolboxItemAttribute`. Until
  the binding engine stops doing that, applications that use data binding need the switch.

- **The backends** are loaded by name, so the trimmer removed all of them and the application stopped with "no backend
  can show windows here". `WinFormsNT.Trimming.targets` (in the package's `buildTransitive`) roots those of the target
  system, with the web views they load, when `PublishAot` or `PublishTrimmed` is set. `WinFormsNTRootBackends=false`
  leaves the choice to the project's own `TrimmerRootAssembly` items.
- **`DataRepeater`** clones its item template with reflection. An application that uses one keeps the members of the
  common controls and of `ToolTip`, `ErrorProvider` and `HelpProvider`. What only the application knows, it keeps
  itself, for example on the constructor of the form:

  ```csharp
  [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(MyControl))]   // its own controls in the template
  [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Customer))]    // the records, bound by property name
  [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(MyForm))]      // its "components" field: ToolTip... on the items
  public MyForm()
  ```

  Without the first the repeater throws and names the control; without the others the values or the tooltips are
  missing. Creating the items in `ItemCloning` needs no reflection for the controls.

## What is left

The publish reports 217 trim/AOT warnings. By area:

| Area | Warnings | Notes |
| --- | --- | --- |
| Data binding (`Binding`, `ListBindingHelper`, `Formatter`) | ~35 | `TypeDescriptor` over arbitrary data sources: works for types the app references, but can't be proven safe. |
| MCP agent (`McpTools`, `McpEngine`, `McpData`, `McpScript`) | ~50 | Reflection over the UI by design; the agent is a development tool, so it's fine to leave it out of AOT builds. |
| Generated `Using`/`'this'` lines | ~75 | `RequiresUnreferencedCode` members called from WinForms code (resources, `TypeConverter`s, `PropertyGrid`). |
| Other (`NTAutomation`, `AutoCompleteHistory`, `ToolStripMenuItem`, ...) | ~55 | Mostly JSON and reflection that could move to source generators. |

Next steps, in order of payoff: annotate or source-generate the binding engine's property lookup (removes the
switch), mark the MCP agent `[RequiresUnreferencedCode]` so AOT builds warn once at `EnableMcp`, and move
`AutoCompleteHistory` to `System.Text.Json` source generation.
