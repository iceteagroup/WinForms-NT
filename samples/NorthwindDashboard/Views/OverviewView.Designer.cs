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
	partial class OverviewView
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
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(OverviewView));
			NorthwindDashboard.Controls.ComponentTool componentTool1 = new NorthwindDashboard.Controls.ComponentTool();
			System.Windows.Forms.ChartSeries chartSeries1 = new System.Windows.Forms.ChartSeries();
			System.Windows.Forms.ChartSeries chartSeries2 = new System.Windows.Forms.ChartSeries();
			System.Windows.Forms.ChartSeries chartSeries3 = new System.Windows.Forms.ChartSeries();
			NorthwindDashboard.Controls.ComponentTool componentTool2 = new NorthwindDashboard.Controls.ComponentTool();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle4 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle5 = new System.Windows.Forms.DataGridViewCellStyle();
			this.layout = new System.Windows.Forms.TableLayoutPanel();
			this.revenueKpi = new System.Windows.Forms.KpiPanel();
			this.ordersKpi = new System.Windows.Forms.KpiPanel();
			this.averageKpi = new System.Windows.Forms.KpiPanel();
			this.onTimeKpi = new System.Windows.Forms.KpiPanel();
			this.revenueCard = new NorthwindDashboard.Controls.CardPanel();
			this.revenueChart = new System.Windows.Forms.ChartView();
			this.revenueNote = new System.Windows.Forms.Label();
			this.categoryCard = new NorthwindDashboard.Controls.CardPanel();
			this.categoryChart = new System.Windows.Forms.ChartView();
			this.categoryNote = new System.Windows.Forms.Label();
			this.productsCard = new NorthwindDashboard.Controls.CardPanel();
			this.productsGrid = new System.Windows.Forms.DataGridView();
			this.colProduct = new System.Windows.Forms.DataGridViewSubtitleColumn();
			this.colUnitsTrend = new System.Windows.Forms.DataGridViewSparklineColumn();
			this.colUnits = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colRevenue = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colShare = new System.Windows.Forms.DataGridViewMeterColumn();
			this.colChange = new System.Windows.Forms.DataGridViewChipColumn();
			this.activityCard = new NorthwindDashboard.Controls.CardPanel();
			this.activityTimeline = new System.Windows.Forms.Timeline();
			this.heatmapCard = new NorthwindDashboard.Controls.CardPanel();
			this.ordersHeatmap = new System.Windows.Forms.HeatmapCalendar();
			this.heatmapNote = new System.Windows.Forms.Label();
			this.openOrdersCard = new NorthwindDashboard.Controls.CardPanel();
			this.fulfillmentButton = new NorthwindDashboard.Controls.StyledButton();
			this.dueMeter = new System.Windows.Forms.MeterBar();
			this.stagesMeter = new System.Windows.Forms.MeterBar();
			this.openOrdersCaption = new System.Windows.Forms.Label();
			this.openOrdersValue = new System.Windows.Forms.Label();
			this.layout.SuspendLayout();
			this.revenueCard.SuspendLayout();
			this.categoryCard.SuspendLayout();
			this.productsCard.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.productsGrid)).BeginInit();
			this.activityCard.SuspendLayout();
			this.heatmapCard.SuspendLayout();
			this.openOrdersCard.SuspendLayout();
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
			this.layout.Controls.Add(this.revenueKpi, 0, 0);
			this.layout.Controls.Add(this.ordersKpi, 3, 0);
			this.layout.Controls.Add(this.averageKpi, 6, 0);
			this.layout.Controls.Add(this.onTimeKpi, 9, 0);
			this.layout.Controls.Add(this.revenueCard, 0, 1);
			this.layout.Controls.Add(this.categoryCard, 8, 1);
			this.layout.Controls.Add(this.productsCard, 0, 2);
			this.layout.Controls.Add(this.activityCard, 8, 2);
			this.layout.Controls.Add(this.heatmapCard, 0, 3);
			this.layout.Controls.Add(this.openOrdersCard, 9, 3);
			this.layout.Dock = System.Windows.Forms.DockStyle.Top;
			this.layout.Location = new System.Drawing.Point(0, 0);
			this.layout.Name = "layout";
			this.layout.Padding = new System.Windows.Forms.Padding(16);
			this.layout.RowCount = 4;
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 196F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 360F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 500F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 262F));
			this.layout.SetColumnSpan(this.revenueKpi, 3);
			this.layout.SetColumnSpan(this.ordersKpi, 3);
			this.layout.SetColumnSpan(this.averageKpi, 3);
			this.layout.SetColumnSpan(this.onTimeKpi, 3);
			this.layout.SetColumnSpan(this.revenueCard, 8);
			this.layout.SetColumnSpan(this.categoryCard, 4);
			this.layout.SetColumnSpan(this.productsCard, 8);
			this.layout.SetColumnSpan(this.activityCard, 4);
			this.layout.SetColumnSpan(this.heatmapCard, 9);
			this.layout.SetColumnSpan(this.openOrdersCard, 3);
			this.layout.Size = new System.Drawing.Size(1208, 1350);
			this.layout.TabIndex = 0;
			//
			// revenueKpi
			//
			this.revenueKpi.Clickable = true;
			this.revenueKpi.Dock = System.Windows.Forms.DockStyle.Fill;
			this.revenueKpi.Icon = NorthwindDashboard.Views.DashboardStyle.Icon("revenue", NorthwindDashboard.Controls.Nw.Primary);
			this.revenueKpi.Location = new System.Drawing.Point(24, 24);
			this.revenueKpi.Margin = new System.Windows.Forms.Padding(8);
			this.revenueKpi.Name = "revenueKpi";
			this.revenueKpi.Size = new System.Drawing.Size(278, 180);
			this.revenueKpi.TabIndex = 0;
			this.revenueKpi.Title = "REVENUE";
			this.revenueKpi.TrendFormat = "0.0\'%\';0.0\'%\';0\'%\'";
			this.revenueKpi.Value = "$0";
			this.revenueKpi.Visual = System.Windows.Forms.KpiVisual.Sparkline;
			this.revenueKpi.Click += new System.EventHandler(this.revenueKpi_Click);
			this.revenueKpi.IconClick += new System.EventHandler(this.revenueKpi_Click);
			//
			// ordersKpi
			//
			this.ordersKpi.Clickable = true;
			this.ordersKpi.Dock = System.Windows.Forms.DockStyle.Fill;
			this.ordersKpi.Icon = NorthwindDashboard.Views.DashboardStyle.Icon("cart", NorthwindDashboard.Controls.Nw.Primary);
			this.ordersKpi.Location = new System.Drawing.Point(318, 24);
			this.ordersKpi.Margin = new System.Windows.Forms.Padding(8);
			this.ordersKpi.Name = "ordersKpi";
			this.ordersKpi.Size = new System.Drawing.Size(278, 180);
			this.ordersKpi.TabIndex = 1;
			this.ordersKpi.Title = "ORDERS";
			this.ordersKpi.TrendFormat = "0.0\'%\';0.0\'%\';0\'%\'";
			this.ordersKpi.Value = "0";
			this.ordersKpi.Visual = System.Windows.Forms.KpiVisual.Sparkline;
			this.ordersKpi.Click += new System.EventHandler(this.ordersKpi_Click);
			this.ordersKpi.IconClick += new System.EventHandler(this.ordersKpi_Click);
			//
			// averageKpi
			//
			this.averageKpi.Clickable = true;
			this.averageKpi.Dock = System.Windows.Forms.DockStyle.Fill;
			this.averageKpi.Icon = NorthwindDashboard.Views.DashboardStyle.Icon("tag", NorthwindDashboard.Controls.Nw.Primary);
			this.averageKpi.Location = new System.Drawing.Point(612, 24);
			this.averageKpi.Margin = new System.Windows.Forms.Padding(8);
			this.averageKpi.Name = "averageKpi";
			this.averageKpi.Size = new System.Drawing.Size(278, 180);
			this.averageKpi.TabIndex = 2;
			this.averageKpi.Title = "AVERAGE ORDER";
			this.averageKpi.TrendFormat = "0.0\'%\';0.0\'%\';0\'%\'";
			this.averageKpi.Value = "$0";
			this.averageKpi.Visual = System.Windows.Forms.KpiVisual.Sparkline;
			this.averageKpi.Click += new System.EventHandler(this.revenueKpi_Click);
			this.averageKpi.IconClick += new System.EventHandler(this.revenueKpi_Click);
			//
			// onTimeKpi
			//
			this.onTimeKpi.Clickable = true;
			this.onTimeKpi.Dock = System.Windows.Forms.DockStyle.Fill;
			this.onTimeKpi.Icon = NorthwindDashboard.Views.DashboardStyle.Icon("clock", NorthwindDashboard.Controls.Nw.Primary);
			this.onTimeKpi.Location = new System.Drawing.Point(906, 24);
			this.onTimeKpi.Margin = new System.Windows.Forms.Padding(8);
			this.onTimeKpi.Name = "onTimeKpi";
			this.onTimeKpi.Size = new System.Drawing.Size(278, 180);
			this.onTimeKpi.TabIndex = 3;
			this.onTimeKpi.Title = "SHIPPED ON TIME";
			this.onTimeKpi.Tone = System.Windows.Forms.KpiTone.Success;
			this.onTimeKpi.TrendFormat = "0.0\' pts\';0.0\' pts\';0\' pts\'";
			this.onTimeKpi.Value = "0%";
			this.onTimeKpi.Visual = System.Windows.Forms.KpiVisual.Gauge;
			this.onTimeKpi.Click += new System.EventHandler(this.onTimeKpi_Click);
			this.onTimeKpi.IconClick += new System.EventHandler(this.onTimeKpi_Click);
			//
			// revenueCard
			//
			this.revenueCard.AppearanceKey = "nw-card";
			this.revenueCard.Controls.Add(this.revenueChart);
			this.revenueCard.Controls.Add(this.revenueNote);
			this.revenueCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.revenueCard.HeaderSize = 46;
			this.revenueCard.Location = new System.Drawing.Point(24, 220);
			this.revenueCard.Margin = new System.Windows.Forms.Padding(8);
			this.revenueCard.Name = "revenueCard";
			this.revenueCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.revenueCard.ShowHeader = true;
			this.revenueCard.Size = new System.Drawing.Size(768, 344);
			this.revenueCard.TabIndex = 4;
			this.revenueCard.Text = "Revenue";
			componentTool1.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("download");
			componentTool1.Name = "export";
			componentTool1.ToolTipText = "Download the chart as PNG";
			this.revenueCard.Tools.AddRange(new NorthwindDashboard.Controls.ComponentTool[] {
            componentTool1});
			this.revenueCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.revenueCard_ToolClick);
			//
			// revenueChart
			//
			this.revenueChart.AccessibleName = "Revenue trend";
			this.revenueChart.Dock = System.Windows.Forms.DockStyle.Fill;
			this.revenueChart.EmptyState = "No orders in this period";
			this.revenueChart.Location = new System.Drawing.Point(16, 22);
			this.revenueChart.Name = "revenueChart";
			chartSeries1.CategoryMember = "Label";
			chartSeries1.ChartType = System.Windows.Forms.ChartType.Area;
			chartSeries1.Color = System.Drawing.Color.FromArgb(((int)(((byte)(79)))), ((int)(((byte)(70)))), ((int)(((byte)(229)))));
			chartSeries1.FillOpacity = 0.12D;
			chartSeries1.LabelFormat = "{0:C0}";
			chartSeries1.Name = "This period";
			chartSeries1.Smooth = true;
			chartSeries1.ValueMember = "Revenue";
			chartSeries2.CategoryMember = "Label";
			chartSeries2.Color = System.Drawing.Color.FromArgb(((int)(((byte)(163)))), ((int)(((byte)(173)))), ((int)(((byte)(191)))));
			chartSeries2.LabelFormat = "{0:C0}";
			chartSeries2.LineStyle = System.Windows.Forms.ChartLineStyle.Dashed;
			chartSeries2.Markers = System.Windows.Forms.ChartMarkers.None;
			chartSeries2.Name = "Comparison period";
			chartSeries2.Smooth = true;
			chartSeries2.ValueMember = "PreviousRevenue";
			this.revenueChart.Series.Add(chartSeries1);
			this.revenueChart.Series.Add(chartSeries2);
			this.revenueChart.Size = new System.Drawing.Size(736, 264);
			this.revenueChart.TabIndex = 1;
			this.revenueChart.YAxis.Format = "N0";
			this.revenueChart.YAxis.Min = 0D;
			//
			// revenueNote
			//
			this.revenueNote.AppearanceKey = "nw-caption";
			this.revenueNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.revenueNote.Location = new System.Drawing.Point(16, 0);
			this.revenueNote.Name = "revenueNote";
			this.revenueNote.Size = new System.Drawing.Size(736, 22);
			this.revenueNote.TabIndex = 0;
			this.revenueNote.Text = "Net merchandise value by week";
			//
			// categoryCard
			//
			this.categoryCard.AppearanceKey = "nw-card";
			this.categoryCard.Controls.Add(this.categoryChart);
			this.categoryCard.Controls.Add(this.categoryNote);
			this.categoryCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.categoryCard.HeaderSize = 46;
			this.categoryCard.Location = new System.Drawing.Point(808, 220);
			this.categoryCard.Margin = new System.Windows.Forms.Padding(8);
			this.categoryCard.Name = "categoryCard";
			this.categoryCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.categoryCard.ShowHeader = true;
			this.categoryCard.Size = new System.Drawing.Size(376, 344);
			this.categoryCard.TabIndex = 5;
			this.categoryCard.Text = "Revenue by category";
			//
			// categoryChart
			//
			this.categoryChart.AccessibleName = "Revenue by category";
			this.categoryChart.Dock = System.Windows.Forms.DockStyle.Fill;
			this.categoryChart.EmptyState = "No orders in this period";
			this.categoryChart.Legend = System.Windows.Forms.ChartLegend.Hidden;
			this.categoryChart.Location = new System.Drawing.Point(16, 22);
			this.categoryChart.Name = "categoryChart";
			chartSeries3.CategoryMember = "Name";
			chartSeries3.ChartType = System.Windows.Forms.ChartType.Bar;
			chartSeries3.Color = System.Drawing.Color.FromArgb(((int)(((byte)(79)))), ((int)(((byte)(70)))), ((int)(((byte)(229)))));
			chartSeries3.LabelFormat = "{0:C0}";
			chartSeries3.Name = "Revenue";
			chartSeries3.ValueMember = "Revenue";
			this.categoryChart.Series.Add(chartSeries3);
			this.categoryChart.Size = new System.Drawing.Size(344, 264);
			this.categoryChart.TabIndex = 1;
			this.categoryChart.YAxis.Format = "N0";
			this.categoryChart.YAxis.Min = 0D;
			this.categoryChart.PointClick += new System.EventHandler<System.Windows.Forms.SeriesPointEventArgs>(this.categoryChart_PointClick);
			//
			// categoryNote
			//
			this.categoryNote.AppearanceKey = "nw-caption";
			this.categoryNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.categoryNote.Location = new System.Drawing.Point(16, 0);
			this.categoryNote.Name = "categoryNote";
			this.categoryNote.Size = new System.Drawing.Size(344, 22);
			this.categoryNote.TabIndex = 0;
			this.categoryNote.Text = "Select a bar to see the category\'s products";
			//
			// productsCard
			//
			this.productsCard.AppearanceKey = "nw-card";
			this.productsCard.Controls.Add(this.productsGrid);
			this.productsCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.productsCard.HeaderSize = 46;
			this.productsCard.Location = new System.Drawing.Point(24, 580);
			this.productsCard.Margin = new System.Windows.Forms.Padding(8);
			this.productsCard.Name = "productsCard";
			this.productsCard.Padding = new System.Windows.Forms.Padding(4, 0, 4, 8);
			this.productsCard.ShowHeader = true;
			this.productsCard.Size = new System.Drawing.Size(768, 484);
			this.productsCard.TabIndex = 6;
			this.productsCard.Text = "Top products";
			componentTool2.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("arrow-right");
			componentTool2.Name = "products";
			componentTool2.ToolTipText = "Open the product catalog";
			this.productsCard.Tools.AddRange(new NorthwindDashboard.Controls.ComponentTool[] {
            componentTool2});
			this.productsCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.productsCard_ToolClick);
			//
			// productsGrid
			//
			this.productsGrid.AllowUserToResizeRows = false;
			this.productsGrid.AutoGenerateColumns = false;
			this.productsGrid.BorderStyle = System.Windows.Forms.BorderStyle.None;
			this.productsGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
			dataGridViewCellStyle5.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			this.productsGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle5;
			this.productsGrid.ColumnHeadersHeight = 36;
			this.productsGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colProduct,
            this.colUnitsTrend,
            this.colUnits,
            this.colRevenue,
            this.colShare,
            this.colChange});
			this.productsGrid.RowTemplate.Height = 48;
			this.productsGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.productsGrid.Location = new System.Drawing.Point(4, 0);
			this.productsGrid.MultiSelect = false;
			this.productsGrid.Name = "productsGrid";
			this.productsGrid.ReadOnly = true;
			this.productsGrid.RowHeadersVisible = false;
			this.productsGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.productsGrid.Size = new System.Drawing.Size(760, 430);
			this.productsGrid.TabIndex = 0;
			this.productsGrid.CellDoubleClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.productsGrid_CellDoubleClick);
			//
			// colProduct
			//
			this.colProduct.MinimumWidth = 130;
			this.colProduct.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.colProduct.DataPropertyName = "Name";
			this.colProduct.HeaderText = "PRODUCT";
			this.colProduct.Name = "colProduct";
			this.colProduct.SubtitleMember = "CategoryName";
			//
			// colUnitsTrend
			//
			this.colUnitsTrend.ChartType = System.Windows.Forms.SparklineChartType.Bar;
			this.colUnitsTrend.DataPropertyName = "UnitsTrend";
			this.colUnitsTrend.HeaderText = "UNITS SOLD";
			this.colUnitsTrend.Name = "colUnitsTrend";
			this.colUnitsTrend.Width = 130;

			//
			// colUnits
			//
			dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle1.Format = "N0";
			this.colUnits.DefaultCellStyle = dataGridViewCellStyle1;
			this.colUnits.DataPropertyName = "Units";
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colUnits.HeaderCell.Style = dataGridViewCellStyle2;
			this.colUnits.HeaderText = "UNITS";
			this.colUnits.Name = "colUnits";
			this.colUnits.Width = 72;
			//
			// colRevenue
			//
			dataGridViewCellStyle3.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle3.Format = "C0";
			this.colRevenue.DefaultCellStyle = dataGridViewCellStyle3;
			this.colRevenue.DataPropertyName = "Revenue";
			dataGridViewCellStyle4.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colRevenue.HeaderCell.Style = dataGridViewCellStyle4;
			this.colRevenue.HeaderText = "REVENUE";
			this.colRevenue.Name = "colRevenue";
			this.colRevenue.Width = 96;
			//
			// colShare
			//
			this.colShare.DataPropertyName = "Share";
			this.colShare.HeaderText = "SHARE";
			this.colShare.Name = "colShare";
			this.colShare.TextMember = "ShareText";
			this.colShare.Width = 132;
			//
			// colChange
			//
			this.colChange.DataPropertyName = "ChangeText";
			this.colChange.HeaderText = "VS. PRIOR";
			this.colChange.Name = "colChange";
			this.colChange.ToneMember = "ChangeTone";
			this.colChange.Width = 100;
			//
			// activityCard
			//
			this.activityCard.AppearanceKey = "nw-card";
			this.activityCard.Controls.Add(this.activityTimeline);
			this.activityCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.activityCard.HeaderSize = 46;
			this.activityCard.Location = new System.Drawing.Point(808, 580);
			this.activityCard.Margin = new System.Windows.Forms.Padding(8);
			this.activityCard.Name = "activityCard";
			this.activityCard.Padding = new System.Windows.Forms.Padding(8, 0, 8, 8);
			this.activityCard.ShowHeader = true;
			this.activityCard.Size = new System.Drawing.Size(376, 484);
			this.activityCard.TabIndex = 7;
			this.activityCard.Text = "Recent orders";
			//
			// activityTimeline
			//
			this.activityTimeline.AccessibleName = "Recent orders and activity";
			this.activityTimeline.Dock = System.Windows.Forms.DockStyle.Fill;
			this.activityTimeline.Grouping = System.Windows.Forms.TimelineGrouping.ByDay;
			this.activityTimeline.LoadMoreText = "Older orders";
			this.activityTimeline.Location = new System.Drawing.Point(8, 0);
			this.activityTimeline.MaxItems = 200;
			this.activityTimeline.Name = "activityTimeline";
			this.activityTimeline.Size = new System.Drawing.Size(360, 430);
			this.activityTimeline.TabIndex = 0;
			this.activityTimeline.TimePosition = System.Windows.Forms.TimelineTimePosition.Hidden;
			this.activityTimeline.ItemClick += new System.EventHandler<System.Windows.Forms.TimelineItemEventArgs>(this.activityTimeline_ItemClick);
			this.activityTimeline.LoadMore += new System.EventHandler(this.activityTimeline_LoadMore);
			//
			// heatmapCard
			//
			this.heatmapCard.AppearanceKey = "nw-card";
			this.heatmapCard.Controls.Add(this.ordersHeatmap);
			this.heatmapCard.Controls.Add(this.heatmapNote);
			this.heatmapCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.heatmapCard.HeaderSize = 46;
			this.heatmapCard.Location = new System.Drawing.Point(24, 1080);
			this.heatmapCard.Margin = new System.Windows.Forms.Padding(8);
			this.heatmapCard.Name = "heatmapCard";
			this.heatmapCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 8);
			this.heatmapCard.ShowHeader = true;
			this.heatmapCard.Size = new System.Drawing.Size(866, 246);
			this.heatmapCard.TabIndex = 8;
			this.heatmapCard.Text = "Order activity";
			//
			// ordersHeatmap
			//
			this.ordersHeatmap.AccessibleName = "Orders per day";
			this.ordersHeatmap.CellSize = 11;
			this.ordersHeatmap.Dock = System.Windows.Forms.DockStyle.Fill;
			this.ordersHeatmap.Location = new System.Drawing.Point(16, 22);
			this.ordersHeatmap.Name = "ordersHeatmap";
			this.ordersHeatmap.Size = new System.Drawing.Size(834, 170);
			this.ordersHeatmap.TabIndex = 1;
			this.ordersHeatmap.Tone = System.Windows.Forms.MeterTone.Primary;
			this.ordersHeatmap.ToolTipFormat = "{0:ddd, MMM d, yyyy}: {1:N0} orders";
			this.ordersHeatmap.CellClick += new System.EventHandler<System.Windows.Forms.HeatmapCellEventArgs>(this.ordersHeatmap_CellClick);
			//
			// heatmapNote
			//
			this.heatmapNote.AppearanceKey = "nw-caption";
			this.heatmapNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.heatmapNote.Location = new System.Drawing.Point(16, 0);
			this.heatmapNote.Name = "heatmapNote";
			this.heatmapNote.Size = new System.Drawing.Size(834, 22);
			this.heatmapNote.TabIndex = 0;
			this.heatmapNote.Text = "Orders per day over the last 12 months · select a day to list its orders";
			//
			// openOrdersCard
			//
			this.openOrdersCard.AppearanceKey = "nw-card";
			this.openOrdersCard.Controls.Add(this.fulfillmentButton);
			this.openOrdersCard.Controls.Add(this.dueMeter);
			this.openOrdersCard.Controls.Add(this.stagesMeter);
			this.openOrdersCard.Controls.Add(this.openOrdersCaption);
			this.openOrdersCard.Controls.Add(this.openOrdersValue);
			this.openOrdersCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.openOrdersCard.HeaderSize = 46;
			this.openOrdersCard.Location = new System.Drawing.Point(906, 1080);
			this.openOrdersCard.Margin = new System.Windows.Forms.Padding(8);
			this.openOrdersCard.Name = "openOrdersCard";
			this.openOrdersCard.ShowHeader = true;
			this.openOrdersCard.Size = new System.Drawing.Size(278, 246);
			this.openOrdersCard.TabIndex = 9;
			this.openOrdersCard.Text = "Open orders";
			//
			// fulfillmentButton
			//
			this.fulfillmentButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.fulfillmentButton.AppearanceKey = "nw-button";
			this.fulfillmentButton.ImageAlign = System.Drawing.ContentAlignment.MiddleRight;
			this.fulfillmentButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("fulfillment");
			this.fulfillmentButton.Location = new System.Drawing.Point(16, 158);
			this.fulfillmentButton.Name = "fulfillmentButton";
			this.fulfillmentButton.Size = new System.Drawing.Size(244, 34);
			this.fulfillmentButton.TabIndex = 4;
			this.fulfillmentButton.Text = "Open fulfillment board";
			this.fulfillmentButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.fulfillmentButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.fulfillmentButton.Click += new System.EventHandler(this.fulfillmentButton_Click);
			//
			// dueMeter
			//
			this.dueMeter.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.dueMeter.BarHeight = 8;
			this.dueMeter.Format = "{0:N0} of {1:N0}";
			this.dueMeter.Label = "Due within 7 days";
			this.dueMeter.Location = new System.Drawing.Point(16, 108);
			this.dueMeter.Name = "dueMeter";
			this.dueMeter.Size = new System.Drawing.Size(244, 42);
			this.dueMeter.TabIndex = 3;
			//
			// stagesMeter
			//
			this.stagesMeter.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.stagesMeter.BarHeight = 8;
			this.stagesMeter.Label = "Steps";
			this.stagesMeter.Location = new System.Drawing.Point(16, 60);
			this.stagesMeter.Name = "stagesMeter";
			this.stagesMeter.Size = new System.Drawing.Size(244, 42);
			this.stagesMeter.TabIndex = 2;
			//
			// openOrdersCaption
			//
			this.openOrdersCaption.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.openOrdersCaption.AppearanceKey = "nw-subtitle";
			this.openOrdersCaption.AutoEllipsis = true;
			this.openOrdersCaption.Location = new System.Drawing.Point(16, 34);
			this.openOrdersCaption.Name = "openOrdersCaption";
			this.openOrdersCaption.Size = new System.Drawing.Size(244, 18);
			this.openOrdersCaption.TabIndex = 1;
			this.openOrdersCaption.Text = "awaiting shipment";
			//
			// openOrdersValue
			//
			this.openOrdersValue.AppearanceKey = "nw-metric";
			this.openOrdersValue.Location = new System.Drawing.Point(16, 2);
			this.openOrdersValue.Name = "openOrdersValue";
			this.openOrdersValue.Size = new System.Drawing.Size(200, 32);
			this.openOrdersValue.TabIndex = 0;
			this.openOrdersValue.Text = "0 orders";
			//
			// OverviewView
			//
			this.AppearanceKey = "nw-view";
			this.AutoScroll = true;
			this.Controls.Add(this.layout);
			this.Name = "OverviewView";
			this.Size = new System.Drawing.Size(1208, 828);
			this.Text = "Overview";
			this.layout.ResumeLayout(false);
			this.revenueCard.ResumeLayout(false);
			this.categoryCard.ResumeLayout(false);
			this.productsCard.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.productsGrid)).EndInit();
			this.activityCard.ResumeLayout(false);
			this.heatmapCard.ResumeLayout(false);
			this.openOrdersCard.ResumeLayout(false);
			this.ResumeLayout(false);

		}

		#endregion

		private System.Windows.Forms.TableLayoutPanel layout;
		private System.Windows.Forms.KpiPanel revenueKpi;
		private System.Windows.Forms.KpiPanel ordersKpi;
		private System.Windows.Forms.KpiPanel averageKpi;
		private System.Windows.Forms.KpiPanel onTimeKpi;
		private NorthwindDashboard.Controls.CardPanel revenueCard;
		private System.Windows.Forms.ChartView revenueChart;
		private System.Windows.Forms.Label revenueNote;
		private NorthwindDashboard.Controls.CardPanel categoryCard;
		private System.Windows.Forms.ChartView categoryChart;
		private System.Windows.Forms.Label categoryNote;
		private NorthwindDashboard.Controls.CardPanel productsCard;
		private System.Windows.Forms.DataGridView productsGrid;
		private System.Windows.Forms.DataGridViewSubtitleColumn colProduct;
		private System.Windows.Forms.DataGridViewSparklineColumn colUnitsTrend;
		private System.Windows.Forms.DataGridViewTextBoxColumn colUnits;
		private System.Windows.Forms.DataGridViewTextBoxColumn colRevenue;
		private System.Windows.Forms.DataGridViewMeterColumn colShare;
		private System.Windows.Forms.DataGridViewChipColumn colChange;
		private NorthwindDashboard.Controls.CardPanel activityCard;
		private System.Windows.Forms.Timeline activityTimeline;
		private NorthwindDashboard.Controls.CardPanel heatmapCard;
		private System.Windows.Forms.HeatmapCalendar ordersHeatmap;
		private System.Windows.Forms.Label heatmapNote;
		private NorthwindDashboard.Controls.CardPanel openOrdersCard;
		private System.Windows.Forms.Label openOrdersValue;
		private System.Windows.Forms.Label openOrdersCaption;
		private System.Windows.Forms.MeterBar stagesMeter;
		private System.Windows.Forms.MeterBar dueMeter;
		private NorthwindDashboard.Controls.StyledButton fulfillmentButton;
	}
}
