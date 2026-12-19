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

namespace NorthwindDashboard
{
	partial class MainPage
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
			this.components = new System.ComponentModel.Container();
			System.Windows.Forms.Segment segment1 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment2 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment3 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment4 = new System.Windows.Forms.Segment();
			System.Windows.Forms.Segment segment5 = new System.Windows.Forms.Segment();
			this.sidebar = new NorthwindDashboard.Controls.CardPanel();
			this.sourceCaption = new System.Windows.Forms.Label();
			this.sourceLabel = new System.Windows.Forms.Label();
			this.teamButton = new NorthwindDashboard.Controls.StyledButton();
			this.customersButton = new NorthwindDashboard.Controls.StyledButton();
			this.productsButton = new NorthwindDashboard.Controls.StyledButton();
			this.fulfillmentButton = new NorthwindDashboard.Controls.StyledButton();
			this.ordersButton = new NorthwindDashboard.Controls.StyledButton();
			this.salesButton = new NorthwindDashboard.Controls.StyledButton();
			this.overviewButton = new NorthwindDashboard.Controls.StyledButton();
			this.navigationLabel = new System.Windows.Forms.Label();
			this.brandCaption = new System.Windows.Forms.Label();
			this.brandLabel = new System.Windows.Forms.Label();
			this.logo = new System.Windows.Forms.PictureBox();
			this.topBar = new NorthwindDashboard.Controls.CardPanel();
			this.titlePanel = new NorthwindDashboard.Controls.CardPanel();
			this.menuPanel = new NorthwindDashboard.Controls.CardPanel();
			this.menuButton = new NorthwindDashboard.Controls.StyledButton();
			this.toolsPanel = new System.Windows.Forms.FlowLayoutPanel();
			this.userAvatar = new System.Windows.Forms.Avatar();
			this.searchButton = new NorthwindDashboard.Controls.StyledButton();
			this.themeButton = new NorthwindDashboard.Controls.StyledButton();
			this.periodSelector = new System.Windows.Forms.SegmentedButton();
			this.subtitleLabel = new System.Windows.Forms.Label();
			this.titleLabel = new System.Windows.Forms.Label();
			this.contentPanel = new NorthwindDashboard.Controls.CardPanel();
			this.commandPalette = new System.Windows.Forms.CommandPalette(this.components);
			this.sidebar.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.logo)).BeginInit();
			this.topBar.SuspendLayout();
			this.titlePanel.SuspendLayout();
			this.menuPanel.SuspendLayout();
			this.toolsPanel.SuspendLayout();
			this.SuspendLayout();
			//
			// sidebar
			//
			this.sidebar.AppearanceKey = "nw-sidebar";
			this.sidebar.Controls.Add(this.sourceCaption);
			this.sidebar.Controls.Add(this.sourceLabel);
			this.sidebar.Controls.Add(this.teamButton);
			this.sidebar.Controls.Add(this.customersButton);
			this.sidebar.Controls.Add(this.productsButton);
			this.sidebar.Controls.Add(this.fulfillmentButton);
			this.sidebar.Controls.Add(this.ordersButton);
			this.sidebar.Controls.Add(this.salesButton);
			this.sidebar.Controls.Add(this.overviewButton);
			this.sidebar.Controls.Add(this.navigationLabel);
			this.sidebar.Controls.Add(this.brandCaption);
			this.sidebar.Controls.Add(this.brandLabel);
			this.sidebar.Controls.Add(this.logo);
			this.sidebar.Dock = System.Windows.Forms.DockStyle.Left;
			this.sidebar.Location = new System.Drawing.Point(0, 0);
			this.sidebar.Name = "sidebar";
			this.sidebar.Size = new System.Drawing.Size(232, 900);
			this.sidebar.TabIndex = 0;
			//
			// sourceCaption
			//
			this.sourceCaption.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.sourceCaption.AppearanceKey = "nw-caption";
			this.sourceCaption.Location = new System.Drawing.Point(24, 836);
			this.sourceCaption.Name = "sourceCaption";
			this.sourceCaption.Size = new System.Drawing.Size(188, 40);
			this.sourceCaption.TabIndex = 12;
			this.sourceCaption.Text = "Microsoft sample database";
			//
			// sourceLabel
			//
			this.sourceLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.sourceLabel.AppearanceKey = "nw-overline";
			this.sourceLabel.Location = new System.Drawing.Point(24, 814);
			this.sourceLabel.Name = "sourceLabel";
			this.sourceLabel.Size = new System.Drawing.Size(188, 20);
			this.sourceLabel.TabIndex = 11;
			this.sourceLabel.Text = "NORTHWIND DATA";
			//
			// teamButton
			//
			this.teamButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.teamButton.AppearanceKey = "nw-nav";
			this.teamButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.teamButton.IconSize = 20;
			this.teamButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("team");
			this.teamButton.Location = new System.Drawing.Point(12, 376);
			this.teamButton.Name = "teamButton";
			this.teamButton.Size = new System.Drawing.Size(208, 40);
			this.teamButton.TabIndex = 10;
			this.teamButton.Text = "Team";
			this.teamButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.teamButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.teamButton.Click += new System.EventHandler(this.navButton_Click);
			//
			// customersButton
			//
			this.customersButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.customersButton.AppearanceKey = "nw-nav";
			this.customersButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.customersButton.IconSize = 20;
			this.customersButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("customers");
			this.customersButton.Location = new System.Drawing.Point(12, 332);
			this.customersButton.Name = "customersButton";
			this.customersButton.Size = new System.Drawing.Size(208, 40);
			this.customersButton.TabIndex = 9;
			this.customersButton.Text = "Customers";
			this.customersButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.customersButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.customersButton.Click += new System.EventHandler(this.navButton_Click);
			//
			// productsButton
			//
			this.productsButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.productsButton.AppearanceKey = "nw-nav";
			this.productsButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.productsButton.IconSize = 20;
			this.productsButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("products");
			this.productsButton.Location = new System.Drawing.Point(12, 288);
			this.productsButton.Name = "productsButton";
			this.productsButton.Size = new System.Drawing.Size(208, 40);
			this.productsButton.TabIndex = 8;
			this.productsButton.Text = "Products";
			this.productsButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.productsButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.productsButton.Click += new System.EventHandler(this.navButton_Click);
			//
			// fulfillmentButton
			//
			this.fulfillmentButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.fulfillmentButton.AppearanceKey = "nw-nav";
			this.fulfillmentButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.fulfillmentButton.IconSize = 20;
			this.fulfillmentButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("fulfillment");
			this.fulfillmentButton.Location = new System.Drawing.Point(12, 244);
			this.fulfillmentButton.Name = "fulfillmentButton";
			this.fulfillmentButton.Size = new System.Drawing.Size(208, 40);
			this.fulfillmentButton.TabIndex = 7;
			this.fulfillmentButton.Text = "Fulfillment";
			this.fulfillmentButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.fulfillmentButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.fulfillmentButton.Click += new System.EventHandler(this.navButton_Click);
			//
			// ordersButton
			//
			this.ordersButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.ordersButton.AppearanceKey = "nw-nav";
			this.ordersButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.ordersButton.IconSize = 20;
			this.ordersButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("orders");
			this.ordersButton.Location = new System.Drawing.Point(12, 200);
			this.ordersButton.Name = "ordersButton";
			this.ordersButton.Size = new System.Drawing.Size(208, 40);
			this.ordersButton.TabIndex = 6;
			this.ordersButton.Text = "Orders";
			this.ordersButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.ordersButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.ordersButton.Click += new System.EventHandler(this.navButton_Click);
			//
			// salesButton
			//
			this.salesButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.salesButton.AppearanceKey = "nw-nav";
			this.salesButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.salesButton.IconSize = 20;
			this.salesButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("sales");
			this.salesButton.Location = new System.Drawing.Point(12, 156);
			this.salesButton.Name = "salesButton";
			this.salesButton.Size = new System.Drawing.Size(208, 40);
			this.salesButton.TabIndex = 5;
			this.salesButton.Text = "Sales";
			this.salesButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.salesButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.salesButton.Click += new System.EventHandler(this.navButton_Click);
			//
			// overviewButton
			//
			this.overviewButton.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.overviewButton.AppearanceKey = "nw-nav-active";
			this.overviewButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.overviewButton.IconSize = 20;
			this.overviewButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("overview");
			this.overviewButton.Location = new System.Drawing.Point(12, 112);
			this.overviewButton.Name = "overviewButton";
			this.overviewButton.Size = new System.Drawing.Size(208, 40);
			this.overviewButton.TabIndex = 4;
			this.overviewButton.Text = "Overview";
			this.overviewButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.overviewButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.overviewButton.Click += new System.EventHandler(this.navButton_Click);
			//
			// navigationLabel
			//
			this.navigationLabel.AppearanceKey = "nw-overline";
			this.navigationLabel.Location = new System.Drawing.Point(24, 84);
			this.navigationLabel.Name = "navigationLabel";
			this.navigationLabel.Size = new System.Drawing.Size(188, 20);
			this.navigationLabel.TabIndex = 3;
			this.navigationLabel.Text = "DASHBOARD";
			//
			// brandCaption
			//
			this.brandCaption.AppearanceKey = "nw-caption";
			this.brandCaption.Location = new System.Drawing.Point(62, 37);
			this.brandCaption.Name = "brandCaption";
			this.brandCaption.Size = new System.Drawing.Size(150, 18);
			this.brandCaption.TabIndex = 2;
			this.brandCaption.Text = "Traders · Sales dashboard";
			//
			// brandLabel
			//
			this.brandLabel.AppearanceKey = "nw-brand";
			this.brandLabel.Location = new System.Drawing.Point(62, 15);
			this.brandLabel.Name = "brandLabel";
			this.brandLabel.Size = new System.Drawing.Size(150, 22);
			this.brandLabel.TabIndex = 1;
			this.brandLabel.Text = "Northwind";
			//
			// logo
			//
			this.logo.Image = NorthwindDashboard.Controls.SvgIcon.FromResource("Assets/logo.svg").ToBitmap(34, 34, System.Drawing.Color.Empty);
			this.logo.Location = new System.Drawing.Point(20, 18);
			this.logo.Name = "logo";
			this.logo.Size = new System.Drawing.Size(34, 34);
			this.logo.SizeMode = System.Windows.Forms.PictureBoxSizeMode.Zoom;
			//
			// topBar
			//
			this.topBar.AppearanceKey = "nw-topbar";
			this.topBar.Controls.Add(this.titlePanel);
			this.topBar.Controls.Add(this.menuPanel);
			this.topBar.Controls.Add(this.toolsPanel);
			this.topBar.Dock = System.Windows.Forms.DockStyle.Top;
			this.topBar.Location = new System.Drawing.Point(232, 0);
			this.topBar.Name = "topBar";
			this.topBar.Padding = new System.Windows.Forms.Padding(28, 12, 24, 12);
			this.topBar.Size = new System.Drawing.Size(1208, 72);
			this.topBar.TabIndex = 1;
			//
			// titlePanel
			//
			this.titlePanel.Controls.Add(this.subtitleLabel);
			this.titlePanel.Controls.Add(this.titleLabel);
			this.titlePanel.Dock = System.Windows.Forms.DockStyle.Fill;
			this.titlePanel.Location = new System.Drawing.Point(28, 12);
			this.titlePanel.Name = "titlePanel";
			this.titlePanel.Size = new System.Drawing.Size(456, 48);
			this.titlePanel.TabIndex = 1;
			//
			// subtitleLabel
			//
			this.subtitleLabel.AppearanceKey = "nw-subtitle";
			this.subtitleLabel.AutoEllipsis = true;
			this.subtitleLabel.Dock = System.Windows.Forms.DockStyle.Top;
			this.subtitleLabel.Location = new System.Drawing.Point(0, 30);
			this.subtitleLabel.Name = "subtitleLabel";
			this.subtitleLabel.Size = new System.Drawing.Size(456, 18);
			this.subtitleLabel.TabIndex = 1;
			this.subtitleLabel.Text = "Year to date · Jan 1 – May 6, 1998";
			//
			// titleLabel
			//
			this.titleLabel.AppearanceKey = "nw-page-title";
			this.titleLabel.AutoEllipsis = true;
			this.titleLabel.Dock = System.Windows.Forms.DockStyle.Top;
			this.titleLabel.Location = new System.Drawing.Point(0, 0);
			this.titleLabel.Name = "titleLabel";
			this.titleLabel.Size = new System.Drawing.Size(456, 30);
			this.titleLabel.TabIndex = 0;
			this.titleLabel.Text = "Overview";
			//
			// menuPanel
			//
			this.menuPanel.Controls.Add(this.menuButton);
			this.menuPanel.Dock = System.Windows.Forms.DockStyle.Left;
			this.menuPanel.Location = new System.Drawing.Point(28, 12);
			this.menuPanel.Name = "menuPanel";
			this.menuPanel.Size = new System.Drawing.Size(48, 48);
			this.menuPanel.TabIndex = 0;
			this.menuPanel.Visible = false;
			//
			// menuButton
			//
			this.menuButton.AccessibleName = "Menu";
			this.menuButton.AppearanceKey = "nw-icon-button";
			this.menuButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("menu");
			this.menuButton.Location = new System.Drawing.Point(0, 4);
			this.menuButton.Name = "menuButton";
			this.menuButton.Size = new System.Drawing.Size(40, 40);
			this.menuButton.TabIndex = 0;
			this.menuButton.ToolTipText = "Menu";
			this.menuButton.Click += new System.EventHandler(this.menuButton_Click);
			//
			// toolsPanel
			//
			this.toolsPanel.Controls.Add(this.userAvatar);
			this.toolsPanel.Controls.Add(this.themeButton);
			this.toolsPanel.Controls.Add(this.searchButton);
			this.toolsPanel.Controls.Add(this.periodSelector);
			this.toolsPanel.Dock = System.Windows.Forms.DockStyle.Right;
			this.toolsPanel.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft;
			this.toolsPanel.Location = new System.Drawing.Point(484, 12);
			this.toolsPanel.Name = "toolsPanel";
			this.toolsPanel.Size = new System.Drawing.Size(744, 48);
			this.toolsPanel.TabIndex = 2;
			this.toolsPanel.WrapContents = false;
			//
			// userAvatar
			//
			this.userAvatar.AvatarSize = 36;
			this.userAvatar.Label = "Andrew Fuller";
			this.userAvatar.Location = new System.Drawing.Point(518, 2);
			this.userAvatar.Margin = new System.Windows.Forms.Padding(16, 2, 0, 0);
			this.userAvatar.Name = "userAvatar";
			this.userAvatar.Presence = System.Windows.Forms.AvatarPresence.Online;
			this.userAvatar.Size = new System.Drawing.Size(182, 44);
			this.userAvatar.SubLabel = "VP, Sales";
			this.userAvatar.TabIndex = 2;
			this.userAvatar.Text = "Andrew Fuller";
			this.userAvatar.Click += new System.EventHandler(this.userAvatar_Click);
			//
			// searchButton
			//
			this.searchButton.AppearanceKey = "nw-search";
			this.searchButton.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.searchButton.IconSize = 18;
			this.searchButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("search");
			this.searchButton.Location = new System.Drawing.Point(290, 6);
			this.searchButton.Margin = new System.Windows.Forms.Padding(16, 6, 0, 0);
			this.searchButton.Name = "searchButton";
			this.searchButton.Size = new System.Drawing.Size(212, 36);
			this.searchButton.TabIndex = 1;
			this.searchButton.Text = "Search… Ctrl+K";
			this.searchButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.searchButton.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
			this.searchButton.ToolTipText = "Search customers, products, orders and pages";
			this.searchButton.Click += new System.EventHandler(this.searchButton_Click);
			//
			// themeButton
			//
			this.themeButton.AccessibleName = "Dark theme";
			this.themeButton.AppearanceKey = "nw-icon-button";
			this.themeButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("moon");
			this.themeButton.Location = new System.Drawing.Point(474, 6);
			this.themeButton.Margin = new System.Windows.Forms.Padding(8, 6, 0, 0);
			this.themeButton.Name = "themeButton";
			this.themeButton.Size = new System.Drawing.Size(36, 36);
			this.themeButton.TabIndex = 3;
			this.themeButton.ToolTipText = "Dark theme";
			this.themeButton.Click += new System.EventHandler(this.themeButton_Click);
			//
			// periodSelector
			//
			this.periodSelector.AccessibleName = "Reporting period";
			segment1.Text = "30D";
			segment1.ToolTipText = "Last 30 days";
			segment1.Value = "Last30Days";
			segment2.Text = "90D";
			segment2.ToolTipText = "Last 90 days";
			segment2.Value = "Last90Days";
			segment3.Text = "YTD";
			segment3.ToolTipText = "Year to date";
			segment3.Value = "YearToDate";
			segment4.Text = "12M";
			segment4.ToolTipText = "Last 12 months";
			segment4.Value = "Last12Months";
			segment5.Text = "All";
			segment5.ToolTipText = "Complete order history";
			segment5.Value = "AllTime";
			this.periodSelector.Items.Add(segment1);
			this.periodSelector.Items.Add(segment2);
			this.periodSelector.Items.Add(segment3);
			this.periodSelector.Items.Add(segment4);
			this.periodSelector.Items.Add(segment5);
			this.periodSelector.Location = new System.Drawing.Point(18, 4);
			this.periodSelector.Margin = new System.Windows.Forms.Padding(0, 4, 0, 0);
			this.periodSelector.Name = "periodSelector";
			this.periodSelector.SegmentSize = System.Windows.Forms.SegmentSize.Small;
			this.periodSelector.Size = new System.Drawing.Size(256, 40);
			this.periodSelector.TabIndex = 0;
			this.periodSelector.SelectionChanged += new System.EventHandler(this.periodSelector_SelectionChanged);
			//
			// contentPanel
			//
			this.contentPanel.AppearanceKey = "nw-content";
			this.contentPanel.Dock = System.Windows.Forms.DockStyle.Fill;
			this.contentPanel.Location = new System.Drawing.Point(232, 72);
			this.contentPanel.Name = "contentPanel";
			this.contentPanel.Size = new System.Drawing.Size(1208, 828);
			this.contentPanel.TabIndex = 2;
			//
			//
			//
			// commandPalette
			//
			this.commandPalette.FilterMode = System.Windows.Forms.CommandFilterMode.Server;
			this.commandPalette.PlaceholderText = "Search customers, products, orders or pages…";
			this.commandPalette.Width = 640;
			this.commandPalette.QueryChanged += new System.EventHandler<System.Windows.Forms.CommandQueryEventArgs>(this.commandPalette_QueryChanged);
			this.commandPalette.CommandExecuted += new System.EventHandler<System.Windows.Forms.CommandEventArgs>(this.commandPalette_CommandExecuted);
			//
			// MainPage
			//
			this.Controls.Add(this.contentPanel);
			this.Controls.Add(this.topBar);
			this.Controls.Add(this.sidebar);
			this.Name = "MainPage";
			this.ClientSize = new System.Drawing.Size(1440, 900);
			this.Text = "Northwind Traders";
			this.sidebar.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.logo)).EndInit();
			this.topBar.ResumeLayout(false);
			this.titlePanel.ResumeLayout(false);
			this.menuPanel.ResumeLayout(false);
			this.toolsPanel.ResumeLayout(false);
			this.ResumeLayout(false);

		}

		#endregion

		private NorthwindDashboard.Controls.CardPanel sidebar;
		private System.Windows.Forms.PictureBox logo;
		private System.Windows.Forms.Label brandLabel;
		private System.Windows.Forms.Label brandCaption;
		private System.Windows.Forms.Label navigationLabel;
		private NorthwindDashboard.Controls.StyledButton overviewButton;
		private NorthwindDashboard.Controls.StyledButton salesButton;
		private NorthwindDashboard.Controls.StyledButton ordersButton;
		private NorthwindDashboard.Controls.StyledButton fulfillmentButton;
		private NorthwindDashboard.Controls.StyledButton productsButton;
		private NorthwindDashboard.Controls.StyledButton customersButton;
		private NorthwindDashboard.Controls.StyledButton teamButton;
		private System.Windows.Forms.Label sourceLabel;
		private System.Windows.Forms.Label sourceCaption;
		private NorthwindDashboard.Controls.CardPanel topBar;
		private NorthwindDashboard.Controls.CardPanel titlePanel;
		private NorthwindDashboard.Controls.CardPanel menuPanel;
		private NorthwindDashboard.Controls.StyledButton menuButton;
		private System.Windows.Forms.FlowLayoutPanel toolsPanel;
		private System.Windows.Forms.Label titleLabel;
		private System.Windows.Forms.Label subtitleLabel;
		private System.Windows.Forms.SegmentedButton periodSelector;
		private NorthwindDashboard.Controls.StyledButton searchButton;
		private NorthwindDashboard.Controls.StyledButton themeButton;
		private System.Windows.Forms.Avatar userAvatar;
		private System.Windows.Forms.CommandPalette commandPalette;
		private NorthwindDashboard.Controls.CardPanel contentPanel;
	}
}
