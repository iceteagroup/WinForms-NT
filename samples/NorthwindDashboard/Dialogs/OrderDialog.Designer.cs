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

namespace NorthwindDashboard.Dialogs
{
	partial class OrderDialog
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
			System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(OrderDialog));
			System.Windows.Forms.Step step1 = new System.Windows.Forms.Step();
			System.Windows.Forms.Step step2 = new System.Windows.Forms.Step();
			System.Windows.Forms.Step step3 = new System.Windows.Forms.Step();
			System.Windows.Forms.Step step4 = new System.Windows.Forms.Step();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle3 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle4 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle5 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle6 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle7 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle8 = new System.Windows.Forms.DataGridViewCellStyle();
			System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle9 = new System.Windows.Forms.DataGridViewCellStyle();
			this.headerPanel = new NorthwindDashboard.Controls.CardPanel();
			this.statusChip = new System.Windows.Forms.ChipLabel();
			this.subtitleLabel = new System.Windows.Forms.Label();
			this.titleLabel = new System.Windows.Forms.Label();
			this.stepper = new System.Windows.Forms.Stepper();
			this.partiesPanel = new NorthwindDashboard.Controls.CardPanel();
			this.shipToLabel = new System.Windows.Forms.Label();
			this.salesRepAvatar = new System.Windows.Forms.Avatar();
			this.customerAvatar = new System.Windows.Forms.Avatar();
			this.linesGrid = new System.Windows.Forms.DataGridView();
			this.colProduct = new System.Windows.Forms.DataGridViewSubtitleColumn();
			this.colQuantity = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colUnitPrice = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colDiscount = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.colTotal = new System.Windows.Forms.DataGridViewTextBoxColumn();
			this.footerPanel = new NorthwindDashboard.Controls.CardPanel();
			this.totalsLabel = new System.Windows.Forms.Label();
			this.shipButton = new NorthwindDashboard.Controls.StyledButton();
			this.closeButton = new NorthwindDashboard.Controls.StyledButton();
			this.headerPanel.SuspendLayout();
			this.partiesPanel.SuspendLayout();
			((System.ComponentModel.ISupportInitialize)(this.linesGrid)).BeginInit();
			this.footerPanel.SuspendLayout();
			this.SuspendLayout();
			//
			// headerPanel
			//
			this.headerPanel.AppearanceKey = "nw-view";
			this.headerPanel.Controls.Add(this.statusChip);
			this.headerPanel.Controls.Add(this.subtitleLabel);
			this.headerPanel.Controls.Add(this.titleLabel);
			this.headerPanel.Dock = System.Windows.Forms.DockStyle.Top;
			this.headerPanel.Location = new System.Drawing.Point(24, 16);
			this.headerPanel.Name = "headerPanel";
			this.headerPanel.Size = new System.Drawing.Size(772, 64);
			this.headerPanel.TabIndex = 0;
			//
			// statusChip
			//
			this.statusChip.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.statusChip.Location = new System.Drawing.Point(652, 6);
			this.statusChip.Name = "statusChip";
			this.statusChip.ShowDot = true;
			this.statusChip.Size = new System.Drawing.Size(120, 30);
			this.statusChip.TabIndex = 2;
			this.statusChip.Text = "Open";
			this.statusChip.Tone = System.Windows.Forms.ChipTone.Primary;
			//
			// subtitleLabel
			//
			this.subtitleLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.subtitleLabel.AppearanceKey = "nw-subtitle";
			this.subtitleLabel.AutoEllipsis = true;
			this.subtitleLabel.Location = new System.Drawing.Point(0, 38);
			this.subtitleLabel.Name = "subtitleLabel";
			this.subtitleLabel.Size = new System.Drawing.Size(620, 20);
			this.subtitleLabel.TabIndex = 1;
			this.subtitleLabel.Text = "Placed";
			//
			// titleLabel
			//
			this.titleLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.titleLabel.AppearanceKey = "nw-page-title";
			this.titleLabel.Location = new System.Drawing.Point(0, 4);
			this.titleLabel.Name = "titleLabel";
			this.titleLabel.Size = new System.Drawing.Size(620, 32);
			this.titleLabel.TabIndex = 0;
			this.titleLabel.Text = "Order";
			//
			// stepper
			//
			this.stepper.AccessibleName = "Order progress";
			this.stepper.Dock = System.Windows.Forms.DockStyle.Top;
			this.stepper.Location = new System.Drawing.Point(24, 80);
			this.stepper.Name = "stepper";
			this.stepper.Size = new System.Drawing.Size(772, 84);
			step1.Text = "Ordered";
			step2.Text = "Picked and packed";
			step3.Text = "Shipped";
			step4.Text = "Delivery due";
			this.stepper.Steps.Add(step1);
			this.stepper.Steps.Add(step2);
			this.stepper.Steps.Add(step3);
			this.stepper.Steps.Add(step4);
			this.stepper.TabIndex = 1;
			//
			// partiesPanel
			//
			this.partiesPanel.AppearanceKey = "nw-view";
			this.partiesPanel.Controls.Add(this.shipToLabel);
			this.partiesPanel.Controls.Add(this.salesRepAvatar);
			this.partiesPanel.Controls.Add(this.customerAvatar);
			this.partiesPanel.Dock = System.Windows.Forms.DockStyle.Top;
			this.partiesPanel.Location = new System.Drawing.Point(24, 164);
			this.partiesPanel.Name = "partiesPanel";
			this.partiesPanel.Size = new System.Drawing.Size(772, 104);
			this.partiesPanel.TabIndex = 2;
			//
			// shipToLabel
			//
			this.shipToLabel.AppearanceKey = "nw-subtitle";
			this.shipToLabel.Location = new System.Drawing.Point(0, 58);
			this.shipToLabel.Name = "shipToLabel";
			this.shipToLabel.Size = new System.Drawing.Size(420, 40);
			this.shipToLabel.TabIndex = 1;
			this.shipToLabel.Text = "Ship to";
			//
			// salesRepAvatar
			//
			this.salesRepAvatar.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.salesRepAvatar.Label = "Sales rep";
			this.salesRepAvatar.Location = new System.Drawing.Point(472, 6);
			this.salesRepAvatar.Name = "salesRepAvatar";
			this.salesRepAvatar.Size = new System.Drawing.Size(300, 48);
			this.salesRepAvatar.SubLabel = "Title";
			this.salesRepAvatar.TabIndex = 2;
			this.salesRepAvatar.Text = "Sales rep";
			this.salesRepAvatar.Click += new System.EventHandler(this.salesRepAvatar_Click);
			//
			// customerAvatar
			//
			this.customerAvatar.Label = "Customer";
			this.customerAvatar.Location = new System.Drawing.Point(0, 6);
			this.customerAvatar.Name = "customerAvatar";
			this.customerAvatar.Shape = System.Windows.Forms.AvatarShape.Rounded;
			this.customerAvatar.Size = new System.Drawing.Size(420, 48);
			this.customerAvatar.SubLabel = "Contact";
			this.customerAvatar.TabIndex = 0;
			this.customerAvatar.Text = "Customer";
			this.customerAvatar.Click += new System.EventHandler(this.customerAvatar_Click);
			//
			// linesGrid
			//
			this.linesGrid.AllowUserToResizeRows = false;
			this.linesGrid.AutoGenerateColumns = false;
			this.linesGrid.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.SingleHorizontal;
			dataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft;
			this.linesGrid.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle1;
			this.linesGrid.ColumnHeadersHeight = 36;
			this.linesGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colProduct,
            this.colQuantity,
            this.colUnitPrice,
            this.colDiscount,
            this.colTotal});
			this.linesGrid.RowTemplate.Height = 46;
			this.linesGrid.Dock = System.Windows.Forms.DockStyle.Fill;
			this.linesGrid.Location = new System.Drawing.Point(24, 268);
			this.linesGrid.Name = "linesGrid";
			this.linesGrid.ReadOnly = true;
			this.linesGrid.RowHeadersVisible = false;
			this.linesGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
			this.linesGrid.Size = new System.Drawing.Size(772, 246);
			this.linesGrid.TabIndex = 3;
			//
			// colProduct
			//
			this.colProduct.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
			this.colProduct.DataPropertyName = "Product";
			this.colProduct.HeaderText = "PRODUCT";
			this.colProduct.Name = "colProduct";
			this.colProduct.SubtitleMember = "Category";
			//
			// colQuantity
			//
			dataGridViewCellStyle2.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colQuantity.DefaultCellStyle = dataGridViewCellStyle2;
			this.colQuantity.DataPropertyName = "Quantity";
			dataGridViewCellStyle3.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colQuantity.HeaderCell.Style = dataGridViewCellStyle3;
			this.colQuantity.HeaderText = "QTY";
			this.colQuantity.Name = "colQuantity";
			this.colQuantity.Width = 70;
			//
			// colUnitPrice
			//
			dataGridViewCellStyle4.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle4.Format = "C2";
			this.colUnitPrice.DefaultCellStyle = dataGridViewCellStyle4;
			this.colUnitPrice.DataPropertyName = "UnitPrice";
			dataGridViewCellStyle5.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colUnitPrice.HeaderCell.Style = dataGridViewCellStyle5;
			this.colUnitPrice.HeaderText = "UNIT PRICE";
			this.colUnitPrice.Name = "colUnitPrice";
			this.colUnitPrice.Width = 110;
			//
			// colDiscount
			//
			dataGridViewCellStyle6.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle6.Format = "0%";
			this.colDiscount.DefaultCellStyle = dataGridViewCellStyle6;
			this.colDiscount.DataPropertyName = "Discount";
			dataGridViewCellStyle7.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colDiscount.HeaderCell.Style = dataGridViewCellStyle7;
			this.colDiscount.HeaderText = "DISCOUNT";
			this.colDiscount.Name = "colDiscount";
			this.colDiscount.Width = 96;
			//
			// colTotal
			//
			dataGridViewCellStyle8.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			dataGridViewCellStyle8.Format = "C2";
			this.colTotal.DefaultCellStyle = dataGridViewCellStyle8;
			this.colTotal.DataPropertyName = "Total";
			dataGridViewCellStyle9.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleRight;
			this.colTotal.HeaderCell.Style = dataGridViewCellStyle9;
			this.colTotal.HeaderText = "TOTAL";
			this.colTotal.Name = "colTotal";
			this.colTotal.Width = 110;
			//
			// footerPanel
			//
			this.footerPanel.AppearanceKey = "nw-view";
			this.footerPanel.Controls.Add(this.totalsLabel);
			this.footerPanel.Controls.Add(this.shipButton);
			this.footerPanel.Controls.Add(this.closeButton);
			this.footerPanel.Dock = System.Windows.Forms.DockStyle.Bottom;
			this.footerPanel.Location = new System.Drawing.Point(24, 514);
			this.footerPanel.Name = "footerPanel";
			this.footerPanel.Size = new System.Drawing.Size(772, 64);
			this.footerPanel.TabIndex = 4;
			//
			// totalsLabel
			//
			this.totalsLabel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
			this.totalsLabel.AppearanceKey = "nw-strong";
			this.totalsLabel.Location = new System.Drawing.Point(0, 20);
			this.totalsLabel.Name = "totalsLabel";
			this.totalsLabel.Size = new System.Drawing.Size(460, 24);
			this.totalsLabel.TabIndex = 0;
			this.totalsLabel.Text = "Total";
			//
			// shipButton
			//
			this.shipButton.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.shipButton.AppearanceKey = "nw-button-primary";
			this.shipButton.ImageAlign = System.Drawing.ContentAlignment.MiddleRight;
			this.shipButton.ImageSource = NorthwindDashboard.Views.DashboardStyle.Icon("ship");
			this.shipButton.Location = new System.Drawing.Point(488, 16);
			this.shipButton.Name = "shipButton";
			this.shipButton.Size = new System.Drawing.Size(170, 36);
			this.shipButton.TabIndex = 1;
			this.shipButton.Text = "Mark as shipped";
			this.shipButton.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
			this.shipButton.Click += new System.EventHandler(this.shipButton_Click);
			//
			// closeButton
			//
			this.closeButton.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
			this.closeButton.AppearanceKey = "nw-button";
			this.closeButton.DialogResult = System.Windows.Forms.DialogResult.Cancel;
			this.closeButton.Location = new System.Drawing.Point(672, 16);
			this.closeButton.Name = "closeButton";
			this.closeButton.Size = new System.Drawing.Size(100, 36);
			this.closeButton.TabIndex = 2;
			this.closeButton.Text = "Close";
			//
			// OrderDialog
			//
			this.CancelButton = this.closeButton;
			this.ClientSize = new System.Drawing.Size(820, 594);
			this.Controls.Add(this.linesGrid);
			this.Controls.Add(this.partiesPanel);
			this.Controls.Add(this.stepper);
			this.Controls.Add(this.headerPanel);
			this.Controls.Add(this.footerPanel);
			this.MaximizeBox = false;
			this.MinimizeBox = false;
			this.Name = "OrderDialog";
			this.Padding = new System.Windows.Forms.Padding(24, 16, 24, 16);
			this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
			this.Text = "Order details";
			this.headerPanel.ResumeLayout(false);
			this.partiesPanel.ResumeLayout(false);
			((System.ComponentModel.ISupportInitialize)(this.linesGrid)).EndInit();
			this.footerPanel.ResumeLayout(false);
			this.ResumeLayout(false);

		}

		#endregion

		private NorthwindDashboard.Controls.CardPanel headerPanel;
		private System.Windows.Forms.Label titleLabel;
		private System.Windows.Forms.Label subtitleLabel;
		private System.Windows.Forms.ChipLabel statusChip;
		private System.Windows.Forms.Stepper stepper;
		private NorthwindDashboard.Controls.CardPanel partiesPanel;
		private System.Windows.Forms.Avatar customerAvatar;
		private System.Windows.Forms.Avatar salesRepAvatar;
		private System.Windows.Forms.Label shipToLabel;
		private System.Windows.Forms.DataGridView linesGrid;
		private System.Windows.Forms.DataGridViewSubtitleColumn colProduct;
		private System.Windows.Forms.DataGridViewTextBoxColumn colQuantity;
		private System.Windows.Forms.DataGridViewTextBoxColumn colUnitPrice;
		private System.Windows.Forms.DataGridViewTextBoxColumn colDiscount;
		private System.Windows.Forms.DataGridViewTextBoxColumn colTotal;
		private NorthwindDashboard.Controls.CardPanel footerPanel;
		private System.Windows.Forms.Label totalsLabel;
		private NorthwindDashboard.Controls.StyledButton shipButton;
		private NorthwindDashboard.Controls.StyledButton closeButton;
	}
}
