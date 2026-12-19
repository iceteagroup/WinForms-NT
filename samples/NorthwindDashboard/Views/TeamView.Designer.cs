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
	partial class TeamView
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
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(TeamView));
			System.Windows.Forms.ChartSeries chartSeries1 = new System.Windows.Forms.ChartSeries();
			System.Windows.Forms.ChartSeries chartSeries2 = new System.Windows.Forms.ChartSeries();
			NorthwindDashboard.Controls.ComponentTool componentTool1 = new NorthwindDashboard.Controls.ComponentTool();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle4 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle5 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle6 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle7 = new System.Windows.Forms.DataGridViewCellStyle();
			this.layout = new System.Windows.Forms.TableLayoutPanel();
			this.orgCard = new NorthwindDashboard.Controls.CardPanel();
			this.orgChart = new System.Windows.Forms.OrgChart();
			this.orgNote = new System.Windows.Forms.Label();
			this.profileCard = new NorthwindDashboard.Controls.CardPanel();
			this.customersGroup = new System.Windows.Forms.AvatarGroup();
			this.customersLabel = new System.Windows.Forms.Label();
			this.radarChart = new System.Windows.Forms.ChartView();
			this.territoriesLabel = new System.Windows.Forms.Label();
			this.onTimeCaption = new System.Windows.Forms.Label();
			this.onTimeValue = new System.Windows.Forms.Label();
			this.averageCaption = new System.Windows.Forms.Label();
			this.averageValue = new System.Windows.Forms.Label();
			this.ordersCaption = new System.Windows.Forms.Label();
			this.ordersValue = new System.Windows.Forms.Label();
			this.revenueCaption = new System.Windows.Forms.Label();
			this.revenueValue = new System.Windows.Forms.Label();
			this.profileAvatar = new System.Windows.Forms.Avatar();
			this.leaderboardCard = new NorthwindDashboard.Controls.CardPanel();
			this.leaderboardGrid = new System.Windows.Forms.DataGridView();
			this.colEmployee = new System.Windows.Forms.DataGridViewAvatarColumn();
			this.colRevenue = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colOrders = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colAverage = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colShare = new System.Windows.Forms.DataGridViewMeterColumn();
			this.colTrend = new System.Windows.Forms.DataGridViewSparklineColumn();
			this.colChange = new System.Windows.Forms.DataGridViewChipColumn();
			this.layout.SuspendLayout();
			this.orgCard.SuspendLayout();
			this.profileCard.SuspendLayout();
			this.leaderboardCard.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.leaderboardGrid)).BeginInit();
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
			this.layout.Controls.Add(this.orgCard, 0, 0);
			this.layout.Controls.Add(this.profileCard, 0, 1);
			this.layout.Controls.Add(this.leaderboardCard, 4, 1);
			this.layout.Dock = System.Windows.Forms.DockStyle.Top;
			this.layout.Location = new System.Drawing.Point(0, 0);
			this.layout.Name = "layout";
			this.layout.Padding = new System.Windows.Forms.Padding(16);
			this.layout.RowCount = 2;
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 400F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 560F));
			this.layout.SetColumnSpan(this.orgCard, 12);
			this.layout.SetColumnSpan(this.profileCard, 4);
			this.layout.SetColumnSpan(this.leaderboardCard, 8);
			this.layout.Size = new System.Drawing.Size(1208, 992);
			this.layout.TabIndex = 0;
			//
			// orgCard
			//
			this.orgCard.AppearanceKey = "nw-card";
			this.orgCard.Controls.Add(this.orgChart);
			this.orgCard.Controls.Add(this.orgNote);
			this.orgCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.orgCard.HeaderSize = 46;
			this.orgCard.Location = new System.Drawing.Point(24, 24);
			this.orgCard.Margin = new System.Windows.Forms.Padding(8);
			this.orgCard.Name = "orgCard";
			this.orgCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.orgCard.ShowHeader = true;
			this.orgCard.Size = new System.Drawing.Size(1160, 384);
			this.orgCard.TabIndex = 0;
			this.orgCard.Text = "Sales organization";
			//
			// orgChart
			//
			this.orgChart.AccessibleName = "Sales organization";
			this.orgChart.CollapseBelow = 1;
			this.orgChart.Dock = System.Windows.Forms.DockStyle.Fill;
			this.orgChart.Location = new System.Drawing.Point(16, 22);
			this.orgChart.Name = "orgChart";
			this.orgChart.Size = new System.Drawing.Size(1128, 304);
			this.orgChart.TabIndex = 1;
			this.orgChart.NodeClick += new System.EventHandler<System.Windows.Forms.OrgNodeEventArgs>(this.orgChart_NodeClick);
			//
			// orgNote
			//
			this.orgNote.AppearanceKey = "nw-caption";
			this.orgNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.orgNote.Location = new System.Drawing.Point(16, 0);
			this.orgNote.Name = "orgNote";
			this.orgNote.Size = new System.Drawing.Size(1128, 22);
			this.orgNote.TabIndex = 0;
			this.orgNote.Text = "Select a person to see their performance · green: revenue above the team average, amber: below";
			//
			// profileCard
			//
			this.profileCard.AppearanceKey = "nw-card";
			this.profileCard.Controls.Add(this.customersGroup);
			this.profileCard.Controls.Add(this.customersLabel);
			this.profileCard.Controls.Add(this.radarChart);
			this.profileCard.Controls.Add(this.territoriesLabel);
			this.profileCard.Controls.Add(this.onTimeCaption);
			this.profileCard.Controls.Add(this.onTimeValue);
			this.profileCard.Controls.Add(this.averageCaption);
			this.profileCard.Controls.Add(this.averageValue);
			this.profileCard.Controls.Add(this.ordersCaption);
			this.profileCard.Controls.Add(this.ordersValue);
			this.profileCard.Controls.Add(this.revenueCaption);
			this.profileCard.Controls.Add(this.revenueValue);
			this.profileCard.Controls.Add(this.profileAvatar);
			this.profileCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.profileCard.HeaderSize = 46;
			this.profileCard.Location = new System.Drawing.Point(24, 424);
			this.profileCard.Margin = new System.Windows.Forms.Padding(8);
			this.profileCard.Name = "profileCard";
			this.profileCard.ShowHeader = true;
			this.profileCard.Size = new System.Drawing.Size(376, 544);
			this.profileCard.TabIndex = 1;
			this.profileCard.Text = "Profile";
			componentTool1.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("orders");
			componentTool1.Name = "orders";
			componentTool1.ToolTipText = "Show the orders booked by this person";
			this.profileCard.Tools.AddRange(new NorthwindDashboard.Controls.ComponentTool[] {
            componentTool1});
			this.profileCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.profileCard_ToolClick);
			//
			// customersGroup
			//
			this.customersGroup.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.customersGroup.AvatarSize = 36;
			this.customersGroup.Location = new System.Drawing.Point(16, 446);
			this.customersGroup.Name = "customersGroup";
			this.customersGroup.Size = new System.Drawing.Size(342, 44);
			this.customersGroup.TabIndex = 12;
			this.customersGroup.ItemClick += new System.EventHandler<System.Windows.Forms.AvatarItemEventArgs>(this.customersGroup_ItemClick);
			this.customersGroup.OverflowClick += new System.EventHandler(this.customersGroup_OverflowClick);
			//
			// customersLabel
			//
			this.customersLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.customersLabel.AppearanceKey = "nw-overline";
			this.customersLabel.Location = new System.Drawing.Point(16, 422);
			this.customersLabel.Name = "customersLabel";
			this.customersLabel.Size = new System.Drawing.Size(342, 20);
			this.customersLabel.TabIndex = 11;
			this.customersLabel.Text = "TOP CUSTOMERS";
			//
			// radarChart
			//
			this.radarChart.AccessibleName = "Performance compared with the team average";
			this.radarChart.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.radarChart.Location = new System.Drawing.Point(8, 176);
			this.radarChart.Name = "radarChart";
			chartSeries1.CategoryMember = "Axis";
			chartSeries1.ChartType = System.Windows.Forms.ChartType.Radar;
			chartSeries1.Color = System.Drawing.Color.FromArgb(((int)(((byte)(79)))), ((int)(((byte)(70)))), ((int)(((byte)(229)))));
			chartSeries1.LabelFormat = "{0:N0}";
			chartSeries1.Name = "Selected";
			chartSeries1.ValueMember = "Person";
			chartSeries2.CategoryMember = "Axis";
			chartSeries2.ChartType = System.Windows.Forms.ChartType.Radar;
			chartSeries2.Color = System.Drawing.Color.FromArgb(((int)(((byte)(163)))), ((int)(((byte)(173)))), ((int)(((byte)(191)))));
			chartSeries2.Fill = false;
			chartSeries2.LabelFormat = "{0:N0}";
			chartSeries2.LineStyle = System.Windows.Forms.ChartLineStyle.Dashed;
			chartSeries2.Name = "Team average";
			chartSeries2.ValueMember = "Team";
			this.radarChart.Series.Add(chartSeries1);
			this.radarChart.Series.Add(chartSeries2);
			this.radarChart.Size = new System.Drawing.Size(358, 238);
			this.radarChart.TabIndex = 10;
			this.radarChart.YAxis.Max = 100D;
			this.radarChart.YAxis.Min = 0D;
			//
			// territoriesLabel
			//
			this.territoriesLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.territoriesLabel.AppearanceKey = "nw-caption";
			this.territoriesLabel.AutoEllipsis = true;
			this.territoriesLabel.Location = new System.Drawing.Point(16, 140);
			this.territoriesLabel.Name = "territoriesLabel";
			this.territoriesLabel.Size = new System.Drawing.Size(342, 32);
			this.territoriesLabel.TabIndex = 9;
			this.territoriesLabel.Text = "Territories";
			//
			// onTimeCaption
			//
			this.onTimeCaption.AppearanceKey = "nw-caption";
			this.onTimeCaption.Location = new System.Drawing.Point(274, 112);
			this.onTimeCaption.Name = "onTimeCaption";
			this.onTimeCaption.Size = new System.Drawing.Size(84, 18);
			this.onTimeCaption.TabIndex = 8;
			this.onTimeCaption.Text = "On time";
			//
			// onTimeValue
			//
			this.onTimeValue.AppearanceKey = "nw-strong";
			this.onTimeValue.Location = new System.Drawing.Point(274, 88);
			this.onTimeValue.Name = "onTimeValue";
			this.onTimeValue.Size = new System.Drawing.Size(84, 24);
			this.onTimeValue.TabIndex = 7;
			this.onTimeValue.Text = "0%";
			//
			// averageCaption
			//
			this.averageCaption.AppearanceKey = "nw-caption";
			this.averageCaption.Location = new System.Drawing.Point(186, 112);
			this.averageCaption.Name = "averageCaption";
			this.averageCaption.Size = new System.Drawing.Size(84, 18);
			this.averageCaption.TabIndex = 6;
			this.averageCaption.Text = "Avg. order";
			//
			// averageValue
			//
			this.averageValue.AppearanceKey = "nw-strong";
			this.averageValue.Location = new System.Drawing.Point(186, 88);
			this.averageValue.Name = "averageValue";
			this.averageValue.Size = new System.Drawing.Size(84, 24);
			this.averageValue.TabIndex = 5;
			this.averageValue.Text = "$0";
			//
			// ordersCaption
			//
			this.ordersCaption.AppearanceKey = "nw-caption";
			this.ordersCaption.Location = new System.Drawing.Point(116, 112);
			this.ordersCaption.Name = "ordersCaption";
			this.ordersCaption.Size = new System.Drawing.Size(66, 18);
			this.ordersCaption.TabIndex = 4;
			this.ordersCaption.Text = "Orders";
			//
			// ordersValue
			//
			this.ordersValue.AppearanceKey = "nw-strong";
			this.ordersValue.Location = new System.Drawing.Point(116, 88);
			this.ordersValue.Name = "ordersValue";
			this.ordersValue.Size = new System.Drawing.Size(66, 24);
			this.ordersValue.TabIndex = 3;
			this.ordersValue.Text = "0";
			//
			// revenueCaption
			//
			this.revenueCaption.AppearanceKey = "nw-caption";
			this.revenueCaption.Location = new System.Drawing.Point(16, 112);
			this.revenueCaption.Name = "revenueCaption";
			this.revenueCaption.Size = new System.Drawing.Size(96, 18);
			this.revenueCaption.TabIndex = 2;
			this.revenueCaption.Text = "Revenue";
			//
			// revenueValue
			//
			this.revenueValue.AppearanceKey = "nw-strong";
			this.revenueValue.Location = new System.Drawing.Point(16, 88);
			this.revenueValue.Name = "revenueValue";
			this.revenueValue.Size = new System.Drawing.Size(96, 24);
			this.revenueValue.TabIndex = 1;
			this.revenueValue.Text = "$0";
			//
			// profileAvatar
			//
			this.profileAvatar.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.profileAvatar.AvatarSize = 56;
			this.profileAvatar.Label = "Employee";
			this.profileAvatar.Location = new System.Drawing.Point(16, 8);
			this.profileAvatar.Name = "profileAvatar";
			this.profileAvatar.Size = new System.Drawing.Size(342, 64);
			this.profileAvatar.SubLabel = "Title";
			this.profileAvatar.TabIndex = 0;
			this.profileAvatar.Text = "Employee";
			//
			// leaderboardCard
			//
			this.leaderboardCard.AppearanceKey = "nw-card";
			this.leaderboardCard.Controls.Add(this.leaderboardGrid);
			this.leaderboardCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.leaderboardCard.HeaderSize = 46;
			this.leaderboardCard.Location = new System.Drawing.Point(416, 424);
			this.leaderboardCard.Margin = new System.Windows.Forms.Padding(8);
			this.leaderboardCard.Name = "leaderboardCard";
			this.leaderboardCard.Padding = new System.Windows.Forms.Padding(4, 0, 4, 4);
			this.leaderboardCard.ShowHeader = true;
			this.leaderboardCard.Size = new System.Drawing.Size(768, 544);
			this.leaderboardCard.TabIndex = 2;
			this.leaderboardCard.Text = "Leaderboard";
			//
			// leaderboardGrid
			//
			this.leaderboardGrid.AllowUserToResizeRows = false;
			this.leaderboardGrid.AutoGenerateColumns = false;
			this.leaderboardGrid.BorderStyle = System.Windows.Forms.BorderStyle.None;
			this.leaderboardGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
			dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			this.leaderboardGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.leaderboardGrid.ColumnHeadersHeight = 38;
			this.leaderboardGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colEmployee,
            this.colRevenue,
            this.colOrders,
            this.colAverage,
            this.colShare,
            this.colTrend,
            this.colChange});
			this.leaderboardGrid.RowTemplate.Height = 52;
			this.leaderboardGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.leaderboardGrid.Location = new System.Drawing.Point(4, 0);
			this.leaderboardGrid.MultiSelect = false;
			this.leaderboardGrid.Name = "leaderboardGrid";
			this.leaderboardGrid.ReadOnly = true;
			this.leaderboardGrid.RowHeadersVisible = false;
			this.leaderboardGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.leaderboardGrid.Size = new System.Drawing.Size(760, 494);
			this.leaderboardGrid.TabIndex = 0;
			this.leaderboardGrid.CellClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.leaderboardGrid_CellClick);
			//
			// colEmployee
			//
			this.colEmployee.MinimumWidth = 150;
			this.colEmployee.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.colEmployee.DataPropertyName = "Name";
			this.colEmployee.HeaderText = "EMPLOYEE";
			this.colEmployee.Name = "colEmployee";
			this.colEmployee.Size = 32;
			this.colEmployee.SubTextMember = "TitleText";
			//
			// colRevenue
			//
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle2.Format = "C0";
			this.colRevenue.DefaultCellStyle = dataGridViewCellStyle2;
			this.colRevenue.DataPropertyName = "Revenue";
			dataGridViewCellStyle3.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colRevenue.HeaderCell.Style = dataGridViewCellStyle3;
			this.colRevenue.HeaderText = "REVENUE";
			this.colRevenue.Name = "colRevenue";
			this.colRevenue.Width = 96;
			//
			// colOrders
			//
			dataGridViewCellStyle4.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colOrders.DefaultCellStyle = dataGridViewCellStyle4;
			this.colOrders.DataPropertyName = "Orders";
			dataGridViewCellStyle5.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colOrders.HeaderCell.Style = dataGridViewCellStyle5;
			this.colOrders.HeaderText = "ORDERS";
			this.colOrders.Name = "colOrders";
			this.colOrders.Width = 70;
			//
			// colAverage
			//
			dataGridViewCellStyle6.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle6.Format = "C0";
			this.colAverage.DefaultCellStyle = dataGridViewCellStyle6;
			this.colAverage.DataPropertyName = "AverageOrder";
			dataGridViewCellStyle7.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colAverage.HeaderCell.Style = dataGridViewCellStyle7;
			this.colAverage.HeaderText = "AVG. ORDER";
			this.colAverage.Name = "colAverage";
			this.colAverage.Width = 90;
			//
			// colShare
			//
			this.colShare.DataPropertyName = "Share";
			this.colShare.HeaderText = "SHARE";
			this.colShare.Name = "colShare";
			this.colShare.TextMember = "ShareText";
			this.colShare.Width = 100;
			//
			// colTrend
			//
			this.colTrend.DataPropertyName = "Trend";
			this.colTrend.HeaderText = "TREND";
			this.colTrend.Name = "colTrend";
			this.colTrend.Width = 96;
			//
			// colChange
			//
			this.colChange.DataPropertyName = "ChangeText";
			this.colChange.HeaderText = "VS. PRIOR";
			this.colChange.Name = "colChange";
			this.colChange.ToneMember = "ChangeTone";
			this.colChange.Width = 96;
			//
			// TeamView
			//
			this.AppearanceKey = "nw-view";
			this.AutoScroll = true;
			this.Controls.Add(this.layout);
			this.Name = "TeamView";
			this.Size = new System.Drawing.Size(1208, 828);
			this.Text = "Team";
			this.layout.ResumeLayout(false);
			this.orgCard.ResumeLayout(false);
			this.profileCard.ResumeLayout(false);
			this.leaderboardCard.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.leaderboardGrid)).EndInit();
			this.ResumeLayout(false);

		}

		#endregion

		private System.Windows.Forms.TableLayoutPanel layout;
		private NorthwindDashboard.Controls.CardPanel orgCard;
		private System.Windows.Forms.OrgChart orgChart;
		private System.Windows.Forms.Label orgNote;
		private NorthwindDashboard.Controls.CardPanel profileCard;
		private System.Windows.Forms.Avatar profileAvatar;
		private System.Windows.Forms.Label revenueValue;
		private System.Windows.Forms.Label revenueCaption;
		private System.Windows.Forms.Label ordersValue;
		private System.Windows.Forms.Label ordersCaption;
		private System.Windows.Forms.Label averageValue;
		private System.Windows.Forms.Label averageCaption;
		private System.Windows.Forms.Label onTimeValue;
		private System.Windows.Forms.Label onTimeCaption;
		private System.Windows.Forms.Label territoriesLabel;
		private System.Windows.Forms.ChartView radarChart;
		private System.Windows.Forms.Label customersLabel;
		private System.Windows.Forms.AvatarGroup customersGroup;
		private NorthwindDashboard.Controls.CardPanel leaderboardCard;
		private System.Windows.Forms.DataGridView leaderboardGrid;
		private System.Windows.Forms.DataGridViewAvatarColumn colEmployee;
		private System.Windows.Forms.DataGridViewTextBoxColumn colRevenue;
		private System.Windows.Forms.DataGridViewTextBoxColumn colOrders;
		private System.Windows.Forms.DataGridViewTextBoxColumn colAverage;
		private System.Windows.Forms.DataGridViewMeterColumn colShare;
		private System.Windows.Forms.DataGridViewSparklineColumn colTrend;
		private System.Windows.Forms.DataGridViewChipColumn colChange;
	}
}
