[![WinForms-NT: your WinForms apps, on New Technology. Run the live demo in your browser, no install.](https://raw.githubusercontent.com/iceteagroup/WinForms-NT/main/docs/images/banner/banner-dark.svg)](https://winforms-nt.org)

[Live demo](https://winforms-nt.org) · [Gallery](https://winforms-nt.org/gallery) · [Docs](https://winforms-nt.org/docs/) · [Designer](https://winforms-nt.org/features#designer)

# IceTeaGroup.WinForms-NT.Reactor

NT Reactor for [WinForms NT](https://winforms-nt.org): user interfaces written as C# components with state, no
designer file. A component's `Render` returns a tree of nodes; changing the state renders it again, and a reconciler
changes only the WinForms NT controls that differ.

```csharp
using System.Windows.Forms;
using System.Windows.Forms.Reactor;
using NT.Reactor;

ReactorApp.Run<Counter>("Counter", 360, 200);

public sealed class CounterState { public int Count { get; set; } }

public sealed class Counter : ReactorComponent<CounterState>
{
    public override VisualNode Render() =>
        FlowLayoutPanel().DockFill().Children(
            Label().Text($"Count: {State.Count}").AutoSize(),
            Button().Text("+1").OnClick(_ => SetState(s => s.Count++)));
}
```

Every public control and tool strip item of WinForms NT has a factory (`Button()`, `DataGridView()`,
`ToolStripMenuItem()`), a method per property (`.Text(...)`, `.Dock(DockStyle.Top)`) and two per event
(`.OnClick(b => ...)`, `.OnClick((b, e) => ...)`). A property a render stops setting goes back to its default the way
the designer resets it (the control's Reset method, its `[DefaultValue]`, or its `PropertyDescriptor`), so ambient
properties such as `BackColor` and `Font` inherit from the parent again. The same model is available for WPF NT
(`IceTeaGroup.WPF-NT.Reactor`) and MAUI NT (`IceTeaGroup.MAUI-NT.Reactor`).

Your own and third-party controls get the same methods from `[assembly: ReactorWrapper(typeof(MyControl))]`: the
package includes a source generator that writes them at compile time.
