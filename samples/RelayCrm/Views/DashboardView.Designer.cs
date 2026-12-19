// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Services;

namespace RelayCrm.Views
{
	partial class DashboardView
	{
		private Panel panelHeader;
		private Label labelGreeting;
		private Label labelPeriod;
		private RcButton buttonRefresh;
		private SegmentedButton segmentedPeriod;
		private Panel panelScroll;
		private TableLayoutPanel tableMain, tableKpis, tableCharts, tableLists, tableGrids;
		private KpiPanel kpiPipeline, kpiWon, kpiWinRate, kpiAverage;
		private Card groupPipeline, groupWon, groupOwners, groupTasks, groupActivity, groupClosing, groupAccounts;
		private ChartView chartPipeline, chartWon, chartOwners;
		private ActionCardList listTasks;
		private Timeline timelineActivity;
		private EmptyState emptyTasks, emptyActivity, emptyClosing, emptyAccounts;
		private DataGridView gridClosing, gridAccounts;

		private void InitializeComponent()
		{
			SuspendLayout();

			// panelHeader: the greeting and the period on the left, refresh and the period selector on the right.
			this.panelHeader = new Panel { Name = "panelHeader", Dock = DockStyle.Top, Height = 64, Padding = new Padding(22, 14, 22, 6), BackColor = Color.Transparent };
			this.labelGreeting = Ui.Label("labelGreeting", "Overview", "card-title", DockStyle.Left);
			this.labelGreeting.Font = Rc.Font(16, 600);
			this.labelGreeting.Width = 300;
			this.labelPeriod = Ui.Label("labelPeriod", "", "muted", DockStyle.Fill);
			this.labelPeriod.Padding = new Padding(12, 0, 0, 0);
			this.buttonRefresh = new RcButton { Name = "buttonRefresh", ImageSource = "arrow-clockwise", Display = ButtonDisplay.Icon, Text = "Refresh", Dock = DockStyle.Right, Width = 40, ToolTipText = "Refresh", AccessibleName = "Refresh" };
			this.buttonRefresh.Click += buttonRefresh_Click;
			this.segmentedPeriod = new SegmentedButton { Name = "segmentedPeriod", Dock = DockStyle.Right, Width = 344, Padding = new Padding(12, 2, 0, 2), Font = Rc.Body };
			this.segmentedPeriod.Items.Add(new Segment { Text = "This month" });
			this.segmentedPeriod.Items.Add(new Segment { Text = "Quarter" });
			this.segmentedPeriod.Items.Add(new Segment { Text = "Year" });
			this.segmentedPeriod.SelectedIndex = 0;
			this.segmentedPeriod.SelectedIndexChanged += segmentedPeriod_SelectedIndexChanged;
			this.panelHeader.Controls.Add(this.labelPeriod);
			this.panelHeader.Controls.Add(this.labelGreeting);
			this.panelHeader.Controls.Add(this.buttonRefresh);
			this.panelHeader.Controls.Add(this.segmentedPeriod);

			// the KPI tiles.
			this.kpiPipeline = Kpi("kpiPipeline", "Open pipeline", "funnel", KpiTone.Primary);
			this.kpiWon = Kpi("kpiWon", "Won revenue", "trophy", KpiTone.Success);
			this.kpiWon.TrendFormat = "+0.#'%';-0.#'%';0'%'";
			this.kpiWinRate = Kpi("kpiWinRate", "Win rate", "bullseye", KpiTone.Warning);
			this.kpiWinRate.Value = "0%";
			this.kpiAverage = Kpi("kpiAverage", "Average deal size", "cash-stack", KpiTone.Neutral);
			this.tableKpis = Table("tableKpis", this.kpiPipeline, this.kpiWon, this.kpiWinRate, this.kpiAverage);

			// the charts.
			this.chartPipeline = Chart("chartPipeline", "No open deals", ChartLegend.Hidden, (ChartType.Bar, ChartColors.Indigo));
			this.chartWon = Chart("chartWon", "No won deals", ChartLegend.Bottom, (ChartType.Column, ChartColors.Indigo), (ChartType.Column, ChartColors.Neutral));
			this.chartWon.Tooltip = ChartTooltip.Shared;
			this.chartOwners = Chart("chartOwners", "No open deals", ChartLegend.Hidden, (ChartType.Bar, ChartColors.Indigo));
			this.groupPipeline = Group("groupPipeline", "Pipeline by stage (open deals)", this.chartPipeline);
			this.groupWon = Group("groupWon", "Won revenue", this.chartWon);
			this.groupOwners = Group("groupOwners", "Open deals by owner", this.chartOwners);
			this.tableCharts = Table("tableCharts", this.groupPipeline, this.groupWon, this.groupOwners);

			// my tasks today and the recent activity.
			this.listTasks = new ActionCardList { Name = "listTasks", Dock = DockStyle.Fill, ItemHeight = 80, ItemSpacing = 8, Font = Rc.Body };
			this.listTasks.ItemClick += listTasks_ItemClick;
			this.emptyTasks = Ui.Empty("emptyTasks", "check2-square", "You are all caught up.", "No open tasks are due today.");
			this.groupTasks = Group("groupTasks", "My tasks today", this.emptyTasks, this.listTasks);
			this.groupTasks.LinkText = "View all";
			this.groupTasks.LinkClicked += linkTasksAll_LinkClicked;

			this.timelineActivity = new Timeline { Name = "timelineActivity", HasMoreItems = false, Dock = DockStyle.Fill, TimeFormat = "MMM d, HH:mm", Font = Rc.Body };
			this.timelineActivity.ItemClick += timelineActivity_ItemClick;
			this.emptyActivity = Ui.Empty("emptyActivity", "calendar-event", "No recent activity.", "Calls, emails, meetings and notes appear here.");
			this.groupActivity = Group("groupActivity", "Recent activity", this.emptyActivity, this.timelineActivity);
			this.groupActivity.LinkText = "View all";
			this.groupActivity.LinkClicked += linkActivityAll_LinkClicked;
			this.tableLists = Table("tableLists", this.groupTasks, this.groupActivity);

			// deals closing soon and the top accounts.
			this.gridClosing = Ui.Grid("gridClosing",
				Ui.Column(new DataGridViewSubtitleColumn { SubtitleMember = "CompanyName" }, "colClosingDeal", "Deal", "Title", 140, fill: true),
				Ui.Column("colClosingAmount", "Amount", "Amount", 90, "C0", right: true),
				Ui.Column("colClosingDate", "Close date", "CloseDate", 90, "MMM d"),
				Ui.Column(new DataGridViewMeterColumn { Maximum = 100, ShowText = true, TextMember = "ProbabilityText" }, "colClosingProbability", "Probability", "Probability", 120));
			this.gridClosing.RowTemplate.Height = 48;
			this.gridClosing.CellDoubleClick += gridClosing_CellDoubleClick;
			this.emptyClosing = Ui.Empty("emptyClosing", "briefcase", "No deals closing soon.");
			this.groupClosing = Group("groupClosing", "Deals closing soon", this.emptyClosing, this.gridClosing);

			this.gridAccounts = Ui.Grid("gridAccounts",
				Ui.Column(new DataGridViewAvatarColumn { Shape = AvatarShape.Rounded, TextMember = "Company" }, "colAccountCompany", "Company", "Company", 140, fill: true),
				Ui.Column("colAccountRevenue", "Won revenue", "WonRevenue", 110, "C0", right: true),
				Ui.Column("colAccountDeals", "Deals", "Deals", 64, right: true));
			this.gridAccounts.RowTemplate.Height = 48;
			this.gridAccounts.CellDoubleClick += gridAccounts_CellDoubleClick;
			this.emptyAccounts = Ui.Empty("emptyAccounts", "building", "No won revenue in this period.");
			this.groupAccounts = Group("groupAccounts", "Top accounts", this.emptyAccounts, this.gridAccounts);
			this.tableGrids = Table("tableGrids", this.groupClosing, this.groupAccounts);

			// tableMain: the four rows in a scrolling panel.
			this.tableMain = new TableLayoutPanel { Name = "tableMain", Dock = DockStyle.Top, ColumnCount = 1, RowCount = 4, Padding = new Padding(16, 4, 16, 16), BackColor = Color.Transparent };
			this.tableMain.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			for (int i = 0; i < 4; i++)
				this.tableMain.RowStyles.Add(new RowStyle(SizeType.Absolute, 320));
			this.tableMain.Controls.Add(this.tableKpis, 0, 0);
			this.tableMain.Controls.Add(this.tableCharts, 0, 1);
			this.tableMain.Controls.Add(this.tableLists, 0, 2);
			this.tableMain.Controls.Add(this.tableGrids, 0, 3);

			this.panelScroll = new Panel { Name = "panelScroll", Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.Transparent };
			this.panelScroll.Controls.Add(this.tableMain);

			Name = "DashboardView";
			Size = new Size(1000, 640);
			Controls.Add(this.panelScroll);
			Controls.Add(this.panelHeader);
			this.Look = "page";
			ResumeLayout(false);
		}

		private KpiPanel Kpi(string name, string title, string icon, KpiTone tone)
		{
			KpiPanel kpi = new()
			{
				Name = name,
				Title = title,
				Icon = Glyphs.Uri(icon, 20, Rc.Primary),
				Tone = tone,
				Value = "$0",
				Visual = KpiVisual.Sparkline,
				Clickable = true,
				Dock = DockStyle.Fill,
				Margin = new Padding(6),
				Font = Rc.Body,
				Tag = icon,
			};
			kpi.Click += kpi_Click;
			return kpi;
		}

		private static ChartView Chart(string name, string emptyState, ChartLegend legend, params (ChartType Type, Color Color)[] series)
		{
			ChartView chart = new() { Name = name, Dock = DockStyle.Fill, EmptyState = emptyState, Legend = legend };
			foreach ((ChartType type, Color color) in series)
				chart.Series.Add(new ChartSeries { ChartType = type, Color = color });
			return chart;
		}

		private static Card Group(string name, string text, params Control[] content)
		{
			Card card = new() { Name = name, Text = text, Dock = DockStyle.Fill, Margin = new Padding(6), Padding = new Padding(10, 4, 10, 10) };
			card.Controls.AddRange(content);
			return card;
		}

		private static TableLayoutPanel Table(string name, params Control[] cards)
		{
			TableLayoutPanel table = new() { Name = name, Dock = DockStyle.Fill, Margin = new Padding(0), ColumnCount = cards.Length, RowCount = 1, BackColor = Color.Transparent };
			for (int i = 0; i < cards.Length; i++)
			{
				table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cards.Length));
				table.Controls.Add(cards[i], i, 0);
			}

			table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			return table;
		}
	}
}
