# NT Reactor

User interfaces for WinForms NT written as C# components with state, with no XAML and no designer file. A component's
`Render` returns a tree of nodes; when its state changes it renders again, and a reconciler changes only the
controls that differ. Package `IceTeaGroup.WinForms-NT.Reactor`, namespace `System.Windows.Forms.Reactor`, source in `src/Reactor`.

```csharp
using System.Windows.Forms;
using System.Windows.Forms.Reactor;
using NT.Reactor;

ReactorApp.Run<Counter>("Counter", 360, 200, theme: "windows11");

public sealed class CounterState { public int Count { get; set; } }

public sealed class Counter : ReactorComponent<CounterState>
{
    public override VisualNode Render() =>
        FlowLayoutPanel().DockFill().Padding(new Padding(24)).Children(
            Label().Text($"Count: {State.Count}").AutoSize(),
            Button().Text("+1").OnClick(_ => SetState(s => s.Count++)));
}
```

Every public control of WinForms NT, modern controls included, has a factory on `ReactorComponent`, so `Render` can
write `Button()` even where a `using` brings in the `Button` type. The same model, with the same core, is available
for the other stacks: `IceTeaGroup.WinForms-NT.Reactor`, `IceTeaGroup.WPF-NT.Reactor` and `IceTeaGroup.MAUI-NT.Reactor`.

## Hosting

- `ReactorApp.Run<TComponent>(title, width, height, theme, configure)` starts an application with one form that
  renders the component.
- `ReactorForm` is a `Form` whose content is a component; `ReactorHost` is a `Control` that renders a component inside
  an existing designer-made form, so a form can move to components one panel at a time.
- `Element<T>()` makes a node for any `Component` type that has no factory.

## Children

`Children(...)` fills the control's natural child list: `Controls` for containers (in render order, so with docking the
last child docks first, as in the designer), `Items` for tool strips and menus, `DropDownItems` for menu items.
`SplitContainer` takes `.Panel1(...)` and `.Panel2(...)`.

Layout helpers: `.DockTop()` to `.DockFill()`; `TableLayoutPanel` takes `.Rows("Auto, *")`, `.Columns("*, *")` and
`.Cell(row, column, rowSpan, columnSpan)` on the children. `ListBox` and `ComboBox` take `.Items(...)`. Layout is
suspended while a container's children are reconciled and resumed once, after.

## Components, state and props

A component derives from `ReactorComponent` (no state), `ReactorComponent<TState>` or
`ReactorComponent<TState, TProps>`. `State` is created with `new()` on first use; `SetState(s => s.Count++)` changes it
and schedules a render. Renders are batched: several `SetState` calls in one event handler give one render, and dirty
components render parents first.

A component's state survives its parent's renders as long as the component stays at the same place in the tree (same
type, same key). Props are what the parent passes in on every render:

```csharp
public sealed class DetailsProps { public int Count { get; set; } }

public sealed class Details : ReactorComponent<DetailsState, DetailsProps>
{
    public override VisualNode Render() => Label().Text($"Count: {Props.Count}");
}

// in a parent's Render:
new Details { Props = { Count = State.Count } }
```

`OnMounted`, `OnWillUnmount` and `OnParametersChanged` can be overridden for work that goes with the component's life.

## Keys

Children are matched to the previous render by key, then by position among the unkeyed ones. Give items of a list
that can be reordered or filtered a key, so that each control keeps its own state (focus, selection, scroll):

```csharp
FlowLayoutPanel().Children(State.Items.Select(item => Label().Text(item.Name).WithKey(item.Id)))
```

A child whose type changes at a place is replaced; one whose type stays is updated in place, and only the properties
that differ from the previous render are set. A property that a render no longer sets goes back to its default.

## Properties, events and defaults

The generated methods follow the stack's public API:

- one method per public settable property, named like the property (`.Margin(...)`, `.Enabled(false)`); a `bool`
  property's method takes `true` when called without a value;
- two methods per public event, `On{Event}(c => ...)` and `On{Event}((c, e) => ...)`, given the typed control;
- obsolete and editor-hidden members are left out, and an override gets no second method.

WinForms has no property system, so a property is reset the way the designer does it: through its public `Reset{Name}()` method (`ResetBackColor`), its `[DefaultValue]`, the `TypeDescriptor` property descriptor's `ResetValue`, or the value of a new instance, in that order. The setter is skipped when the control already has the value.

Anything the generated methods do not cover can be set with `.Set(...)` (`.Set("PropertyName", value)`, through the property's `TypeDescriptor` descriptor).

## Your own controls

`[assembly: ReactorWrapper(typeof(...))]` asks the NT Reactor source generator, which comes with the package, for the
same methods for a control of the application or of a third-party library:

```csharp
using NT.Reactor;

[assembly: ReactorWrapper(typeof(MyApp.Badge))]

namespace MyApp;

public class Badge : Label
{
    [DefaultValue(0)]
    public int Count { get; set; }

    [DefaultValue("Badge")]
    public string Caption { get; set; } = "Badge";

    public event EventHandler? CountChanged;
}
```

The generator writes `Badge()`, `.Count(...)`, `.Caption(...)` and `.OnCountChanged(...)` into the assembly's root
namespace; a global `using static` brings `Badge()` into every file. Members that a stack base class already has keep
the adapter's methods (`.Margin(...)`, `.Name(...)`), and a wrapped control deriving from another wrapped control gets
only its own members. Another assembly uses the factories with `using static {RootNamespace}.ReactorWrappers;`.

Errors: NTR001 (no NT Reactor adapter referenced), NTR002 (not a WinForms NT control), NTR003 (sealed with no public
parameterless constructor).

## Hot reload

The core registers a `MetadataUpdateHandler`: after a hot reload edit, every mounted root renders again, so a change
to a `Render` method shows at once, with the state kept.

## How it is built

- **The core** (components, state, the keyed reconciler, batched renders, hot reload) is framework-neutral and lives
  in [iceteagroup/Reactor-NT.Core](https://github.com/iceteagroup/Reactor-NT.Core), a submodule of this repository at
  `src/Reactor/core`. It is not a package of its own: `IceTeaGroup.WinForms-NT.Reactor` carries `NT.Reactor.dll` and the source generator.
- **The adapter** (`src/Reactor/WinFormsNt.Reactor`) gives the core the WinForms NT side: node creation, child slots, hosting and
  the property keys. It builds against the published `IceTeaGroup.WinForms-NT` package, like an application, not with the
  repository's own build.
- **The generated code** (`src/Reactor/WinFormsNt.Reactor/Generated`) is written by `src/Reactor/generate.sh` with the core's
  `tools/reactor-gen`, from the public API of the stack package (core/docs/GENERATOR.md). Run it after moving the
  adapter to a newer `IceTeaGroup.WinForms-NT` and commit the result.

Building from a clone:

```
git submodule update --init src/Reactor/core
dotnet build src/Reactor/samples/ReactorSample
```

## Sample and tests

`src/Reactor/samples/ReactorSample` is a counter, a form, a list from state, a child component with its own state and
a `[ReactorWrapper]` control, laid out in a `TableLayoutPanel`. Its `smoke.mcs` script drives it headless:

```
cd src/Reactor/samples/ReactorSample
dotnet build
WINFORMS_NT_PLATFORM=headless dotnet bin/Debug/net10.0/ReactorSample.dll --script smoke.mcs --out shots
```

The `reactor` workflow (`.github/workflows/reactor.yml`) builds the adapter, runs the script and packs `IceTeaGroup.WinForms-NT.Reactor`.
The core's own tests are in the core repository.
