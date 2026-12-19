// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace FluentMarkup;

/// <summary>
///  A customer editor and a small dashboard, written in fluent markup (docs/MARKUP.md): no designer file, no
///  InitializeComponent; the layout, the bindings, the styles and the event handlers are one expression, which hot
///  reload runs again after a code change (<c>dotnet watch</c>).
/// </summary>
internal sealed class MainForm : Form, IMarkupView
{
    private static readonly Style<Label> s_fieldLabel = new(l => l.AutoSize(true).CenterVertical().Margin(0, 6, 12, 6));
    private static readonly Style<Control> s_field = new(c => c.FillHorizontal().Margin(0, 4, 0, 4));
    private static readonly Style<ButtonBase> s_primary = new(b => b
        .FlatStyle(FlatStyle.Flat)
        .Background(Color.FromArgb(37, 99, 235))
        .Foreground(Color.White)
        .Bold());

    private readonly CustomerViewModel _customer = new();

    public MainForm()
    {
        this.Text("Fluent markup")
            .ClientSize(new Size(980, 600))
            .StartPosition(FormStartPosition.CenterScreen)
            .Padding(16);
        Build();
    }

    /// <summary>The content; hot reload (dotnet watch) runs it again after a code change (IMarkupView).</summary>
    public void Build()
    {
        this.DataContext(_customer)
            .Children(
                new TableLayoutPanel()
                    .DockFill()
                    .Columns(Stars(1), Stars(1))
                    .Rows(Auto, Star, Auto)
                    .Children(Header(), CustomerEditor().Cell(1, 0), Dashboard().Cell(1, 1), Buttons().Cell(2, 0).ColumnSpan(2)));
    }

    private Control Header() => new FlowLayoutPanel()
        .Cell(0, 0).ColumnSpan(2)
        .AutoSize(true).FillHorizontal().Margin(0, 0, 0, 12)
        .Children(
            new Label().Bind(nameof(CustomerViewModel.Name), format: "{0}").AutoSize(true).Font(size: 18, bold: true),
            new ChipLabel().Text("VIP").Tone(ChipTone.Success).Variant(ChipVariant.Soft).ShowDot().Margin(12, 8, 0, 0)
                .Bind(nameof(Visible), nameof(CustomerViewModel.Vip)));

    private Control CustomerEditor() => new GroupBox()
        .Text("Customer")
        .Fill().Margin(0, 0, 8, 0).Padding(12)
        .Children(
            new TableLayoutPanel()
                .DockFill()
                .Columns(Auto, Star)
                .Rows(Auto, Auto, Auto, Auto, Auto, Auto, Star)
                .Children(
                    new Label().Text("Name").Style(s_fieldLabel).Cell(0, 0),
                    new TextBox().Bind((CustomerViewModel c) => c.Name).Style(s_field).Cell(0, 1),
                    new Label().Text("Email").Style(s_fieldLabel).Cell(1, 0),
                    new TextBox().Bind((CustomerViewModel c) => c.Email).Style(s_field).Cell(1, 1),
                    new Label().Text("Country").Style(s_fieldLabel).Cell(2, 0),
                    new ComboBox().DropDownStyle(ComboBoxStyle.DropDownList).Items(CustomerViewModel.Countries)
                        .Bind(nameof(ComboBox.SelectedItem), nameof(CustomerViewModel.Country)).Style(s_field).Cell(2, 1),
                    new Label().Text("Credit limit").Style(s_fieldLabel).Cell(3, 0),
                    new NumericUpDown().Maximum(100_000).Increment(500).ThousandsSeparator()
                        .Bind(nameof(CustomerViewModel.CreditLimit)).Style(s_field).Cell(3, 1),
                    new Label().Text("Credit used").Style(s_fieldLabel).Cell(4, 0),
                    new NumericUpDown().Maximum(100_000).Increment(250).ThousandsSeparator()
                        .Bind(nameof(CustomerViewModel.CreditUsed)).Style(s_field).Cell(4, 1),
                    new CheckBox().Text("VIP customer").Bind(nameof(CheckBox.Checked), nameof(CustomerViewModel.Vip))
                        .AutoSize(true).Cell(5, 1).Margin(0, 8, 0, 0)));

    private Control Dashboard() => new TableLayoutPanel()
        .Fill().Margin(8, 0, 0, 0)
        .Columns(Star, Star)
        .Rows(Auto, Auto, Star)
        .Children(
            new KpiPanel().Title("Credit used").Icon("wallet").Tone(KpiTone.Primary)
                .Bind(nameof(CustomerViewModel.CreditUsed), format: "{0:N0} €")
                .Height(110).Fill().Cell(0, 0),
            new KpiPanel().Title("Credit limit").Tone(KpiTone.Neutral)
                .Bind(nameof(CustomerViewModel.CreditLimit), format: "{0:N0} €")
                .Height(110).Fill().Cell(0, 1),
            new MeterBar().Label("Credit use").Format("{0:0}%").Maximum(100)
                .Thresholds(new MeterThreshold().From(70).Tone(MeterTone.Warning), new MeterThreshold().From(90).Tone(MeterTone.Danger))
                .Bind(nameof(CustomerViewModel.CreditUse))
                .FillHorizontal().Margin(3, 12, 3, 12).Cell(1, 0).ColumnSpan(2),
            new ChartView().Title("Orders per month")
                .Series(
                    new ChartSeries().Name("2026").ChartType(ChartType.Column).Points(Months([12, 18, 15, 22, 27, 25])),
                    new ChartSeries().Name("2025").ChartType(ChartType.Line).Smooth().Points(Months([10, 12, 14, 16, 18, 21])))
                .Fill().Cell(2, 0).ColumnSpan(2));

    private Control Buttons() => new FlowLayoutPanel()
        .FlowDirection(FlowDirection.RightToLeft)
        .AutoSize(true).FillHorizontal().Margin(0, 12, 0, 0)
        .Children(
            new Button().Text("Save").Size(110, 34).Style(s_primary).BindCommand((CustomerViewModel vm) => vm.SaveCommand),
            new Button().Text("Clear").Size(110, 34).BindCommand((CustomerViewModel vm) => vm.ResetCommand),
            new Button().Text("Dark theme").Size(110, 34)
                .OnClick(b => Application.SetTheme(b.Text == "Dark theme" ? "dark" : "light"))
                .Themed((b, dark) => b.Text = dark ? "Light theme" : "Dark theme"),
            new Label().Bind(nameof(CustomerViewModel.Status)).AutoSize(true).Margin(0, 10, 16, 0));

    private static ChartPoint[] Months(double[] values) =>
        values.Select((v, i) => new ChartPoint().Category(new DateTime(2026, i + 1, 1).ToString("MMM")).Value(v)).ToArray();
}
