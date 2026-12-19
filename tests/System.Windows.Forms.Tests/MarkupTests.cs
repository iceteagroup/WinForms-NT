// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Markup;
using static System.Windows.Forms.Markup.GridSize;

namespace System.Windows.Forms.Tests;

/// <summary>The fluent markup layer (System.Windows.Forms.Markup, docs/MARKUP.md).</summary>
public class MarkupTests : HeadlessTest
{
    private sealed class Customer : INotifyPropertyChanged
    {
        private string _name = "";
        private bool _active;
        private decimal _credit;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name { get => _name; set => Set(ref _name, value); }

        public bool Active { get => _active; set => Set(ref _active, value); }

        public decimal Credit { get => _credit; set => Set(ref _credit, value); }

        private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    [Fact]
    public void GeneratedSettersChainAndKeepTheType()
    {
        Button button = new Button().Text("OK").Enabled(false).Name("ok").Width(120).Margin(4, 8);

        Assert.Equal("OK", button.Text);
        Assert.False(button.Enabled);
        Assert.Equal("ok", button.Name);
        Assert.Equal(120, button.Width);
        Assert.Equal(new Padding(4, 8, 4, 8), button.Margin);
    }

    [Fact]
    public void BoolSettersDefaultToTrue()
    {
        CheckBox box = new CheckBox().Checked();
        Assert.True(box.Checked);
        Assert.False(box.Checked(false).Checked);
    }

    [Fact]
    public void CollectionAddersAddItemsInOrder()
    {
        ComboBox combo = new ComboBox().Items("Red", "Green", "Blue").SelectedIndex(1);
        Assert.Equal(["Red", "Green", "Blue"], combo.Items.Cast<object>());
        Assert.Equal("Green", combo.SelectedItem);

        MenuStrip menu = new MenuStrip().Items(
            new ToolStripMenuItem().Text("File").DropDownItems(
                new ToolStripMenuItem().Text("Open"),
                new ToolStripMenuItem().Text("Exit")));
        Assert.Equal(2, ((ToolStripMenuItem)menu.Items[0]).DropDownItems.Count);
    }

    [Fact]
    public void EventHelpersPassTheControl()
    {
        Button? clicked = null;
        Button button = new Button().OnClick(b => clicked = b);
        button.PerformClick();
        Assert.Same(button, clicked);

        int? value = null;
        NumericUpDown number = new NumericUpDown().Maximum(100).OnValueChanged(n => value = (int)n.Value);
        number.Value = 42;
        Assert.Equal(42, value);
    }

    [Fact]
    public void AssignAndInvoke()
    {
        Panel panel = new Panel().Children(
            new Label().Text("A").Assign(out Label a),
            new Label().Invoke(l => l.Text = "B"));

        Assert.Same(a, panel.Controls[0]);
        Assert.Equal("B", panel.Controls[1].Text);
    }

    [Fact]
    public void RowsColumnsAndCells()
    {
        TableLayoutPanel grid = new TableLayoutPanel()
            .Columns(Auto, Star, Stars(2), 120)
            .Rows(Auto, 30)
            .Children(
                new Label().Cell(1, 2).Assign(out Label label),
                new TextBox().Row(0).Column(1, span: 3).Assign(out TextBox text));

        Assert.Equal(4, grid.ColumnCount);
        Assert.Equal(2, grid.RowCount);
        Assert.Equal(SizeType.AutoSize, grid.ColumnStyles[0].SizeType);
        Assert.Equal((SizeType.Percent, 2f), (grid.ColumnStyles[2].SizeType, grid.ColumnStyles[2].Width));
        Assert.Equal((SizeType.Absolute, 120f), (grid.ColumnStyles[3].SizeType, grid.ColumnStyles[3].Width));
        Assert.Equal((SizeType.Absolute, 30f), (grid.RowStyles[1].SizeType, grid.RowStyles[1].Height));
        Assert.Equal(new TableLayoutPanelCellPosition(2, 1), grid.GetCellPosition(label));
        Assert.Equal(new TableLayoutPanelCellPosition(1, 0), grid.GetCellPosition(text));
        Assert.Equal(3, grid.GetColumnSpan(text));
    }

    [Fact]
    public void CellsAreAppliedWhenTheControlIsAddedLater()
    {
        Button button = new Button().Cell(1, 1).RowSpan(2);
        TableLayoutPanel grid = new TableLayoutPanel().Columns(Star, Star).Rows(Star, Star, Star);
        grid.Controls.Add(button);

        Assert.Equal(new TableLayoutPanelCellPosition(1, 1), grid.GetCellPosition(button));
        Assert.Equal(2, grid.GetRowSpan(button));
    }

    [Fact]
    public void AlignmentUsesAnchorsThatCombine()
    {
        Assert.Equal(AnchorStyles.None, new Button().Center().Anchor);
        Assert.Equal(AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom, new Button().Fill().Anchor);
        Assert.Equal(AnchorStyles.Right | AnchorStyles.Bottom, new Button().End().Bottom().Anchor);
        Assert.Equal(AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, new Button().FillHorizontal().Anchor);
        Assert.Equal(AnchorStyles.Top, new Button().CenterHorizontal().Anchor);
        Assert.Equal(DockStyle.Fill, new Panel().DockFill().Dock);
    }

    [Fact]
    public void FontHelpersKeepWhatIsNotGiven()
    {
        Label label = new Label().Font("Arial", 12).Bold();
        Assert.Equal(12, label.Font.Size);
        Assert.True(label.Font.Bold);
        Assert.False(label.Italic().Bold(false).Font.Bold);
        Assert.True(label.Font.Italic);
    }

    [Fact]
    public void BindingsFindTheDataContextOfAnAncestor()
    {
        Customer customer = new() { Name = "Ada", Active = true };
        using Form form = new Form().Children(
            new Panel().Children(
                new TextBox().Bind(nameof(Customer.Name)).Assign(out TextBox name),
                new CheckBox().Bind(nameof(CheckBox.Checked), nameof(Customer.Active)).Assign(out CheckBox active)))
            .DataContext(customer);
        form.Show();
        DoEvents();

        Assert.Equal("Ada", name.Text);
        Assert.True(active.Checked);

        customer.Name = "Grace";
        Assert.Equal("Grace", name.Text);

        name.Text = "Linus";
        Assert.Equal("Linus", customer.Name);
    }

    [Fact]
    public void BindingsFollowANewDataContextAndAnExplicitSource()
    {
        Customer first = new() { Name = "One" }, second = new() { Name = "Two" }, other = new() { Name = "Other" };
        using Form form = new Form().DataContext(first).Children(
            new TextBox().Bind(nameof(Customer.Name)).Assign(out TextBox name),
            new Label().Bind(nameof(Customer.Name), source: other).Assign(out Label label));
        form.Show();
        DoEvents();

        Assert.Equal("One", name.Text);
        form.DataContext(second);
        Assert.Equal("Two", name.Text);
        Assert.Equal("Other", label.Text);
        Assert.Same(second, name.DataContext);
    }

    [Fact]
    public void BindingsConvertAndFormat()
    {
        Customer customer = new() { Name = "ada", Credit = 1234.5m };
        using Form form = new Form().DataContext(customer).Children(
            new Label().Bind(nameof(Customer.Name), convert: v => ((string?)v)?.ToUpperInvariant()).Assign(out Label name),
            new Label().Bind(nameof(Customer.Credit), format: "Credit: {0:0.00}").Assign(out Label credit));
        form.Show();
        DoEvents();

        Assert.Equal("ADA", name.Text);
        Assert.Equal(string.Format(Globalization.CultureInfo.CurrentCulture, "Credit: {0:0.00}", 1234.5m), credit.Text);
    }

    [Fact]
    public void TypedBindingsReadThePathFromTheLambda()
    {
        Customer customer = new() { Name = "Ada", Active = true };
        using Form form = new Form().DataContext(customer).Children(
            new TextBox().Bind((Customer c) => c.Name).Assign(out TextBox name),
            new CheckBox().Bind(nameof(CheckBox.Checked), (Customer c) => c.Active).Assign(out CheckBox active),
            new Label().Bind((Customer c) => c.Name, convert: v => ((string?)v)?.ToUpperInvariant()).Assign(out Label upper));
        form.Show();
        DoEvents();

        Assert.Equal("Ada", name.Text);
        Assert.True(active.Checked);
        Assert.Equal("ADA", upper.Text);
        customer.Name = "Grace";
        Assert.Equal("Grace", name.Text);
    }

    [Fact]
    public void TypedCommandBindingsAndPathParsing()
    {
        CommandHolder holder = new();
        using Form form = new Form().DataContext(holder).Children(
            new Button().BindCommand((CommandHolder h) => h.Save).Assign(out Button save));
        form.Show();
        DoEvents();
        Assert.Same(holder.Save, save.Command);

        Assert.Equal("Name", BindingPath.FromLambda("c => c.Name"));
        Assert.Equal("Customer.City", BindingPath.FromLambda("(Order o) => o.Customer!.City"));
        Assert.Equal("Customer.City", BindingPath.FromLambda("o => o?.Customer?.City"));
        Assert.Equal(string.Empty, BindingPath.FromLambda("x => x"));
        Assert.Throws<ArgumentException>(() => BindingPath.FromLambda("selector"));
        Assert.Throws<ArgumentException>(() => BindingPath.FromLambda("c => c.Name.ToUpper()"));
        Assert.Throws<ArgumentException>(() => BindingPath.FromLambda("c => other.Name"));
        Func<Customer, object?> variable = c => c.Name;
        Assert.Throws<ArgumentException>(() => new Label().Bind(variable));
    }

    private sealed class CommandHolder
    {
        public Input.ICommand Save { get; } = new NoopCommand();

        private sealed class NoopCommand : Input.ICommand
        {
            public event EventHandler? CanExecuteChanged { add { } remove { } }

            public bool CanExecute(object? parameter) => true;

            public void Execute(object? parameter)
            {
            }
        }
    }

    [Fact]
    public void StylesApplyBaseStylesFirstAndWorkOnDerivedTypes()
    {
        Style<Control> baseStyle = new(c => c.BackColor = Color.Red, c => c.ForeColor = Color.White);
        Style<ButtonBase> buttons = new Style<ButtonBase>(b => b.FlatStyle = FlatStyle.Flat).BasedOn(baseStyle).Set(b => b.BackColor = Color.Blue);

        Button button = new Button().Style(buttons);
        CheckBox box = new CheckBox().Style(baseStyle);

        Assert.Equal(Color.Blue, button.BackColor);
        Assert.Equal(Color.White, button.ForeColor);
        Assert.Equal(FlatStyle.Flat, button.FlatStyle);
        Assert.Equal(Color.Red, box.BackColor);
    }

    [Fact]
    public void ModernControlsHaveTheirMethods()
    {
        MeterBar meter = new MeterBar().Maximum(200).Value(150).Label("Disk");
        Assert.Equal(150, meter.Value);

        SegmentedButton segments = new SegmentedButton().Items(
            new Segment().Text("Day"), new Segment().Text("Week"), new Segment().Text("Month")).SelectedIndex(2);
        Assert.Equal("Month", segments.SelectedItem.Text);

        ChartView chart = new ChartView().Title("Sales").Series(
            new ChartSeries().Name("2026").ChartType(ChartType.Column).Fill().Points(
                new ChartPoint().Category("Q1").Value(10), new ChartPoint().Category("Q2").Value(14)));
        Assert.Equal(2, chart.Series[0].Points.Count);
        Assert.True(chart.Series[0].Fill);

        KpiPanel kpi = new KpiPanel().Title("Revenue").Bind(nameof(Customer.Name), source: new Customer { Name = "1.2M" });
        Assert.Equal("Value", MarkupExtensions.DefaultBindingProperty(typeof(KpiPanel)));
    }

    [Fact]
    public void ThemedRunsNowAndOnThemeChanges()
    {
        int calls = 0;
        using Panel panel = new Panel().Themed((p, dark) => { calls++; p.BackColor = dark ? Color.Black : Color.White; });
        Assert.Equal(1, calls);
        try
        {
            Application.SetTheme("windows11-dark");
            Assert.Equal(2, calls);
            Assert.Equal(Color.Black, panel.BackColor);
        }
        finally
        {
            Application.ResetTheme();
        }
    }
}
