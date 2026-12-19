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
	partial class CustomersView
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
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(CustomersView));
			NorthwindDashboard.Controls.ComponentTool componentTool1 = new NorthwindDashboard.Controls.ComponentTool();
			NorthwindDashboard.Controls.ComponentTool componentTool2 = new NorthwindDashboard.Controls.ComponentTool();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle4 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle5 = new System.Windows.Forms.DataGridViewCellStyle();
			this.layout = new System.Windows.Forms.TableLayoutPanel();
			this.mapCard = new NorthwindDashboard.Controls.CardPanel();
			this.map = new System.Windows.Forms.MapView();
			this.mapNote = new System.Windows.Forms.Label();
			this.detailCard = new NorthwindDashboard.Controls.CardPanel();
			this.detailEmpty = new System.Windows.Forms.EmptyState();
			this.recentOrders = new System.Windows.Forms.Timeline();
			this.recentLabel = new System.Windows.Forms.Label();
			this.trendSparkline = new System.Windows.Forms.Sparkline();
			this.trendLabel = new System.Windows.Forms.Label();
			this.lastOrderCaption = new System.Windows.Forms.Label();
			this.lastOrderValue = new System.Windows.Forms.Label();
			this.ordersCaption = new System.Windows.Forms.Label();
			this.ordersValue = new System.Windows.Forms.Label();
			this.revenueCaption = new System.Windows.Forms.Label();
			this.revenueValue = new System.Windows.Forms.Label();
			this.placeLabel = new System.Windows.Forms.Label();
			this.customerAvatar = new System.Windows.Forms.Avatar();
			this.customersCard = new NorthwindDashboard.Controls.CardPanel();
			this.customersGrid = new System.Windows.Forms.DataGridView();
			this.colCompany = new System.Windows.Forms.DataGridViewAvatarColumn();
			this.colPlace = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colOrders = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colRevenue = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colTrend = new System.Windows.Forms.DataGridViewSparklineColumn();
			this.colLastOrder = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colChange = new System.Windows.Forms.DataGridViewChipColumn();
			this.layout.SuspendLayout();
			this.mapCard.SuspendLayout();
			this.detailCard.SuspendLayout();
			this.customersCard.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.customersGrid)).BeginInit();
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
			this.layout.Controls.Add(this.mapCard, 0, 0);
			this.layout.Controls.Add(this.detailCard, 8, 0);
			this.layout.Controls.Add(this.customersCard, 0, 1);
			this.layout.Dock = System.Windows.Forms.DockStyle.Top;
			this.layout.Location = new System.Drawing.Point(0, 0);
			this.layout.Name = "layout";
			this.layout.Padding = new System.Windows.Forms.Padding(16);
			this.layout.RowCount = 2;
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 540F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 500F));
			this.layout.SetColumnSpan(this.mapCard, 8);
			this.layout.SetColumnSpan(this.detailCard, 4);
			this.layout.SetColumnSpan(this.customersCard, 12);
			this.layout.Size = new System.Drawing.Size(1208, 1072);
			this.layout.TabIndex = 0;
			//
			// mapCard
			//
			this.mapCard.AppearanceKey = "nw-card";
			this.mapCard.Controls.Add(this.map);
			this.mapCard.Controls.Add(this.mapNote);
			this.mapCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.mapCard.HeaderSize = 46;
			this.mapCard.Location = new System.Drawing.Point(24, 24);
			this.mapCard.Margin = new System.Windows.Forms.Padding(8);
			this.mapCard.Name = "mapCard";
			this.mapCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 16);
			this.mapCard.ShowHeader = true;
			this.mapCard.Size = new System.Drawing.Size(768, 524);
			this.mapCard.TabIndex = 0;
			this.mapCard.Text = "Customer map";
			componentTool1.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("pin");
			componentTool1.Name = "fit";
			componentTool1.ToolTipText = "Show every customer";
			this.mapCard.Tools.AddRange(new NorthwindDashboard.Controls.ComponentTool[] {
            componentTool1});
			this.mapCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.mapCard_ToolClick);
			//
			// map
			//
			this.map.AccessibleName = "Customer map";
			this.map.Center = new System.Windows.Forms.GeoPoint(30D, -40D);
			this.map.Dock = System.Windows.Forms.DockStyle.Fill;
			this.map.LegendText = "Revenue quintile";
			this.map.Location = new System.Drawing.Point(16, 22);
			this.map.Name = "map";
			this.map.Size = new System.Drawing.Size(736, 440);
			this.map.TabIndex = 1;
			this.map.Zoom = 2;
			this.map.MarkerClick += new System.EventHandler<System.Windows.Forms.MapMarkerEventArgs>(this.map_MarkerClick);
			this.map.RegionClick += new System.EventHandler<System.Windows.Forms.MapRegionEventArgs>(this.map_RegionClick);
			//
			// mapNote
			//
			this.mapNote.AppearanceKey = "nw-caption";
			this.mapNote.Dock = System.Windows.Forms.DockStyle.Top;
			this.mapNote.Location = new System.Drawing.Point(16, 0);
			this.mapNote.Name = "mapNote";
			this.mapNote.Size = new System.Drawing.Size(736, 22);
			this.mapNote.TabIndex = 0;
			this.mapNote.Text = "Markers show customers · pulsing markers have open orders · select a country to filter the list";
			//
			// detailCard
			//
			this.detailCard.AppearanceKey = "nw-card";
			this.detailCard.Controls.Add(this.detailEmpty);
			this.detailCard.Controls.Add(this.recentOrders);
			this.detailCard.Controls.Add(this.recentLabel);
			this.detailCard.Controls.Add(this.trendSparkline);
			this.detailCard.Controls.Add(this.trendLabel);
			this.detailCard.Controls.Add(this.lastOrderCaption);
			this.detailCard.Controls.Add(this.lastOrderValue);
			this.detailCard.Controls.Add(this.ordersCaption);
			this.detailCard.Controls.Add(this.ordersValue);
			this.detailCard.Controls.Add(this.revenueCaption);
			this.detailCard.Controls.Add(this.revenueValue);
			this.detailCard.Controls.Add(this.placeLabel);
			this.detailCard.Controls.Add(this.customerAvatar);
			this.detailCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.detailCard.HeaderSize = 46;
			this.detailCard.Location = new System.Drawing.Point(808, 24);
			this.detailCard.Margin = new System.Windows.Forms.Padding(8);
			this.detailCard.Name = "detailCard";
			this.detailCard.ShowHeader = true;
			this.detailCard.Size = new System.Drawing.Size(376, 524);
			this.detailCard.TabIndex = 1;
			this.detailCard.Text = "Customer";
			componentTool2.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("orders");
			componentTool2.Name = "orders";
			componentTool2.ToolTipText = "Show this customer\'s orders";
			this.detailCard.Tools.AddRange(new NorthwindDashboard.Controls.ComponentTool[] {
            componentTool2});
			this.detailCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.detailCard_ToolClick);
			//
			// detailEmpty
			//
			this.detailEmpty.Description = "Choose a marker on the map or a row in the customer list.";
			this.detailEmpty.Dock = System.Windows.Forms.DockStyle.Fill;
			this.detailEmpty.Location = new System.Drawing.Point(0, 0);
			this.detailEmpty.Name = "detailEmpty";
			this.detailEmpty.Size = new System.Drawing.Size(374, 476);
			this.detailEmpty.TabIndex = 12;
			this.detailEmpty.Title = "No customer selected";
			//
			// recentOrders
			//
			this.recentOrders.AccessibleName = "Recent orders of the customer";
			this.recentOrders.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom)
            | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.recentOrders.HasMoreItems = false;
			this.recentOrders.Location = new System.Drawing.Point(8, 262);
			this.recentOrders.MaxItems = 10;
			this.recentOrders.Name = "recentOrders";
			this.recentOrders.Size = new System.Drawing.Size(358, 204);
			this.recentOrders.TabIndex = 11;
			this.recentOrders.TimeFormat = "MMM d, yyyy";
			this.recentOrders.TimePosition = System.Windows.Forms.TimelineTimePosition.Inline;
			this.recentOrders.ItemClick += new System.EventHandler<System.Windows.Forms.TimelineItemEventArgs>(this.recentOrders_ItemClick);
			//
			// recentLabel
			//
			this.recentLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.recentLabel.AppearanceKey = "nw-overline";
			this.recentLabel.Location = new System.Drawing.Point(16, 238);
			this.recentLabel.Name = "recentLabel";
			this.recentLabel.Size = new System.Drawing.Size(342, 20);
			this.recentLabel.TabIndex = 10;
			this.recentLabel.Text = "RECENT ORDERS";
			//
			// trendSparkline
			//
			this.trendSparkline.AccessibleName = "Revenue trend of the customer";
			this.trendSparkline.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.trendSparkline.ChartType = System.Windows.Forms.SparklineChartType.Area;
			this.trendSparkline.Location = new System.Drawing.Point(16, 168);
			this.trendSparkline.MaxPoints = 60;
			this.trendSparkline.Name = "trendSparkline";
			this.trendSparkline.ShowLastPoint = true;
			this.trendSparkline.Size = new System.Drawing.Size(342, 58);
			this.trendSparkline.TabIndex = 9;
			//
			// trendLabel
			//
			this.trendLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.trendLabel.AppearanceKey = "nw-overline";
			this.trendLabel.Location = new System.Drawing.Point(16, 146);
			this.trendLabel.Name = "trendLabel";
			this.trendLabel.Size = new System.Drawing.Size(342, 20);
			this.trendLabel.TabIndex = 8;
			this.trendLabel.Text = "REVENUE TREND";
			//
			// lastOrderCaption
			//
			this.lastOrderCaption.AppearanceKey = "nw-caption";
			this.lastOrderCaption.Location = new System.Drawing.Point(248, 120);
			this.lastOrderCaption.Name = "lastOrderCaption";
			this.lastOrderCaption.Size = new System.Drawing.Size(110, 18);
			this.lastOrderCaption.TabIndex = 7;
			this.lastOrderCaption.Text = "Last order";
			//
			// lastOrderValue
			//
			this.lastOrderValue.AppearanceKey = "nw-strong";
			this.lastOrderValue.Location = new System.Drawing.Point(248, 96);
			this.lastOrderValue.Name = "lastOrderValue";
			this.lastOrderValue.Size = new System.Drawing.Size(110, 24);
			this.lastOrderValue.TabIndex = 6;
			this.lastOrderValue.Text = "—";
			//
			// ordersCaption
			//
			this.ordersCaption.AppearanceKey = "nw-caption";
			this.ordersCaption.Location = new System.Drawing.Point(144, 120);
			this.ordersCaption.Name = "ordersCaption";
			this.ordersCaption.Size = new System.Drawing.Size(100, 18);
			this.ordersCaption.TabIndex = 5;
			this.ordersCaption.Text = "Orders";
			//
			// ordersValue
			//
			this.ordersValue.AppearanceKey = "nw-strong";
			this.ordersValue.Location = new System.Drawing.Point(144, 96);
			this.ordersValue.Name = "ordersValue";
			this.ordersValue.Size = new System.Drawing.Size(100, 24);
			this.ordersValue.TabIndex = 4;
			this.ordersValue.Text = "0";
			//
			// revenueCaption
			//
			this.revenueCaption.AppearanceKey = "nw-caption";
			this.revenueCaption.Location = new System.Drawing.Point(16, 120);
			this.revenueCaption.Name = "revenueCaption";
			this.revenueCaption.Size = new System.Drawing.Size(124, 18);
			this.revenueCaption.TabIndex = 3;
			this.revenueCaption.Text = "Revenue";
			//
			// revenueValue
			//
			this.revenueValue.AppearanceKey = "nw-strong";
			this.revenueValue.Location = new System.Drawing.Point(16, 96);
			this.revenueValue.Name = "revenueValue";
			this.revenueValue.Size = new System.Drawing.Size(124, 24);
			this.revenueValue.TabIndex = 2;
			this.revenueValue.Text = "$0";
			//
			// placeLabel
			//
			this.placeLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.placeLabel.AppearanceKey = "nw-subtitle";
			this.placeLabel.AutoEllipsis = true;
			this.placeLabel.Location = new System.Drawing.Point(16, 58);
			this.placeLabel.Name = "placeLabel";
			this.placeLabel.Size = new System.Drawing.Size(342, 32);
			this.placeLabel.TabIndex = 1;
			this.placeLabel.Text = "Address";
			//
			// customerAvatar
			//
			this.customerAvatar.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.customerAvatar.AvatarSize = 44;
			this.customerAvatar.Label = "Customer";
			this.customerAvatar.Location = new System.Drawing.Point(16, 4);
			this.customerAvatar.Name = "customerAvatar";
			this.customerAvatar.Shape = System.Windows.Forms.AvatarShape.Rounded;
			this.customerAvatar.Size = new System.Drawing.Size(342, 50);
			this.customerAvatar.SubLabel = "Contact";
			this.customerAvatar.TabIndex = 0;
			this.customerAvatar.Text = "Customer";
			//
			// customersCard
			//
			this.customersCard.AppearanceKey = "nw-card";
			this.customersCard.Controls.Add(this.customersGrid);
			this.customersCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.customersCard.HeaderSize = 46;
			this.customersCard.Location = new System.Drawing.Point(24, 564);
			this.customersCard.Margin = new System.Windows.Forms.Padding(8);
			this.customersCard.Name = "customersCard";
			this.customersCard.Padding = new System.Windows.Forms.Padding(4, 0, 4, 4);
			this.customersCard.ShowHeader = true;
			this.customersCard.Size = new System.Drawing.Size(1160, 484);
			this.customersCard.TabIndex = 2;
			this.customersCard.Text = "Customers";
			this.customersCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.customersCard_ToolClick);
			//
			// customersGrid
			//
			this.customersGrid.AllowUserToResizeRows = false;
			this.customersGrid.AutoGenerateColumns = false;
			this.customersGrid.BorderStyle = System.Windows.Forms.BorderStyle.None;
			this.customersGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
			dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			this.customersGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.customersGrid.ColumnHeadersHeight = 38;
			this.customersGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colCompany,
            this.colPlace,
            this.colOrders,
            this.colRevenue,
            this.colTrend,
            this.colLastOrder,
            this.colChange});
			this.customersGrid.RowTemplate.Height = 52;
			this.customersGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.customersGrid.Location = new System.Drawing.Point(4, 0);
			this.customersGrid.MultiSelect = false;
			this.customersGrid.Name = "customersGrid";
			this.customersGrid.ReadOnly = true;
			this.customersGrid.RowHeadersVisible = false;
			this.customersGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.customersGrid.Size = new System.Drawing.Size(1152, 434);
			this.customersGrid.TabIndex = 0;
			this.customersGrid.CellClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.customersGrid_CellClick);
			//
			// colCompany
			//
			this.colCompany.MinimumWidth = 160;
			this.colCompany.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.colCompany.DataPropertyName = "Company";
			this.colCompany.HeaderText = "CUSTOMER";
			this.colCompany.Name = "colCompany";
			this.colCompany.Shape = System.Windows.Forms.AvatarShape.Rounded;
			this.colCompany.Size = 32;
			this.colCompany.SubTextMember = "ContactText";
			//
			// colPlace
			//
			this.colPlace.DataPropertyName = "Place";
			this.colPlace.HeaderText = "LOCATION";
			this.colPlace.Name = "colPlace";
			this.colPlace.Width = 200;
			//
			// colOrders
			//
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colOrders.DefaultCellStyle = dataGridViewCellStyle2;
			this.colOrders.DataPropertyName = "Orders";
			dataGridViewCellStyle3.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colOrders.HeaderCell.Style = dataGridViewCellStyle3;
			this.colOrders.HeaderText = "ORDERS";
			this.colOrders.Name = "colOrders";
			this.colOrders.Width = 90;
			//
			// colRevenue
			//
			dataGridViewCellStyle4.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle4.Format = "C0";
			this.colRevenue.DefaultCellStyle = dataGridViewCellStyle4;
			this.colRevenue.DataPropertyName = "Revenue";
			dataGridViewCellStyle5.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colRevenue.HeaderCell.Style = dataGridViewCellStyle5;
			this.colRevenue.HeaderText = "REVENUE";
			this.colRevenue.Name = "colRevenue";
			this.colRevenue.Width = 120;
			//
			// colTrend
			//
			this.colTrend.ChartType = System.Windows.Forms.SparklineChartType.Area;
			this.colTrend.DataPropertyName = "Trend";
			this.colTrend.HeaderText = "TREND";
			this.colTrend.Name = "colTrend";
			this.colTrend.Width = 150;
			//
			// colLastOrder
			//
			this.colLastOrder.DataPropertyName = "LastOrderText";
			this.colLastOrder.HeaderText = "LAST ORDER";
			this.colLastOrder.Name = "colLastOrder";
			this.colLastOrder.Width = 130;
			//
			// colChange
			//
			this.colChange.DataPropertyName = "ChangeText";
			this.colChange.HeaderText = "VS. PRIOR";
			this.colChange.Name = "colChange";
			this.colChange.ToneMember = "ChangeTone";
			this.colChange.Width = 110;
			//
			// CustomersView
			//
			this.AppearanceKey = "nw-view";
			this.AutoScroll = true;
			this.Controls.Add(this.layout);
			this.Name = "CustomersView";
			this.Size = new System.Drawing.Size(1208, 828);
			this.Text = "Customers";
			this.layout.ResumeLayout(false);
			this.mapCard.ResumeLayout(false);
			this.detailCard.ResumeLayout(false);
			this.customersCard.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.customersGrid)).EndInit();
			this.ResumeLayout(false);

		}

		#endregion

		private System.Windows.Forms.TableLayoutPanel layout;
		private NorthwindDashboard.Controls.CardPanel mapCard;
		private System.Windows.Forms.MapView map;
		private System.Windows.Forms.Label mapNote;
		private NorthwindDashboard.Controls.CardPanel detailCard;
		private System.Windows.Forms.Avatar customerAvatar;
		private System.Windows.Forms.Label placeLabel;
		private System.Windows.Forms.Label revenueValue;
		private System.Windows.Forms.Label revenueCaption;
		private System.Windows.Forms.Label ordersValue;
		private System.Windows.Forms.Label ordersCaption;
		private System.Windows.Forms.Label lastOrderValue;
		private System.Windows.Forms.Label lastOrderCaption;
		private System.Windows.Forms.Label trendLabel;
		private System.Windows.Forms.Sparkline trendSparkline;
		private System.Windows.Forms.Label recentLabel;
		private System.Windows.Forms.Timeline recentOrders;
		private System.Windows.Forms.EmptyState detailEmpty;
		private NorthwindDashboard.Controls.CardPanel customersCard;
		private System.Windows.Forms.DataGridView customersGrid;
		private System.Windows.Forms.DataGridViewAvatarColumn colCompany;
		private System.Windows.Forms.DataGridViewTextBoxColumn colPlace;
		private System.Windows.Forms.DataGridViewTextBoxColumn colOrders;
		private System.Windows.Forms.DataGridViewTextBoxColumn colRevenue;
		private System.Windows.Forms.DataGridViewSparklineColumn colTrend;
		private System.Windows.Forms.DataGridViewTextBoxColumn colLastOrder;
		private System.Windows.Forms.DataGridViewChipColumn colChange;
	}
}
