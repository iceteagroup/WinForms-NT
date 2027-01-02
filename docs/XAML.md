# Designs in XAML

A form or user control can keep its design in XAML, `Form1.Designer.xaml`, instead of the code of
`InitializeComponent`. The file is embedded in the assembly and nested under `Form1.cs`; `XamlLoader` reads it when the
form is created and does what the generated code does, in the same order. It is another way to write the same Windows
Forms design: the controls, properties and events are those of `System.Windows.Forms`, not WPF's.

```xml
<Form x:Class="MyApp.CustomerForm"
      xmlns="http://schemas.winforms-nt.org/xaml"
      xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
      Text="Customer" ClientSize="400, 200" AcceptButton="{x:Reference saveButton}">
  <Form.Components>
    <ToolTip x:Name="toolTip1" />
    <BindingSource x:Name="customers" />
  </Form.Components>
  <TextBox x:Name="nameBox" Location="12, 12" Size="200, 23" Text="{Binding Name, Source={x:Reference customers}}" />
  <Button x:Name="saveButton" Location="12, 48" Text="Save" toolTip1.ToolTip="Saves the customer" Click="saveButton_Click" />
</Form>
```

The designer file declares the fields, as always, and loads the design:

```csharp
partial class CustomerForm
{
    private System.ComponentModel.IContainer components = null;

    private void InitializeComponent()
    {
        components = XamlLoader.Load(this, typeof(CustomerForm));
    }

    private ToolTip toolTip1;
    private BindingSource customers;
    private TextBox nameBox;
    private Button saveButton;
}
```

`typeof(CustomerForm)` is the class that owns the XAML, not `GetType()`. In Visual Basic it is
`components = System.Windows.Forms.XamlLoader.Load(Me, GetType(CustomerForm))`; `WithEvents` fields and `Handles` work,
and `x:Class` can be left out (the source of a VB class does not show the root namespace).

The [WinForms-NT designer](https://github.com/iceteagroup/WinForms-NT-Designer) opens, edits and saves these forms and
converts a design between code and XAML. New ones: `dotnet new winforms-nt-form --design xaml` (also `usercontrol`,
`inheritedform` and `inheritedusercontrol`; C# and `-lang VB`).

## The project

Nothing to add: the package embeds every `*.Designer.xaml` as `Folder/Form1.Designer.xaml` and nests it under
`Form1.cs` or `Form1.vb` (`packaging/buildTransitive/WinFormsNT.Xaml.targets`). `EnableDefaultWinFormsNTXamlItems=false`
turns that off; add the files yourself then:

```xml
<EmbeddedResource Include="Form1.Designer.xaml" DependentUpon="Form1.cs" />
```

The design of a class is the resource `Form1.Designer.xaml` whose `x:Class` is that class, in any folder.

## The format

| XAML | Code |
|---|---|
| `<Button x:Name="ok" Text="OK" />` in `<Form>` or `<Panel>` | the field `ok`, `ok.Name = "ok"`, `Controls.Add(ok)` |
| `<Form.Components>` | the components that are not controls (`new ToolTip(components)`) |
| `Size="75, 23"`, `Anchor="Top, Left"`, `BackColor="Control"`, `Font="Segoe UI, 9pt"` | the text of the property's type converter, in the invariant culture; enumeration names separated by commas |
| `Click="ok_Click"` | `ok.Click += ok_Click` |
| `<ListView.Columns>…</ListView.Columns>` | `Columns.AddRange(…)` |
| `<SplitContainer.Panel1 BackColor="White">…` | the properties and controls of `splitContainer1.Panel1` |
| `FlatAppearance.BorderSize="3"` | `button1.FlatAppearance.BorderSize = 3` |
| `TableLayoutPanel.Column="0" TableLayoutPanel.Row="1"`, `FlowLayoutPanel.FlowBreak="True"` | the extended properties of the container |
| `Nt.Material="Glass"` | `Nt.SetMaterial(…)`, a property a static class adds to every control (docs/MATERIALS.md) |
| `toolTip1.ToolTip="…"` | `toolTip1.SetToolTip(…)`, and the same for every extender provider |
| `{x:Reference ok}`, `{x:Reference split.Panel1}` | another component, or a property of it |
| `{Binding Name, Source={x:Reference customers}, FormattingEnabled=True, …}` | `DataBindings.Add(new Binding(…))`; also `DataSourceUpdateMode`, `ControlUpdateMode`, `NullValue`, `DataSourceNullValue`, `FormatString`, `FormatInfo` |
| `{x:Static p:Resources.logo}`, `{x:Type local:Customer}`, `{x:Null}` | a static member, `typeof`, `null` |
| `{Resource ok.Image}` | an entry of `Form1.resx` |
| `x:Localizable="True"` on the root | `resources.ApplyResources(…)` for the form (`$this`) and every named component |
| `x:ChildIndex="0"` | `Controls.SetChildIndex(…)` |
| `<x:String>Italy</x:String>` | a value in a collection (`x:Int32`, `x:Double`, …) |
| `xmlns:my="clr-namespace:My.Controls;assembly=MyControls"` | the types of another namespace; without `assembly=`, of the project |
| `Text="{}{0} items"` | the text `{0} items`: `{}` escapes a value that starts with a brace |

The order of the attributes does not matter: they are assigned in the order of the designer (alphabetical, then the
extended properties, then the events). What XAML cannot express stays in `InitializeComponent`, after the `Load` line.

## Visual inheritance

The base form and the derived form can each be designed in code or in XAML, in any combination. An element whose
`x:Name` is an accessible field of a base class changes the inherited component instead of creating one:

```xml
<Form x:Class="MyApp.CustomerForm" …>
  <Panel x:Name="bodyPanel" BackColor="White">
    <TextBox x:Name="notes" x:ChildIndex="0" Dock="Fill" />
  </Panel>
  <Button x:Name="okButton" Text="Save" />
</Form>
```

`bodyPanel` and `okButton` stay where the base class put them. An inherited component inside an element that this
form creates moves there. The root element can be `<Form>`, or the base class with a prefix (`<base:BaseForm>`).

## Mistakes

`XamlLoadException` names the resource, the line and the position: an unknown property, a value that does not convert, a
handler with the wrong arguments, a control that is private in the base class, a field of another type.

## Trimmed and AOT applications

The types and members of the XAML are found by name, by reflection, and the fields are declared but only assigned by the
loader: the trimmer cannot see what the design uses. Keep the assemblies whose types it names
(`<TrimmerRootAssembly Include="System.Windows.Forms" />` and the application's own), or keep the design in code.

## Tests

`tests/System.Windows.Forms.Tests/Xaml`: the same forms in code and in XAML, compared property by property, collection
by collection, binding by binding and handler by handler, with visual inheritance in every combination, localization and
the mistakes above.
