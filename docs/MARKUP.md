# Fluent markup

Windows Forms user interfaces written as C# expressions, in the style of C# Markup (CommunityToolkit.Maui.Markup):
no designer file and no InitializeComponent, the layout, the bindings, the styles and the event handlers in one
expression that reads like the tree it builds. Namespace `System.Windows.Forms.Markup`, in System.Windows.Forms
(`src/System.Windows.Forms/Markup`): nothing to install, one using to opt in.

WPF NT (`System.Windows.Controls.Markup`, iceteagroup/WPF-NT docs/MARKUP.md) and MAUI NT (`MauiNt.Markup`,
iceteagroup/MAUI-NT docs/MARKUP.md) have the same layer, with the same method names: markup reads the same on the
three stacks, the differences are the ones between the frameworks (`DockStyle` and `TableLayoutPanel` here, `Grid`
there).

```csharp
using System.Windows.Forms.Markup;
using static System.Windows.Forms.Markup.GridSize;

new TableLayoutPanel()
    .DockFill()
    .Columns(Auto, Star)
    .Rows(Auto, Auto, Star)
    .Children(
        new Label().Text("Name").Cell(0, 0).CenterVertical(),
        new TextBox().Bind(nameof(Customer.Name)).Cell(0, 1).FillHorizontal(),
        new CheckBox().Text("VIP").Bind(nameof(CheckBox.Checked), nameof(Customer.Vip)).Cell(1, 1),
        new Button().Text("Save").BindCommand(nameof(CustomerViewModel.Save)).Cell(2, 1).End().Top())
    .DataContext(viewModel);
```

![samples/FluentMarkup](images/markup/fluent-markup-light.png)

samples/FluentMarkup: a customer editor and a small dashboard (modern controls included), the whole form in markup
(`MainForm.cs`), light and [dark](images/markup/fluent-markup-dark.png).

## How it works

Every method is an extension method on `T`, constrained to the type that has the property, and returns the control
it was called on, as `T`: `new Button().Text("OK")` is still a `Button`, so the chain keeps going and the result
goes where a `Button` is expected. A method can have the name of a property (`Text`, `Margin`, `Value`): C# looks for
an extension method when a property is called like a method.

Two parts:

- **Generated** (`Markup/Generated/*.g.cs`, by `tools/markup-gen.sh`): for every public control, component and item
  model of the `System.Windows.Forms` namespace (the modern controls included),
  - a setter per settable property: `.Text("OK")`, `.Value(42)`, `.FlatStyle(FlatStyle.Flat)`, `.DataSource(rows)`;
    a `bool` setter defaults to `true` (`.Checked()`, `.ReadOnly()`, `.Smooth()`);
  - an adder per get-only collection property (a collection the control owns): `.Items("Red", "Green")`,
    `.Series(...)`, `.Steps(...)`, `.DropDownItems(...)`, `.Thresholds(...)`, `.Controls(...)`; a settable collection
    (`AutoCompleteCustomSource`) has its setter only;
  - two helpers per event: `.OnClick(b => ...)` (the control) and, when the event has its own arguments,
    `.OnCellClick((grid, e) => ...)` (the control and the arguments). A lambda or a method:
    `.OnClick(SaveClicked)` with `void SaveClicked(Button b)`.

  Obsolete and editor-hidden members are left out. Run `tools/markup-gen.sh` after adding or changing public
  properties or events.
- **Hand-written** (`Markup/*.cs`): what needs more than a property, below.

## The methods

| Group | Methods | Notes |
|---|---|---|
| Any object | `Assign(out var x)`, `Invoke(x => ...)` | keep a reference; run any code in the chain |
| Size | `Size(w, h)`, `Size(s)`, `MinimumSize(w, h)`, `MaximumSize(w, h)`, `Location(x, y)` | plus the generated `Width`, `Height`, `Size(Size)`... |
| Spacing | `Margin(all)`, `Margin(horizontal, vertical)`, `Margin(left, top, right, bottom)`, the same for `Padding` | |
| Colors and fonts | `Background(color)`, `Foreground(color)`, `Font(family, size, bold, italic)`, `FontSize(size)`, `Bold()`, `Italic()` | `Font` keeps what is not given: `.Font(size: 14, bold: true)` |
| Tooltip | `ToolTip("text")` | one shared `ToolTip` component |
| Children | `Children(a, b, c)`, `Children(IEnumerable<Control>)` | `Controls.AddRange`: with docking, the last child docks first |
| Grid | `Rows(...)`, `Columns(...)` on a `TableLayoutPanel`; `Row(r)`, `Row(r, span)`, `Column(c)`, `Column(c, span)`, `RowSpan(n)`, `ColumnSpan(n)`, `Cell(row, column)` on its children | sizes: `GridSize` |
| Alignment | `Center()`, `CenterHorizontal()`, `CenterVertical()`, `Fill()`, `FillHorizontal()`, `FillVertical()`, `Start()`, `End()`, `Top()`, `Bottom()` | anchors; a horizontal and a vertical one combine: `.End().Bottom()` |
| Docking | `DockTop()`, `DockBottom()`, `DockLeft()`, `DockRight()`, `DockFill()` | |
| Bindings | `Bind(path)`, `Bind(property, path)`, `BindCommand(path)`, `DataContext(object)` | below |
| Styles | `Style(style)`, `Style<T>` | below |
| Themes | `Theme("bootstrap")`, `Themed((c, dark) => ...)` | below |

### Grid sizes

`GridSize` is `Auto` (fits the content: `SizeType.AutoSize`), `Star` or `Stars(n)` (shares of the space left:
`SizeType.Percent`, weights) or a number of pixels (an `int` or a `double` converts: `SizeType.Absolute`). With
`using static System.Windows.Forms.Markup.GridSize;`, `.Columns(Auto, Star, Stars(2), 120)`.

`Cell`, `Row`, `Column` and the spans are set before the control is in the panel (markup builds the children first):
they are kept with the control and applied when its parent becomes a `TableLayoutPanel`, however it is added
(`.Children(...)`, `Controls.Add`). `Cell` takes the row first, as grid coordinates do.

### Alignment

In a `TableLayoutPanel` cell (and with the default layout) alignment is anchoring: anchored to neither left nor right
is centered horizontally, to both is stretched. `Start` is left, `End` right; `Top()` and `Bottom()` without
arguments align, `Top(10)` (generated) sets the position.

### Bindings

`Control.DataContext` (Windows Forms, .NET 8 and later) is inherited by the controls inside: a container gets a data
context and its controls bind to paths in it.

- `.Bind(path)` binds the control's default property: its `DefaultBindingProperty` attribute (`Text`, `CheckState`,
  `Checked`, `Value` of `MeterBar`, `RadialGauge`, `KpiPanel`, `Values` of `Sparkline`, `DataSource` of `ChartView`...),
  else `Value` (`NumericUpDown`, `TrackBar`, `ProgressBar`, `DateTimePicker`, scroll bars), `SelectedValue` (list
  controls), `DataSource` (`DataGridView`), `Image` (`PictureBox`), `SelectionStart` (`MonthCalendar`), else `Text`.
- `.Bind(property, path)` binds another property: `.Bind(nameof(Visible), nameof(Customer.Vip))`.
- Options: `source:` binds to an object instead of the data context; `convert:` and `convertBack:` convert the values
  (`Func<object?, object?>`); `format:` is a .NET format string (`"N0"`) or a composite one (`"{0:N0} €"`, one way);
  `mode:` is the `DataSourceUpdateMode` (default `OnPropertyChanged`).
- `.BindCommand(path, parameter)` binds the `Command` (an `ICommand`) of a button, check box, radio button or tool strip
  item. An item uses the data context of its strip.

They are Windows Forms bindings (`Control.DataBindings`, `Binding`), recreated when the data context changes: set on
the control or an ancestor, or a new parent. A `BindingSource` as data context gives lists, current items and
navigation as in any Windows Forms application.

### Typed bindings

The path can be a lambda instead of a string: the compiler checks it, and renaming the property renames the binding.

```csharp
new TextBox().Bind((Customer c) => c.Name)                     // = .Bind("Name")
new Label().Bind((Order o) => o.Customer.City)                  // = .Bind("Customer.City")
new CheckBox().Bind(nameof(CheckBox.Checked), (Customer c) => c.Vip)
new Button().BindCommand((CustomerViewModel vm) => vm.Save)    // any ICommand, e.g. CommunityToolkit.Mvvm's IRelayCommand
```

The lambda is never called. The compiler passes its text (`[CallerArgumentExpression]`) and the path is read from it
(`BindingPath.FromLambda`), so there is no expression tree and no reflection: nothing for the trimmer or Native AOT to
keep. Write the lambda in the call, as a chain of properties from its parameter (`?.` and `!` are allowed; calls, casts
and indexers are not: use a string path for those). The other parameters are those of the string overloads. The three
NT stacks have the same methods.


### Hot reload

A form or user control that writes its content in `Build()` and implements `IMarkupView` is rebuilt when hot reload
(`dotnet watch`, Visual Studio's or Rider's Hot Reload) applies a code change: its child controls are disposed and
`Build()` runs again on the UI thread, so a change to the layout, a style or a handler shows without restarting. The
view model stays, and the bindings connect to it again; a form keeps its size and place.

```csharp
sealed class MainForm : Form, IMarkupView
{
    readonly CustomerViewModel _customer = new();

    public MainForm()
    {
        this.Text("Customers").ClientSize(new Size(980, 600));
        Build();
    }

    public void Build() => this.DataContext(_customer).Children(
        new TextBox().Bind((CustomerViewModel c) => c.Name),
        new Button().Text("Save").BindCommand((CustomerViewModel vm) => vm.SaveCommand));
}
```

`MarkupHotReload.Updated` is raised after each rebuild; `MarkupHotReload.Rebuild(view)` rebuilds a view by hand.

### MVVM with CommunityToolkit.Mvvm

The recommended view model is [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/)'s:
its source generators write the properties with change notification and the commands, with no reflection, so the view
model trims and compiles ahead of time like the typed bindings do. `samples/FluentMarkup` uses it.

```csharp
// <PackageReference Include="CommunityToolkit.Mvvm" Version="8.4.2" />
public sealed partial class CustomerViewModel : ObservableObject
{
    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CreditUse))]
    public partial decimal CreditUsed { get; set; }

    public double CreditUse => ...;

    [RelayCommand]                      // generates SaveCommand
    private void Save() => ...;
}

new TextBox().Bind((CustomerViewModel c) => c.Name),
new Button().Text("Save").BindCommand((CustomerViewModel vm) => vm.SaveCommand),
```

### Styles

A `Style<T>` is a list of setters for controls of type `T`, applied in order; `BasedOn(style)` applies another style
first, and a style of a base type applies to derived types (`Style<ButtonBase>` styles buttons, check boxes and radio
buttons). `Style` applies one style; call it again for more.

```csharp
static readonly Style<Control> Field = new(c => c.FillHorizontal().Margin(0, 4, 0, 4));
static readonly Style<ButtonBase> Primary = new Style<ButtonBase>(b => b
        .FlatStyle(FlatStyle.Flat).Background(Color.RoyalBlue).Foreground(Color.White))
    .BasedOn(Field);

new Button().Text("Save").Style(Primary);
```

Styles set values once, when applied: themes (below) are what follows light and dark.

### Themes

- `.Theme(nameOrPath)` draws the control and its content with its own theme (`Application.SetTheme(control, ...)`): a
  built-in theme, a family (`"bootstrap"`: light or dark following the color mode) or a theme file (docs/THEMES.md).
- `.Themed((control, dark) => ...)` runs now and on every theme change, with whether the theme is dark: a color, an
  image or a text that follows the theme. It stops when the control is disposed.
- The modern controls follow the theme by their palette names (docs/MODERN.md).

## The same markup on WPF NT and MAUI NT

| Here | WPF NT | MAUI NT |
|---|---|---|
| `TableLayoutPanel` + `Rows`/`Columns`/`Cell` | `Grid` + the same methods | `Grid` + the same methods |
| `Bind`, `BindCommand` options: `source`, `convert`, `convertBack`, `format`, `mode` | the same, plus `converter`, `updateSourceTrigger` | the same, plus `converter` |
| `Children(...)` (`Controls`) | `Children(...)` on panels, `Content(...)`, `Text(...)` on content controls | `Children(...)` on layouts, `Content(...)` |
| `Background`, `Foreground` (`System.Drawing.Color`) | `Background`, `Foreground` (`Brush` or `Color`) | `Background`, `Foreground` (`Color`: background, text color) |
| anchors for alignment | `HorizontalAlignment`/`VerticalAlignment` | `HorizontalOptions`/`VerticalOptions` |
| `DockTop()`... | `DockTop()`... (`DockPanel.Dock`) | none (no dock panel) |
| `Bind(path)`, `DataContext(...)` (Windows Forms bindings) | `Bind(path)`, `DataContext(...)` (WPF bindings) | `Bind(path)`, `DataContext(...)` or `BindingContext(...)` (MAUI bindings) |
| `Style<T>` (setters as code, `Style(style)`) | `Style<T>` (a WPF `Style`) | `Style<T>` (a MAUI `Style`) |
| `Themed((c, dark) => ...)` | `Themed((c, dark) => ...)` | `Themed((c, dark) => ...)` |
| `OnClick(...)`, every event | `OnClick(...)`, every event | `OnClicked(...)` (and `OnClick`), every event |

The code is not shared: each stack has its copy, written for its framework, with the same names.
