// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Services;

namespace RelayCrm.Views
{
	partial class ReportsView
	{
		private ToolStrip toolStrip;
		private ToolStripLabel labelSummary;
		private TabControl tabControl;
		private ChartView chartForecast, chartWinLoss, chartReasons, chartActivity, chartLeadSource;
		private DataGridView gridForecast, gridWinLoss, gridReasons, gridActivity, gridLeadSource;
		private Label labelForecastDescription, labelWinLossDescription, labelActivityDescription, labelLeadSourceDescription;

		private void InitializeComponent()
		{
			SuspendLayout();

			this.labelSummary = Ui.ToolLabel("labelSummary", "Reports");
			this.labelSummary.Font = Rc.BodyStrong;
			this.labelSummary.ForeColor = Rc.Text;
			ToolStripButton buttonExport = Ui.ToolButton("buttonExport", "Export CSV...", "download", buttonExport_Click);
			buttonExport.Alignment = ToolStripItemAlignment.Right;
			ToolStripButton buttonRefresh = Ui.ToolButton("buttonRefresh", "Refresh", "arrow-clockwise", buttonRefresh_Click);
			buttonRefresh.Alignment = ToolStripItemAlignment.Right;
			this.toolStrip = Ui.ToolBar("toolStrip", this.labelSummary, buttonRefresh, buttonExport);

			// Sales forecast: the pipeline and the weighted pipeline per month.
			this.chartForecast = Chart("chartForecast", ("Total pipeline", ChartType.Column, ChartColors.Neutral), ("Weighted", ChartType.Column, ChartColors.Indigo));
			this.gridForecast = Grid("gridForecast",
				Ui.Column("colForecastMonth", "Month", "Month", 120, fill: true),
				Ui.Column("colForecastDeals", "Open deals", "Deals", 100, right: true),
				Ui.Column("colForecastPipeline", "Total pipeline", "Pipeline", 140, "C0", right: true),
				Ui.Column("colForecastWeighted", "Weighted pipeline", "Weighted", 140, "C0", right: true));
			this.labelForecastDescription = Description("labelForecastDescription", "Open deals by expected close month for the next 6 months; weighted = amount × probability.");
			TabPage tabForecast = Page("tabForecast", "Sales forecast", this.labelForecastDescription, Split("splitForecast", this.chartForecast, this.gridForecast));

			// Win/loss analysis: won and lost per month, and the lost reasons.
			this.chartWinLoss = Chart("chartWinLoss", ("Won", ChartType.Column, ChartColors.Indigo), ("Lost", ChartType.Column, ChartColors.Neutral));
			this.chartReasons = Chart("chartReasons", ("Lost deals", ChartType.Bar, ChartColors.Indigo));
			this.gridWinLoss = Grid("gridWinLoss",
				Ui.Column("colWinLossMonth", "Month", "Month", 90, fill: true),
				Ui.Column("colWinLossWon", "Won", "Won", 60, right: true),
				Ui.Column("colWinLossLost", "Lost", "Lost", 60, right: true),
				Ui.Column("colWinLossWonValue", "Won value", "WonValue", 105, "C0", right: true),
				Ui.Column("colWinLossLostValue", "Lost value", "LostValue", 105, "C0", right: true),
				Ui.Column("colWinLossRate", "Win rate", "WinRate", 80, "0.#'%'", right: true));
			DataGridViewMeterColumn colReasonShare = Ui.Column(new DataGridViewMeterColumn { Maximum = 100, ShowText = true }, "colReasonShare", "Share", "Share", 120);
			colReasonShare.DefaultCellStyle.Format = "0.#'%'";
			this.gridReasons = Grid("gridReasons",
				Ui.Column("colReason", "Lost reason", "Reason", 120, fill: true),
				Ui.Column("colReasonDeals", "Deals", "Deals", 70, right: true),
				Ui.Column("colReasonValue", "Value", "Value", 95, "C0", right: true),
				colReasonShare);
			this.labelWinLossDescription = Description("labelWinLossDescription", "Deals won and lost per month over the last 12 months, and why deals were lost.");
			TabPage tabWinLoss = Page("tabWinLoss", "Win/loss analysis", this.labelWinLossDescription,
				Split("splitWinLoss", Pair("tableWinLossCharts", this.chartWinLoss, this.chartReasons), Pair("tableWinLossGrids", this.gridWinLoss, this.gridReasons)));

			// Activity per user: calls, emails, meetings and notes stacked.
			this.chartActivity = Chart("chartActivity",
				("Calls", ChartType.StackedColumn, ChartColors.Indigo), ("Emails", ChartType.StackedColumn, ChartColors.Sky),
				("Meetings", ChartType.StackedColumn, ChartColors.Emerald), ("Notes", ChartType.StackedColumn, ChartColors.Amber));
			this.gridActivity = Grid("gridActivity",
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "User" }, "colActivityUser", "User", "User", 140, fill: true),
				Ui.Column("colActivityCalls", "Calls", "Calls", 80, right: true),
				Ui.Column("colActivityEmails", "Emails", "Emails", 80, right: true),
				Ui.Column("colActivityMeetings", "Meetings", "Meetings", 80, right: true),
				Ui.Column("colActivityNotes", "Notes", "Notes", 80, right: true),
				Ui.Column("colActivityTotal", "Total", "Total", 80, right: true));
			this.labelActivityDescription = Description("labelActivityDescription", "Calls, emails, meetings and notes logged by each user in the last 90 days.");
			TabPage tabActivity = Page("tabActivity", "Activity per user", this.labelActivityDescription, Split("splitActivity", this.chartActivity, this.gridActivity));

			// Lead source conversion: contacts and customers per source.
			this.chartLeadSource = Chart("chartLeadSource", ("Contacts", ChartType.Column, ChartColors.Neutral), ("Customers", ChartType.Column, ChartColors.Indigo));
			this.gridLeadSource = Grid("gridLeadSource",
				Ui.Column("colSource", "Lead source", "Source", 140, fill: true),
				Ui.Column("colSourceContacts", "Contacts", "Contacts", 90, right: true),
				Ui.Column("colSourceCustomers", "Customers", "Customers", 90, right: true),
				Ui.Column("colSourceConversion", "Conversion", "Conversion", 100, "0.#'%'", right: true));
			this.labelLeadSourceDescription = Description("labelLeadSourceDescription", "Contacts per lead source, how many became customers, and the conversion rate.");
			TabPage tabLeadSource = Page("tabLeadSource", "Lead source conversion", this.labelLeadSourceDescription, Split("splitLeadSource", this.chartLeadSource, this.gridLeadSource));

			this.tabControl = new TabControl { Name = "tabControl", Dock = DockStyle.Fill };
			this.tabControl.TabPages.AddRange(new[] { tabForecast, tabWinLoss, tabActivity, tabLeadSource });
			this.tabControl.Look = "tabs";
			this.tabControl.SelectedIndexChanged += tabControl_SelectedIndexChanged;

			Name = "ReportsView";
			Size = new Size(1000, 640);
			Ui.ListCard(this, this.tabControl, this.toolStrip);
			ResumeLayout(false);
		}

		private static ChartView Chart(string name, params (string Name, ChartType Type, Color Color)[] series)
		{
			ChartView chart = new() { Name = name, Dock = DockStyle.Fill, Legend = ChartLegend.Top };
			foreach ((string text, ChartType type, Color color) in series)
				chart.Series.Add(new ChartSeries { Name = text, ChartType = type, Color = color });
			return chart;
		}

		private static DataGridView Grid(string name, params DataGridViewColumn[] columns)
		{
			DataGridView grid = Ui.Grid(name, columns);
			grid.RowTemplate.Height = 36;
			return grid;
		}

		private static Label Description(string name, string text)
		{
			Label label = Ui.Label(name, text, "muted", DockStyle.Top);
			label.Height = 36;
			label.Padding = new Padding(4, 0, 0, 0);
			label.AutoEllipsis = true;
			return label;
		}

		private static SplitContainer Split(string name, Control top, Control bottom)
		{
			SplitContainer split = new() { Name = name, Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Color.Transparent };
			split.Panel1.Controls.Add(top);
			split.Panel2.Controls.Add(bottom);
			split.Resize += (s, e) =>
			{
				if (split.Height > 300 && split.Tag is null)
				{
					split.Tag = "placed";
					split.SplitterDistance = System.Math.Min(330, split.Height / 2 + 20);
				}
			};
			return split;
		}

		private static TableLayoutPanel Pair(string name, Control left, Control right)
		{
			TableLayoutPanel table = new() { Name = name, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent };
			table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
			table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
			table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			table.Controls.Add(left, 0, 0);
			table.Controls.Add(right, 1, 0);
			return table;
		}

		private static TabPage Page(string name, string text, Label description, Control content)
		{
			TabPage page = new(text) { Name = name, Padding = new Padding(8) };
			page.Controls.Add(content);
			page.Controls.Add(description);
			return page;
		}
	}
}
