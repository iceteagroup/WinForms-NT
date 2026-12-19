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
	partial class OrdersView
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
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(OrdersView));
			System.Windows.Forms.Segment segment1 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment2 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment3 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment4 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment5 = new System.Windows.Forms.Segment();
			NorthwindDashboard.Controls.ComponentTool componentTool2 = new NorthwindDashboard.Controls.ComponentTool();
			NorthwindDashboard.Controls.ComponentTool componentTool3 = new NorthwindDashboard.Controls.ComponentTool();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle4 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle5 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.CardAction cardAction1 = new System.Windows.Forms.CardAction();
			System.Windows.Forms.CardAction cardAction2 = new System.Windows.Forms.CardAction();
			this.layout = new System.Windows.Forms.TableLayoutPanel();
			this.toolbar = new NorthwindDashboard.Controls.CardPanel();
			this.advancedButton = new NorthwindDashboard.Controls.StyledButton();
			this.searchBox = new System.Windows.Forms.TextBox();
			this.statusFilter = new System.Windows.Forms.ChipGroup();
			this.queryCard = new NorthwindDashboard.Controls.CardPanel();
			this.queryBuilder = new System.Windows.Forms.QueryBuilder();
			this.gridCard = new NorthwindDashboard.Controls.CardPanel();
			this.ordersGrid = new System.Windows.Forms.DataGridView();
			this.colOrder = new System.Windows.Forms.DataGridViewSubtitleColumn();
			this.colCustomer = new System.Windows.Forms.DataGridViewAvatarColumn();
			this.colSalesRep = new System.Windows.Forms.DataGridViewAvatarColumn();
			this.colStatus = new System.Windows.Forms.DataGridViewChipColumn();
			this.colDelivery = new System.Windows.Forms.DataGridViewSubtitleColumn();
			this.colItems = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colAmount = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colActions = new System.Windows.Forms.DataGridViewActionsColumn();
			this.summaryLabel = new System.Windows.Forms.Label();
			this.layout.SuspendLayout();
			this.toolbar.SuspendLayout();
			this.queryCard.SuspendLayout();
			this.gridCard.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.ordersGrid)).BeginInit();
			this.SuspendLayout();
			//
			// layout
			//
			this.layout.ColumnCount = 1;
			this.layout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
			this.layout.Controls.Add(this.toolbar, 0, 0);
			this.layout.Controls.Add(this.queryCard, 0, 1);
			this.layout.Controls.Add(this.gridCard, 0, 2);
			this.layout.Dock = System.Windows.Forms.DockStyle.Fill;
			this.layout.Location = new System.Drawing.Point(0, 0);
			this.layout.Name = "layout";
			this.layout.Padding = new System.Windows.Forms.Padding(16, 8, 16, 16);
			this.layout.RowCount = 3;
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 60F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 0F));
			this.layout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
			this.layout.Size = new System.Drawing.Size(1208, 828);
			this.layout.TabIndex = 0;
			//
			// toolbar
			//
			this.toolbar.AppearanceKey = "nw-view";
			this.toolbar.Controls.Add(this.searchBox);
			this.toolbar.Controls.Add(this.advancedButton);
			this.toolbar.Controls.Add(this.statusFilter);
			this.toolbar.Dock = System.Windows.Forms.DockStyle.Fill;
			this.toolbar.Location = new System.Drawing.Point(24, 16);
			this.toolbar.Margin = new System.Windows.Forms.Padding(8);
			this.toolbar.Name = "toolbar";
			this.toolbar.Size = new System.Drawing.Size(1160, 44);
			this.toolbar.TabIndex = 0;
			//
			// advancedButton
			//
			this.advancedButton.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.advancedButton.AppearanceKey = "nw-button";
			this.advancedButton.ImageAlign = System.Drawing.ContentAlignment.MiddleRight;
			this.advancedButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("filter");
			this.advancedButton.Location = new System.Drawing.Point(990, 4);
			this.advancedButton.Name = "advancedButton";
			this.advancedButton.Size = new System.Drawing.Size(170, 36);
			this.advancedButton.TabIndex = 2;
			this.advancedButton.Text = "Advanced filter";
			this.advancedButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.advancedButton.Click += new System.EventHandler(this.advancedButton_Click);
			//
			// searchBox
			//
			this.searchBox.AccessibleName = "Search orders";
			this.searchBox.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.searchBox.Location = new System.Drawing.Point(706, 4);
			this.searchBox.Name = "searchBox";
			this.searchBox.Size = new System.Drawing.Size(272, 36);
			this.searchBox.TabIndex = 1;
			this.searchBox.PlaceholderText = "Order, customer, rep, product…";
			this.searchBox.TextChanged += new System.EventHandler(this.searchBox_TextChanged);
			//
			// statusFilter
			//
			this.statusFilter.AccessibleName = "Order status";
			segment1.Text = "All";
			segment1.Value = "All";
			segment2.Text = "Open";
			segment2.Value = "Open";
			segment3.Text = "Overdue";
			segment3.Value = "Overdue";
			segment4.Text = "Shipped";
			segment4.Value = "Shipped";
			segment5.Text = "Shipped late";
			segment5.Value = "ShippedLate";
			this.statusFilter.Items.Add(segment1);
			this.statusFilter.Items.Add(segment2);
			this.statusFilter.Items.Add(segment3);
			this.statusFilter.Items.Add(segment4);
			this.statusFilter.Items.Add(segment5);
			this.statusFilter.Location = new System.Drawing.Point(0, 4);
			this.statusFilter.Name = "statusFilter";
			this.statusFilter.ShowCounts = true;
			this.statusFilter.Size = new System.Drawing.Size(640, 38);
			this.statusFilter.TabIndex = 0;
			this.statusFilter.SelectionChanged += new System.EventHandler(this.statusFilter_SelectionChanged);
			//
			// queryCard
			//
			this.queryCard.AppearanceKey = "nw-card";
			this.queryCard.Controls.Add(this.queryBuilder);
			this.queryCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.queryCard.HeaderSize = 46;
			this.queryCard.Location = new System.Drawing.Point(24, 76);
			this.queryCard.Margin = new System.Windows.Forms.Padding(8);
			this.queryCard.Name = "queryCard";
			this.queryCard.Padding = new System.Windows.Forms.Padding(16, 0, 16, 12);
			this.queryCard.ShowHeader = true;
			this.queryCard.Size = new System.Drawing.Size(1160, 0);
			this.queryCard.TabIndex = 1;
			this.queryCard.Text = "Advanced filter";
			componentTool2.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("refresh");
			componentTool2.Name = "reset";
			componentTool2.ToolTipText = "Remove all rules";
			componentTool3.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("close");
			componentTool3.Name = "close";
			componentTool3.ToolTipText = "Hide the filter (rules stay applied)";
			this.queryCard.Tools.AddRange(new NorthwindDashboard.Controls.ComponentTool[] {
            componentTool2,
            componentTool3});
			this.queryCard.Visible = false;
			this.queryCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.queryCard_ToolClick);
			//
			// queryBuilder
			//
			this.queryBuilder.AccessibleName = "Advanced order filter";
			this.queryBuilder.Dock = System.Windows.Forms.DockStyle.Fill;
			this.queryBuilder.Location = new System.Drawing.Point(16, 0);
			this.queryBuilder.MaxDepth = 2;
			this.queryBuilder.Name = "queryBuilder";
			this.queryBuilder.Size = new System.Drawing.Size(1128, 0);
			this.queryBuilder.TabIndex = 0;
			this.queryBuilder.QueryChanged += new System.EventHandler(this.queryBuilder_QueryChanged);
			//
			// gridCard
			//
			this.gridCard.AppearanceKey = "nw-card";
			this.gridCard.Controls.Add(this.ordersGrid);
			this.gridCard.Controls.Add(this.summaryLabel);
			this.gridCard.Dock = System.Windows.Forms.DockStyle.Fill;
			this.gridCard.HeaderSize = 46;
			this.gridCard.Location = new System.Drawing.Point(24, 84);
			this.gridCard.Margin = new System.Windows.Forms.Padding(8);
			this.gridCard.Name = "gridCard";
			this.gridCard.Padding = new System.Windows.Forms.Padding(4, 0, 4, 4);
			this.gridCard.ShowHeader = true;
			this.gridCard.Size = new System.Drawing.Size(1160, 720);
			this.gridCard.TabIndex = 2;
			this.gridCard.Text = "Orders";
			this.gridCard.ToolClick += new NorthwindDashboard.Controls.ToolClickEventHandler(this.gridCard_ToolClick);
			//
			// ordersGrid
			//
			this.ordersGrid.AllowUserToResizeRows = false;
			this.ordersGrid.AutoGenerateColumns = false;
			this.ordersGrid.BorderStyle = System.Windows.Forms.BorderStyle.None;
			this.ordersGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
			dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			this.ordersGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.ordersGrid.ColumnHeadersHeight = 38;
			this.ordersGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colOrder,
            this.colCustomer,
            this.colSalesRep,
            this.colStatus,
            this.colDelivery,
            this.colItems,
            this.colAmount,
            this.colActions});
			this.ordersGrid.RowTemplate.Height = 54;
			this.ordersGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.ordersGrid.Location = new System.Drawing.Point(4, 0);
			this.ordersGrid.MultiSelect = false;
			this.ordersGrid.Name = "ordersGrid";
			this.ordersGrid.ReadOnly = true;
			this.ordersGrid.RowHeadersVisible = false;
			this.ordersGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.ordersGrid.Size = new System.Drawing.Size(1152, 638);
			this.ordersGrid.TabIndex = 0;
			this.ordersGrid.CellDoubleClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.ordersGrid_CellDoubleClick);
			//
			// colOrder
			//
			this.colOrder.DataPropertyName = "Number";
			this.colOrder.HeaderText = "ORDER";
			this.colOrder.Name = "colOrder";
			this.colOrder.SubtitleMember = "DateText";
			this.colOrder.Width = 120;
			//
			// colCustomer
			//
			this.colCustomer.MinimumWidth = 150;
			this.colCustomer.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.colCustomer.DataPropertyName = "Customer";
			this.colCustomer.HeaderText = "CUSTOMER";
			this.colCustomer.Name = "colCustomer";
			this.colCustomer.Size = 32;
			this.colCustomer.SubTextMember = "CustomerPlace";
			this.colCustomer.AvatarClick += new System.EventHandler<System.Windows.Forms.DataGridViewVisualCellEventArgs>(this.colCustomer_AvatarClick);
			//
			// colSalesRep
			//
			this.colSalesRep.DataPropertyName = "SalesRep";
			this.colSalesRep.HeaderText = "SALES REP";
			this.colSalesRep.Name = "colSalesRep";
			this.colSalesRep.Size = 28;
			this.colSalesRep.SubTextMember = "SalesRepTitle";
			this.colSalesRep.Width = 200;
			this.colSalesRep.AvatarClick += new System.EventHandler<System.Windows.Forms.DataGridViewVisualCellEventArgs>(this.colSalesRep_AvatarClick);
			//
			// colStatus
			//
			this.colStatus.DataPropertyName = "StatusText";
			this.colStatus.HeaderText = "STATUS";
			this.colStatus.Name = "colStatus";
			this.colStatus.ShowDot = true;
			this.colStatus.ToneMember = "StatusTone";
			this.colStatus.Width = 130;
			//
			// colDelivery
			//
			this.colDelivery.DataPropertyName = "DeliveryText";
			this.colDelivery.HeaderText = "DELIVERY";
			this.colDelivery.Name = "colDelivery";
			this.colDelivery.SubtitleMember = "Shipper";
			this.colDelivery.Width = 180;
			//
			// colItems
			//
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colItems.DefaultCellStyle = dataGridViewCellStyle2;
			this.colItems.DataPropertyName = "Items";
			dataGridViewCellStyle3.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colItems.HeaderCell.Style = dataGridViewCellStyle3;
			this.colItems.HeaderText = "LINES";
			this.colItems.Name = "colItems";
			this.colItems.Width = 70;
			//
			// colAmount
			//
			dataGridViewCellStyle4.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle4.Format = "C2";
			this.colAmount.DefaultCellStyle = dataGridViewCellStyle4;
			this.colAmount.DataPropertyName = "Amount";
			dataGridViewCellStyle5.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colAmount.HeaderCell.Style = dataGridViewCellStyle5;
			this.colAmount.HeaderText = "AMOUNT";
			this.colAmount.Name = "colAmount";
			this.colAmount.Width = 120;
			//
			// colActions
			//
			cardAction1.Icon = NorthwindDashboard.Views.DashboardStyle.Icon("eye");
			cardAction1.Name = "view";
			cardAction1.Text = "View order";
			cardAction2.Icon = NorthwindDashboard.Views.DashboardStyle.Icon("ship");
			cardAction2.Name = "ship";
			cardAction2.Text = "Mark as shipped";
			this.colActions.Actions.Add(cardAction1);
			this.colActions.Actions.Add(cardAction2);
			this.colActions.HeaderText = "";
			this.colActions.IconOnly = true;
			this.colActions.Name = "colActions";
			this.colActions.Width = 96;
			this.colActions.ActionClick += new System.EventHandler<System.Windows.Forms.DataGridViewVisualCellEventArgs>(this.colActions_ActionClick);
			//
			// summaryLabel
			//
			this.summaryLabel.AppearanceKey = "nw-caption";
			this.summaryLabel.Dock = System.Windows.Forms.DockStyle.Bottom;
			this.summaryLabel.Location = new System.Drawing.Point(4, 638);
			this.summaryLabel.Name = "summaryLabel";
			this.summaryLabel.Padding = new System.Windows.Forms.Padding(12, 0, 12, 0);
			this.summaryLabel.Size = new System.Drawing.Size(1152, 32);
			this.summaryLabel.TabIndex = 1;
			this.summaryLabel.Text = "Showing 0 orders";
			this.summaryLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			//
			// OrdersView
			//
			this.AppearanceKey = "nw-view";
			this.Controls.Add(this.layout);
			this.Name = "OrdersView";
			this.Size = new System.Drawing.Size(1208, 828);
			this.Text = "Orders";
			this.layout.ResumeLayout(false);
			this.toolbar.ResumeLayout(false);
			this.queryCard.ResumeLayout(false);
			this.gridCard.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.ordersGrid)).EndInit();
			this.ResumeLayout(false);

		}

		#endregion

		private System.Windows.Forms.TableLayoutPanel layout;
		private NorthwindDashboard.Controls.CardPanel toolbar;
		private System.Windows.Forms.ChipGroup statusFilter;
		private System.Windows.Forms.TextBox searchBox;
		private NorthwindDashboard.Controls.StyledButton advancedButton;
		private NorthwindDashboard.Controls.CardPanel queryCard;
		private System.Windows.Forms.QueryBuilder queryBuilder;
		private NorthwindDashboard.Controls.CardPanel gridCard;
		private System.Windows.Forms.DataGridView ordersGrid;
		private System.Windows.Forms.DataGridViewSubtitleColumn colOrder;
		private System.Windows.Forms.DataGridViewAvatarColumn colCustomer;
		private System.Windows.Forms.DataGridViewAvatarColumn colSalesRep;
		private System.Windows.Forms.DataGridViewChipColumn colStatus;
		private System.Windows.Forms.DataGridViewSubtitleColumn colDelivery;
		private System.Windows.Forms.DataGridViewTextBoxColumn colItems;
		private System.Windows.Forms.DataGridViewTextBoxColumn colAmount;
		private System.Windows.Forms.DataGridViewActionsColumn colActions;
		private System.Windows.Forms.Label summaryLabel;
	}
}
