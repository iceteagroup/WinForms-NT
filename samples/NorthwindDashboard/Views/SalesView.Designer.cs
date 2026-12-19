///////////////////////////////////////////////////////////////////////////////
//
// (C) 2026 ICE TEA GROUP LLC - ALL RIGHTS RESERVED
//
//
//
// ALL INFORMATION CONTAINED HEREIN IS, AND REMAINS
// THE PROPERTY OF ICE TEA GROUP LLC AND ITS SUPPLIERS, IF ANY.
// THE INTELLECTUAL PROPERTY AND TECHNICAL CONCEPTS CONTAINED
// HEREIN ARE PROPRIETARY TO ICE TEA GROUP LLC AND ITS SUPPLIERS
// AND MAY BE COVERED BY U.S. AND FOREIGN PATENTS, PATENT IN PROCESS, AND
// ARE PROTECTED BY TRADE SECRET OR COPYRIGHT LAW.
//
// DISSEMINATION OF THIS INFORMATION OR REPRODUCTION OF THIS MATERIAL
// IS STRICTLY FORBIDDEN UNLESS PRIOR WRITTEN PERMISSION IS OBTAINED
// FROM ICE TEA GROUP LLC.
//

///////////////////////////////////////////////////////////////////////////////

using NorthwindDashboard.Controls;

namespace NorthwindDashboard.Views
{
	partial class SalesView
	{
		/// <summary>
		/// Required designer variable.
		/// </summary>
		private System.ComponentModel.IContainer components = null;

		/// <summary>
		/// Clean up any resources being used.
		/// </summary>
		/// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
		protected override void Dispose(bool disposing)
		{
			if (disposing && (components != null))
			{
				components.Dispose();
			}
			base.Dispose(disposing);
		}

		#region Designer generated code

		/// <summary>
		/// Required method for Designer support - do not modify
		/// the contents of this method with the code editor.
		/// </summary>
		private void InitializeComponent()
		{
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(SalesView));
			NorthwindDashboard.Controls.ComponentTool componentTool1 = new NorthwindDashboard.Controls.ComponentTool();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.ChartSeries chartSeries1 = new System.Windows.Forms.ChartSeries();
			System.Windows.Forms.ChartSeries chartSeries2 = new System.Windows.Forms.ChartSeries();
			System.Windows.Forms.ChartSeries chartSeries3 = new System.Windows.Forms.ChartSeries();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle4 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle5 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle6 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle7 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle8 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle9 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle10 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle11 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle12 = new System.Windows.Forms.DataGridViewCellStyle();
			this.layout = new System.Windows.Forms.TableLayoutPanel();
			this.categoryTrendCard = new NorthwindDashboard.Controls.CardPanel();
			this.categoryTrendChart = new System.Windows.Forms.ChartView();
			this.categoryTrendNote = new System.Windows.Forms.Label();
			this.categoryTableCard = new NorthwindDashboard.Controls.CardPanel();
			this.categoryGrid = new System.Windows.Forms.DataGridView();
			this.colCategory = new System.Windows.Forms.DataGridViewSubtitleColumn();
			this.colCategoryRevenue = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colCategoryChange = new System.Windows.Forms.DataGridViewChipColumn();
			this.bridgeCard = new NorthwindDashboard.Controls.CardPanel();
			this.bridgeChart = new System.Windows.Forms.ChartView();
			this.bridgeNote = new System.Windows.Forms.Label();
			this.countriesCard = new NorthwindDashboard.Controls.CardPanel();
			this.countriesChart = new System.Windows.Forms.ChartView();
			this.countriesNote = new System.Windows.Forms.Label();
			this.mixCard = new NorthwindDashboard.Controls.CardPanel();
			this.mixChart = new System.Windows.Forms.ChartView();
			this.mixNote = new System.Windows.Forms.Label();
			this.periodCard = new NorthwindDashboard.Controls.CardPanel();
			this.periodGrid = new System.Windows.Forms.DataGridView();
			this.colPeriod = new System.Windows.Forms.DataGridViewSubtitleColumn();
			this.colPeriodOrders = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colPeriodRevenue = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colPeriodAverage = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colPeriodPrevious = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colPeriodChange = new System.Windows.Forms.DataGridViewChipColumn();
			this.layout.SuspendLayout();
			this.categoryTrendCard.SuspendLayout();
			this.categoryTableCard.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.categoryGrid)).BeginInit();
			this.bridgeCard.SuspendLayout();
			this.countriesCard.SuspendLayout();
			this.mixCard.SuspendLayout();
			this.periodCard.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.periodGrid)).BeginInit();
			this.SuspendLayout();
			//
			// layout
			//
			this.layout.ColumnCount = 12;
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 8.333333F));
			this.layout.Controls.Add(this.categoryTrendCard, 0, 0);
			this.layout.Controls.Add(this.categoryTableCard, 8, 0);
			this.layout.Controls.Add(this.bridgeCard, 0, 1);
			this.layout.Controls.Add(this.countriesCard, 0, 2);
			this.layout.Controls.Add(this.mixCard, 4, 2);
			this.layout.Controls.Add(this.periodCard, 0, 3);
			this.layout.Dock = System.Windows.Forms.DockStyle.Top;
			this.layout.Location = new System.Drawing.Point(0, 0);
			this.layout.Name = "layout";
			this.layout.Padding = new System.Windows.Forms.Padding(16);
			this.layout.RowCount = 4;
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 440F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 360F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 440F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 470F));
			this.layout.SetColumnSpan(this.categoryTrendCard, 8);
			this.layout.SetColumnSpan(this.categoryTableCard, 4);
			this.layout.SetColumnSpan(this.bridgeCard, 12);
			this.layout.SetColumnSpan(this.countriesCard, 4);
			this.layout.SetColumnSpan(this.mixCard, 8);
			this.layout.SetColumnSpan(this.periodCard, 12);
			this.layout.Size = new System.Drawing.Size(1208, 1742);
			this.layout.TabIndex = 0;
			//
			// categoryTrendCard
			//
			this.categoryTrendCard.AppearanceKey = "nw-card";
			this.categoryTrendCard.Controls.Add(this.categoryTrendChart);
			this.categoryTrendCard.Controls.Add(this.categoryTrendNote);
			this.categoryTrendCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.categoryTrendCard.HeaderSize = 46;
			this.categoryTrendCard.Location = new System.Drawing.Point(24, 24);
			this.categoryTrendCard.Margin = new System.Windows.Forms.Padding(8);
			this.categoryTrendCard.Name = "categoryTrendCard";
			this.categoryTrendCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.categoryTrendCard.ShowHeader = true;
			this.categoryTrendCard.Size = new System.Drawing.Size(768, 404);
			this.categoryTrendCard.TabIndex = 0;
			this.categoryTrendCard.Text = "Revenue by category";
			componentTool1.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("download");
			componentTool1.Name = "export";
			componentTool1.ToolTipText = "Download the chart as PNG";
			this.categoryTrendCard.Tools.AddRange(new NorthwindDashboard.Controls.ComponentTool[] {
            componentTool1});
			this.categoryTrendCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.categoryTrendCard_ToolClick);
			//
			// categoryTrendChart
			//
			this.categoryTrendChart.AccessibleName = "Revenue by category over time";
			this.categoryTrendChart.Dock = System.Windows.Forms.DockStyle.Fill;
			this.categoryTrendChart.EmptyState = "No orders in this period";
			this.categoryTrendChart.Location = new System.Drawing.Point(16, 22);
			this.categoryTrendChart.Name = "categoryTrendChart";
			this.categoryTrendChart.Size = new System.Drawing.Size(736, 324);
			this.categoryTrendChart.TabIndex = 1;
			this.categoryTrendChart.YAxis.Format = "N0";
			this.categoryTrendChart.YAxis.Min = 0D;
			this.categoryTrendChart.LegendItemClick += new System.EventHandler<System.Windows.Forms.SeriesPointEventArgs>(this.categoryTrendChart_LegendItemClick);
			//
			// categoryTrendNote
			//
			this.categoryTrendNote.AppearanceKey = "nw-caption";
			this.categoryTrendNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.categoryTrendNote.Location = new System.Drawing.Point(16, 0);
			this.categoryTrendNote.Name = "categoryTrendNote";
			this.categoryTrendNote.Size = new System.Drawing.Size(736, 22);
			this.categoryTrendNote.TabIndex = 0;
			this.categoryTrendNote.Text = "Stacked net revenue per week · select a legend entry to hide a category";
			//
			// categoryTableCard
			//
			this.categoryTableCard.AppearanceKey = "nw-card";
			this.categoryTableCard.Controls.Add(this.categoryGrid);
			this.categoryTableCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.categoryTableCard.HeaderSize = 46;
			this.categoryTableCard.Location = new System.Drawing.Point(808, 24);
			this.categoryTableCard.Margin = new System.Windows.Forms.Padding(8);
			this.categoryTableCard.Name = "categoryTableCard";
			this.categoryTableCard.Padding = new System.Windows.Forms.Padding(4, 0, 4, 8);
			this.categoryTableCard.ShowHeader = true;
			this.categoryTableCard.Size = new System.Drawing.Size(376, 404);
			this.categoryTableCard.TabIndex = 1;
			this.categoryTableCard.Text = "Category performance";
			//
			// categoryGrid
			//
			this.categoryGrid.AllowUserToResizeRows = false;
			this.categoryGrid.AutoGenerateColumns = false;
			this.categoryGrid.BorderStyle = System.Windows.Forms.BorderStyle.None;
			this.categoryGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
			dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			this.categoryGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.categoryGrid.ColumnHeadersHeight = 36;
			this.categoryGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colCategory,
            this.colCategoryRevenue,
            this.colCategoryChange});
			this.categoryGrid.RowTemplate.Height = 41;
			this.categoryGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.categoryGrid.Location = new System.Drawing.Point(4, 0);
			this.categoryGrid.MultiSelect = false;
			this.categoryGrid.Name = "categoryGrid";
			this.categoryGrid.ReadOnly = true;
			this.categoryGrid.RowHeadersVisible = false;
			this.categoryGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.categoryGrid.Size = new System.Drawing.Size(368, 350);
			this.categoryGrid.TabIndex = 0;
			this.categoryGrid.CellDoubleClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.categoryGrid_CellDoubleClick);
			//
			// colCategory
			//
			this.colCategory.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.colCategory.DataPropertyName = "Name";
			this.colCategory.HeaderText = "CATEGORY";
			this.colCategory.Name = "colCategory";
			this.colCategory.SubtitleMember = "ShareText";
			//
			// colCategoryRevenue
			//
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle2.Format = "C0";
			this.colCategoryRevenue.DefaultCellStyle = dataGridViewCellStyle2;
			this.colCategoryRevenue.DataPropertyName = "Revenue";
			dataGridViewCellStyle3.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colCategoryRevenue.HeaderCell.Style = dataGridViewCellStyle3;
			this.colCategoryRevenue.HeaderText = "REVENUE";
			this.colCategoryRevenue.Name = "colCategoryRevenue";
			this.colCategoryRevenue.Width = 96;
			//
			// colCategoryChange
			//
			this.colCategoryChange.DataPropertyName = "ChangeText";
			this.colCategoryChange.HeaderText = "VS. PRIOR";
			this.colCategoryChange.Name = "colCategoryChange";
			this.colCategoryChange.ToneMember = "ChangeTone";
			this.colCategoryChange.Width = 96;
			//
			// bridgeCard
			//
			this.bridgeCard.AppearanceKey = "nw-card";
			this.bridgeCard.Controls.Add(this.bridgeChart);
			this.bridgeCard.Controls.Add(this.bridgeNote);
			this.bridgeCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.bridgeCard.HeaderSize = 46;
			this.bridgeCard.Location = new System.Drawing.Point(24, 444);
			this.bridgeCard.Margin = new System.Windows.Forms.Padding(8);
			this.bridgeCard.Name = "bridgeCard";
			this.bridgeCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.bridgeCard.ShowHeader = true;
			this.bridgeCard.Size = new System.Drawing.Size(1160, 344);
			this.bridgeCard.TabIndex = 2;
			this.bridgeCard.Text = "Revenue bridge";
			//
			// bridgeChart
			//
			this.bridgeChart.AccessibleName = "Revenue change by category";
			this.bridgeChart.Dock = System.Windows.Forms.DockStyle.Fill;
			this.bridgeChart.EmptyState = "Choose 30D, 90D or YTD to compare with an earlier period";
			this.bridgeChart.Legend = System.Windows.Forms.ChartLegend.Hidden;
			this.bridgeChart.Location = new System.Drawing.Point(16, 22);
			this.bridgeChart.Name = "bridgeChart";
			chartSeries1.ChartType = System.Windows.Forms.ChartType.Waterfall;
			chartSeries1.LabelFormat = "{0:C0}";
			chartSeries1.Name = "Revenue change";
			this.bridgeChart.Series.Add(chartSeries1);
			this.bridgeChart.Size = new System.Drawing.Size(1128, 264);
			this.bridgeChart.TabIndex = 1;
			this.bridgeChart.YAxis.Format = "N0";
			//
			// bridgeNote
			//
			this.bridgeNote.AppearanceKey = "nw-caption";
			this.bridgeNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.bridgeNote.Location = new System.Drawing.Point(16, 0);
			this.bridgeNote.Name = "bridgeNote";
			this.bridgeNote.Size = new System.Drawing.Size(1128, 22);
			this.bridgeNote.TabIndex = 0;
			this.bridgeNote.Text = "How each category moved revenue from the comparison period to this period";
			//
			// countriesCard
			//
			this.countriesCard.AppearanceKey = "nw-card";
			this.countriesCard.Controls.Add(this.countriesChart);
			this.countriesCard.Controls.Add(this.countriesNote);
			this.countriesCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.countriesCard.HeaderSize = 46;
			this.countriesCard.Location = new System.Drawing.Point(24, 804);
			this.countriesCard.Margin = new System.Windows.Forms.Padding(8);
			this.countriesCard.Name = "countriesCard";
			this.countriesCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.countriesCard.ShowHeader = true;
			this.countriesCard.Size = new System.Drawing.Size(376, 424);
			this.countriesCard.TabIndex = 3;
			this.countriesCard.Text = "Top countries";
			//
			// countriesChart
			//
			this.countriesChart.AccessibleName = "Revenue by country";
			this.countriesChart.Dock = System.Windows.Forms.DockStyle.Fill;
			this.countriesChart.EmptyState = "No orders in this period";
			this.countriesChart.Legend = System.Windows.Forms.ChartLegend.Hidden;
			this.countriesChart.Location = new System.Drawing.Point(16, 22);
			this.countriesChart.Name = "countriesChart";
			chartSeries2.CategoryMember = "Country";
			chartSeries2.ChartType = System.Windows.Forms.ChartType.Bar;
			chartSeries2.Color = System.Drawing.Color.FromArgb(((int)(((byte)(79)))), ((int)(((byte)(70)))), ((int)(((byte)(229)))));
			chartSeries2.LabelFormat = "{0:C0}";
			chartSeries2.Name = "Revenue";
			chartSeries2.ValueMember = "Revenue";
			this.countriesChart.Series.Add(chartSeries2);
			this.countriesChart.Size = new System.Drawing.Size(344, 344);
			this.countriesChart.TabIndex = 1;
			this.countriesChart.YAxis.Format = "N0";
			this.countriesChart.YAxis.Min = 0D;
			this.countriesChart.PointClick += new System.EventHandler<System.Windows.Forms.SeriesPointEventArgs>(this.countriesChart_PointClick);
			//
			// countriesNote
			//
			this.countriesNote.AppearanceKey = "nw-caption";
			this.countriesNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.countriesNote.Location = new System.Drawing.Point(16, 0);
			this.countriesNote.Name = "countriesNote";
			this.countriesNote.Size = new System.Drawing.Size(344, 22);
			this.countriesNote.TabIndex = 0;
			this.countriesNote.Text = "Ten largest markets · select a bar to see its customers";
			//
			// mixCard
			//
			this.mixCard.AppearanceKey = "nw-card";
			this.mixCard.Controls.Add(this.mixChart);
			this.mixCard.Controls.Add(this.mixNote);
			this.mixCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.mixCard.HeaderSize = 46;
			this.mixCard.Location = new System.Drawing.Point(416, 804);
			this.mixCard.Margin = new System.Windows.Forms.Padding(8);
			this.mixCard.Name = "mixCard";
			this.mixCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.mixCard.ShowHeader = true;
			this.mixCard.Size = new System.Drawing.Size(768, 424);
			this.mixCard.TabIndex = 4;
			this.mixCard.Text = "Product mix";
			//
			// mixChart
			//
			this.mixChart.AccessibleName = "Revenue by product";
			this.mixChart.Dock = System.Windows.Forms.DockStyle.Fill;
			this.mixChart.EmptyState = "No orders in this period";
			this.mixChart.Legend = System.Windows.Forms.ChartLegend.Hidden;
			this.mixChart.Location = new System.Drawing.Point(16, 22);
			this.mixChart.Name = "mixChart";
			chartSeries3.CategoryMember = "Name";
			chartSeries3.ChartType = System.Windows.Forms.ChartType.Treemap;
			chartSeries3.Color = System.Drawing.Color.FromArgb(((int)(((byte)(79)))), ((int)(((byte)(70)))), ((int)(((byte)(229)))));
			chartSeries3.ColorMember = "Change";
			chartSeries3.DownTone = System.Windows.Forms.ChartTone.Neutral;
			chartSeries3.LabelFormat = "{0:C0}";
			chartSeries3.Name = "Revenue";
			chartSeries3.UpTone = System.Windows.Forms.ChartTone.Primary;
			chartSeries3.ValueMember = "Revenue";
			this.mixChart.Series.Add(chartSeries3);
			this.mixChart.Size = new System.Drawing.Size(736, 344);
			this.mixChart.TabIndex = 1;
			this.mixChart.PointClick += new System.EventHandler<System.Windows.Forms.SeriesPointEventArgs>(this.mixChart_PointClick);
			//
			// mixNote
			//
			this.mixNote.AppearanceKey = "nw-caption";
			this.mixNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.mixNote.Location = new System.Drawing.Point(16, 0);
			this.mixNote.Name = "mixNote";
			this.mixNote.Size = new System.Drawing.Size(736, 22);
			this.mixNote.TabIndex = 0;
			this.mixNote.Text = "Top 20 products sized by revenue";
			//
			// periodCard
			//
			this.periodCard.AppearanceKey = "nw-card";
			this.periodCard.Controls.Add(this.periodGrid);
			this.periodCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.periodCard.HeaderSize = 46;
			this.periodCard.Location = new System.Drawing.Point(24, 1244);
			this.periodCard.Margin = new System.Windows.Forms.Padding(8);
			this.periodCard.Name = "periodCard";
			this.periodCard.Padding = new System.Windows.Forms.Padding(4, 0, 4, 8);
			this.periodCard.ShowHeader = true;
			this.periodCard.Size = new System.Drawing.Size(1160, 454);
			this.periodCard.TabIndex = 5;
			this.periodCard.Text = "Revenue by period";
			//
			// periodGrid
			//
			this.periodGrid.AllowUserToResizeRows = false;
			this.periodGrid.AutoGenerateColumns = false;
			this.periodGrid.BorderStyle = System.Windows.Forms.BorderStyle.None;
			this.periodGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
			dataGridViewCellStyle4.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			this.periodGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle4;
			this.periodGrid.ColumnHeadersHeight = 36;
			this.periodGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colPeriod,
            this.colPeriodOrders,
            this.colPeriodRevenue,
            this.colPeriodAverage,
            this.colPeriodPrevious,
            this.colPeriodChange});
			this.periodGrid.RowTemplate.Height = 44;
			this.periodGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.periodGrid.Location = new System.Drawing.Point(4, 0);
			this.periodGrid.MultiSelect = false;
			this.periodGrid.Name = "periodGrid";
			this.periodGrid.ReadOnly = true;
			this.periodGrid.RowHeadersVisible = false;
			this.periodGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.periodGrid.Size = new System.Drawing.Size(1152, 400);
			this.periodGrid.TabIndex = 0;
			//
			// colPeriod
			//
			this.colPeriod.MinimumWidth = 130;
			this.colPeriod.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.colPeriod.DataPropertyName = "Label";
			this.colPeriod.HeaderText = "PERIOD";
			this.colPeriod.Name = "colPeriod";
			this.colPeriod.SubtitleMember = "PeriodText";
			//
			// colPeriodOrders
			//
			dataGridViewCellStyle5.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle5.Format = "N0";
			this.colPeriodOrders.DefaultCellStyle = dataGridViewCellStyle5;
			this.colPeriodOrders.DataPropertyName = "Orders";
			dataGridViewCellStyle6.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colPeriodOrders.HeaderCell.Style = dataGridViewCellStyle6;
			this.colPeriodOrders.HeaderText = "ORDERS";
			this.colPeriodOrders.Name = "colPeriodOrders";
			this.colPeriodOrders.Width = 110;
			//
			// colPeriodRevenue
			//
			dataGridViewCellStyle7.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle7.Format = "C0";
			this.colPeriodRevenue.DefaultCellStyle = dataGridViewCellStyle7;
			this.colPeriodRevenue.DataPropertyName = "Revenue";
			dataGridViewCellStyle8.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colPeriodRevenue.HeaderCell.Style = dataGridViewCellStyle8;
			this.colPeriodRevenue.HeaderText = "REVENUE";
			this.colPeriodRevenue.Name = "colPeriodRevenue";
			this.colPeriodRevenue.Width = 150;
			//
			// colPeriodAverage
			//
			dataGridViewCellStyle9.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle9.Format = "C0";
			this.colPeriodAverage.DefaultCellStyle = dataGridViewCellStyle9;
			this.colPeriodAverage.DataPropertyName = "AverageOrder";
			dataGridViewCellStyle10.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colPeriodAverage.HeaderCell.Style = dataGridViewCellStyle10;
			this.colPeriodAverage.HeaderText = "AVERAGE ORDER";
			this.colPeriodAverage.Name = "colPeriodAverage";
			this.colPeriodAverage.Width = 150;
			//
			// colPeriodPrevious
			//
			dataGridViewCellStyle11.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle11.Format = "C0";
			this.colPeriodPrevious.DefaultCellStyle = dataGridViewCellStyle11;
			this.colPeriodPrevious.DataPropertyName = "PreviousRevenue";
			dataGridViewCellStyle12.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colPeriodPrevious.HeaderCell.Style = dataGridViewCellStyle12;
			this.colPeriodPrevious.HeaderText = "COMPARISON";
			this.colPeriodPrevious.Name = "colPeriodPrevious";
			this.colPeriodPrevious.Width = 150;
			//
			// colPeriodChange
			//
			this.colPeriodChange.DataPropertyName = "ChangeText";
			this.colPeriodChange.HeaderText = "CHANGE";
			this.colPeriodChange.Name = "colPeriodChange";
			this.colPeriodChange.ToneMember = "ChangeTone";
			this.colPeriodChange.Width = 120;
			//
			// SalesView
			//
			this.AppearanceKey = "nw-view";
			this.AutoScroll = true;
			this.Controls.Add(this.layout);
			this.Name = "SalesView";
			this.Size = new System.Drawing.Size(1208, 828);
			this.Text = "Sales";
			this.layout.ResumeLayout(false);
			this.categoryTrendCard.ResumeLayout(false);
			this.categoryTableCard.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.categoryGrid)).EndInit();
			this.bridgeCard.ResumeLayout(false);
			this.countriesCard.ResumeLayout(false);
			this.mixCard.ResumeLayout(false);
			this.periodCard.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.periodGrid)).EndInit();
			this.ResumeLayout(false);

		}

		#endregion

		private System.Windows.Forms.TableLayoutPanel layout;
		private NorthwindDashboard.Controls.CardPanel categoryTrendCard;
		private System.Windows.Forms.ChartView categoryTrendChart;
		private System.Windows.Forms.Label categoryTrendNote;
		private NorthwindDashboard.Controls.CardPanel categoryTableCard;
		private System.Windows.Forms.DataGridView categoryGrid;
		private System.Windows.Forms.DataGridViewSubtitleColumn colCategory;
		private System.Windows.Forms.DataGridViewTextBoxColumn colCategoryRevenue;
		private System.Windows.Forms.DataGridViewChipColumn colCategoryChange;
		private NorthwindDashboard.Controls.CardPanel bridgeCard;
		private System.Windows.Forms.ChartView bridgeChart;
		private System.Windows.Forms.Label bridgeNote;
		private NorthwindDashboard.Controls.CardPanel countriesCard;
		private System.Windows.Forms.ChartView countriesChart;
		private System.Windows.Forms.Label countriesNote;
		private NorthwindDashboard.Controls.CardPanel mixCard;
		private System.Windows.Forms.ChartView mixChart;
		private System.Windows.Forms.Label mixNote;
		private NorthwindDashboard.Controls.CardPanel periodCard;
		private System.Windows.Forms.DataGridView periodGrid;
		private System.Windows.Forms.DataGridViewSubtitleColumn colPeriod;
		private System.Windows.Forms.DataGridViewTextBoxColumn colPeriodOrders;
		private System.Windows.Forms.DataGridViewTextBoxColumn colPeriodRevenue;
		private System.Windows.Forms.DataGridViewTextBoxColumn colPeriodAverage;
		private System.Windows.Forms.DataGridViewTextBoxColumn colPeriodPrevious;
		private System.Windows.Forms.DataGridViewChipColumn colPeriodChange;
	}
}
