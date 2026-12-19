#nullable disable

namespace CustomerDesk
{
    partial class MainForm
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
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

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
            System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle1 = new System.Windows.Forms.DataGridViewCellStyle();
            System.Windows.Forms.DataGridViewCellStyle dataGridViewCellStyle2 = new System.Windows.Forms.DataGridViewCellStyle();
            System.Windows.Forms.TreeNode treeNode1 = new System.Windows.Forms.TreeNode("Gold");
            System.Windows.Forms.TreeNode treeNode2 = new System.Windows.Forms.TreeNode("Platinum");
            System.Windows.Forms.TreeNode treeNode3 = new System.Windows.Forms.TreeNode("Silver");
            System.Windows.Forms.TreeNode treeNode4 = new System.Windows.Forms.TreeNode("Bronze");
            System.Windows.Forms.TreeNode treeNode5 = new System.Windows.Forms.TreeNode("All customers", new System.Windows.Forms.TreeNode[] {
            treeNode1,
            treeNode2,
            treeNode3,
            treeNode4});
            this.menuStrip = new System.Windows.Forms.MenuStrip();
            this.fileMenu = new System.Windows.Forms.ToolStripMenuItem();
            this.newMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.openMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.saveMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.fileSeparator = new System.Windows.Forms.ToolStripSeparator();
            this.exitMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.editMenu = new System.Windows.Forms.ToolStripMenuItem();
            this.colorMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.fontMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.preferencesMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.helpMenu = new System.Windows.Forms.ToolStripMenuItem();
            this.aboutMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.toolStrip = new System.Windows.Forms.ToolStrip();
            this.openButton = new System.Windows.Forms.ToolStripButton();
            this.saveButton = new System.Windows.Forms.ToolStripButton();
            this.toolSeparator = new System.Windows.Forms.ToolStripSeparator();
            this.addButton = new System.Windows.Forms.ToolStripButton();
            this.filterLabel = new System.Windows.Forms.ToolStripLabel();
            this.filterBox = new System.Windows.Forms.ToolStripTextBox();
            this.statusStrip = new System.Windows.Forms.StatusStrip();
            this.statusLabel = new System.Windows.Forms.ToolStripStatusLabel();
            this.countLabel = new System.Windows.Forms.ToolStripStatusLabel();
            this.progressBar = new System.Windows.Forms.ToolStripProgressBar();
            this.splitContainer = new System.Windows.Forms.SplitContainer();
            this.tierTree = new System.Windows.Forms.TreeView();
            this.imageList = new System.Windows.Forms.ImageList(this.components);
            this.tabControl = new System.Windows.Forms.TabControl();
            this.gridPage = new System.Windows.Forms.TabPage();
            this.customerGrid = new System.Windows.Forms.DataGridView();
            this.idColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.nameColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.cityColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.countryColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.sinceColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.creditColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.activeColumn = new System.Windows.Forms.DataGridViewCheckBoxColumn();
            this.tierColumn = new System.Windows.Forms.DataGridViewComboBoxColumn();
            this.gridContextMenu = new System.Windows.Forms.ContextMenuStrip(this.components);
            this.deleteRowMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.customerBindingSource = new System.Windows.Forms.BindingSource(this.components);
            this.detailsPage = new System.Windows.Forms.TabPage();
            this.detailsLayout = new System.Windows.Forms.TableLayoutPanel();
            this.nameLabel = new System.Windows.Forms.Label();
            this.nameBox = new System.Windows.Forms.TextBox();
            this.cityLabel = new System.Windows.Forms.Label();
            this.cityBox = new System.Windows.Forms.TextBox();
            this.tierLabel = new System.Windows.Forms.Label();
            this.tierCombo = new System.Windows.Forms.ComboBox();
            this.sinceLabel = new System.Windows.Forms.Label();
            this.sincePicker = new System.Windows.Forms.DateTimePicker();
            this.creditLabel = new System.Windows.Forms.Label();
            this.creditUpDown = new System.Windows.Forms.NumericUpDown();
            this.activeCheck = new System.Windows.Forms.CheckBox();
            this.contactGroup = new System.Windows.Forms.GroupBox();
            this.phoneRadio = new System.Windows.Forms.RadioButton();
            this.mailRadio = new System.Windows.Forms.RadioButton();
            this.logoBox = new System.Windows.Forms.PictureBox();
            this.websiteLink = new System.Windows.Forms.LinkLabel();
            this.notesBox = new System.Windows.Forms.TextBox();
            this.errorProvider = new System.Windows.Forms.ErrorProvider(this.components);
            this.toolTip = new System.Windows.Forms.ToolTip(this.components);
            this.clockTimer = new System.Windows.Forms.Timer(this.components);
            this.openFileDialog = new System.Windows.Forms.OpenFileDialog();
            this.saveFileDialog = new System.Windows.Forms.SaveFileDialog();
            this.colorDialog = new System.Windows.Forms.ColorDialog();
            this.fontDialog = new System.Windows.Forms.FontDialog();
            this.menuStrip.SuspendLayout();
            this.toolStrip.SuspendLayout();
            this.statusStrip.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer)).BeginInit();
            this.splitContainer.Panel1.SuspendLayout();
            this.splitContainer.Panel2.SuspendLayout();
            this.splitContainer.SuspendLayout();
            this.tabControl.SuspendLayout();
            this.gridPage.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.customerGrid)).BeginInit();
            this.gridContextMenu.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.customerBindingSource)).BeginInit();
            this.detailsPage.SuspendLayout();
            this.detailsLayout.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.creditUpDown)).BeginInit();
            this.contactGroup.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.logoBox)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.errorProvider)).BeginInit();
            this.SuspendLayout();
            //
            // menuStrip
            //
            this.menuStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.fileMenu,
            this.editMenu,
            this.helpMenu});
            this.menuStrip.Location = new System.Drawing.Point(0, 0);
            this.menuStrip.Name = "menuStrip";
            this.menuStrip.Size = new System.Drawing.Size(904, 24);
            this.menuStrip.TabIndex = 0;
            this.menuStrip.Text = "menuStrip";
            //
            // fileMenu
            //
            this.fileMenu.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.newMenuItem,
            this.openMenuItem,
            this.saveMenuItem,
            this.fileSeparator,
            this.exitMenuItem});
            this.fileMenu.Name = "fileMenu";
            this.fileMenu.Size = new System.Drawing.Size(37, 20);
            this.fileMenu.Text = "&File";
            //
            // newMenuItem
            //
            this.newMenuItem.Name = "newMenuItem";
            this.newMenuItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.N)));
            this.newMenuItem.Size = new System.Drawing.Size(180, 22);
            this.newMenuItem.Text = "&New customer";
            this.newMenuItem.Click += new System.EventHandler(this.AddCustomer_Click);
            //
            // openMenuItem
            //
            this.openMenuItem.Name = "openMenuItem";
            this.openMenuItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.O)));
            this.openMenuItem.Size = new System.Drawing.Size(180, 22);
            this.openMenuItem.Text = "&Open...";
            this.openMenuItem.Click += new System.EventHandler(this.Open_Click);
            //
            // saveMenuItem
            //
            this.saveMenuItem.Name = "saveMenuItem";
            this.saveMenuItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.S)));
            this.saveMenuItem.Size = new System.Drawing.Size(180, 22);
            this.saveMenuItem.Text = "&Save as...";
            this.saveMenuItem.Click += new System.EventHandler(this.Save_Click);
            //
            // fileSeparator
            //
            this.fileSeparator.Name = "fileSeparator";
            this.fileSeparator.Size = new System.Drawing.Size(177, 6);
            //
            // exitMenuItem
            //
            this.exitMenuItem.Name = "exitMenuItem";
            this.exitMenuItem.ShortcutKeys = ((System.Windows.Forms.Keys)((System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.F4)));
            this.exitMenuItem.Size = new System.Drawing.Size(180, 22);
            this.exitMenuItem.Text = "E&xit";
            this.exitMenuItem.Click += new System.EventHandler(this.Exit_Click);
            //
            // editMenu
            //
            this.editMenu.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.colorMenuItem,
            this.fontMenuItem,
            this.preferencesMenuItem});
            this.editMenu.Name = "editMenu";
            this.editMenu.Size = new System.Drawing.Size(39, 20);
            this.editMenu.Text = "&Edit";
            //
            // colorMenuItem
            //
            this.colorMenuItem.Name = "colorMenuItem";
            this.colorMenuItem.Size = new System.Drawing.Size(180, 22);
            this.colorMenuItem.Text = "Accent &color...";
            this.colorMenuItem.Click += new System.EventHandler(this.Color_Click);
            //
            // fontMenuItem
            //
            this.fontMenuItem.Name = "fontMenuItem";
            this.fontMenuItem.Size = new System.Drawing.Size(180, 22);
            this.fontMenuItem.Text = "Grid &font...";
            this.fontMenuItem.Click += new System.EventHandler(this.Font_Click);
            //
            // preferencesMenuItem
            //
            this.preferencesMenuItem.Name = "preferencesMenuItem";
            this.preferencesMenuItem.Size = new System.Drawing.Size(180, 22);
            this.preferencesMenuItem.Text = "&Preferences...";
            this.preferencesMenuItem.Click += new System.EventHandler(this.Preferences_Click);
            //
            // helpMenu
            //
            this.helpMenu.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.aboutMenuItem});
            this.helpMenu.Name = "helpMenu";
            this.helpMenu.Size = new System.Drawing.Size(44, 20);
            this.helpMenu.Text = "&Help";
            //
            // aboutMenuItem
            //
            this.aboutMenuItem.Name = "aboutMenuItem";
            this.aboutMenuItem.ShortcutKeys = System.Windows.Forms.Keys.F1;
            this.aboutMenuItem.Size = new System.Drawing.Size(180, 22);
            this.aboutMenuItem.Text = "&About CustomerDesk";
            this.aboutMenuItem.Click += new System.EventHandler(this.About_Click);
            //
            // toolStrip
            //
            this.toolStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.openButton,
            this.saveButton,
            this.toolSeparator,
            this.addButton,
            this.filterLabel,
            this.filterBox});
            this.toolStrip.Location = new System.Drawing.Point(0, 24);
            this.toolStrip.Name = "toolStrip";
            this.toolStrip.Size = new System.Drawing.Size(904, 25);
            this.toolStrip.TabIndex = 1;
            this.toolStrip.Text = "toolStrip";
            //
            // openButton
            //
            this.openButton.Image = ((System.Drawing.Image)(resources.GetObject("openButton.Image")));
            this.openButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            this.openButton.Name = "openButton";
            this.openButton.Size = new System.Drawing.Size(56, 22);
            this.openButton.Text = "Open";
            this.openButton.Click += new System.EventHandler(this.Open_Click);
            //
            // saveButton
            //
            this.saveButton.Image = ((System.Drawing.Image)(resources.GetObject("saveButton.Image")));
            this.saveButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            this.saveButton.Name = "saveButton";
            this.saveButton.Size = new System.Drawing.Size(51, 22);
            this.saveButton.Text = "Save";
            this.saveButton.Click += new System.EventHandler(this.Save_Click);
            //
            // toolSeparator
            //
            this.toolSeparator.Name = "toolSeparator";
            this.toolSeparator.Size = new System.Drawing.Size(6, 25);
            //
            // addButton
            //
            this.addButton.Image = ((System.Drawing.Image)(resources.GetObject("addButton.Image")));
            this.addButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            this.addButton.Name = "addButton";
            this.addButton.Size = new System.Drawing.Size(49, 22);
            this.addButton.Text = "Add";
            this.addButton.ToolTipText = "Add a customer";
            this.addButton.Click += new System.EventHandler(this.AddCustomer_Click);
            //
            // filterLabel
            //
            this.filterLabel.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            this.filterLabel.Name = "filterLabel";
            this.filterLabel.Size = new System.Drawing.Size(36, 22);
            this.filterLabel.Text = "Filter:";
            //
            // filterBox
            //
            this.filterBox.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            this.filterBox.Name = "filterBox";
            this.filterBox.Size = new System.Drawing.Size(140, 25);
            this.filterBox.TextChanged += new System.EventHandler(this.Filter_TextChanged);
            //
            // statusStrip
            //
            this.statusStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.statusLabel,
            this.countLabel,
            this.progressBar});
            this.statusStrip.Location = new System.Drawing.Point(0, 539);
            this.statusStrip.Name = "statusStrip";
            this.statusStrip.Size = new System.Drawing.Size(904, 22);
            this.statusStrip.TabIndex = 2;
            this.statusStrip.Text = "statusStrip";
            //
            // statusLabel
            //
            this.statusLabel.Name = "statusLabel";
            this.statusLabel.Size = new System.Drawing.Size(709, 17);
            this.statusLabel.Spring = true;
            this.statusLabel.Text = "Ready";
            this.statusLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            //
            // countLabel
            //
            this.countLabel.BorderSides = System.Windows.Forms.ToolStripStatusLabelBorderSides.Left;
            this.countLabel.Name = "countLabel";
            this.countLabel.Size = new System.Drawing.Size(78, 17);
            this.countLabel.Text = "0 customers";
            //
            // progressBar
            //
            this.progressBar.Name = "progressBar";
            this.progressBar.Size = new System.Drawing.Size(100, 16);
            this.progressBar.Value = 60;
            //
            // splitContainer
            //
            this.splitContainer.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitContainer.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
            this.splitContainer.Location = new System.Drawing.Point(0, 49);
            this.splitContainer.Name = "splitContainer";
            //
            // splitContainer.Panel1
            //
            this.splitContainer.Panel1.Controls.Add(this.tierTree);
            //
            // splitContainer.Panel2
            //
            this.splitContainer.Panel2.Controls.Add(this.tabControl);
            this.splitContainer.Size = new System.Drawing.Size(904, 490);
            this.splitContainer.SplitterDistance = 180;
            this.splitContainer.TabIndex = 3;
            //
            // tierTree
            //
            this.tierTree.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tierTree.HideSelection = false;
            this.tierTree.ImageIndex = 0;
            this.tierTree.ImageList = this.imageList;
            this.tierTree.Location = new System.Drawing.Point(0, 0);
            this.tierTree.Name = "tierTree";
            treeNode1.ImageIndex = 0;
            treeNode1.Name = "Gold";
            treeNode1.SelectedImageIndex = 0;
            treeNode1.Text = "Gold";
            treeNode2.ImageIndex = 1;
            treeNode2.Name = "Platinum";
            treeNode2.SelectedImageIndex = 1;
            treeNode2.Text = "Platinum";
            treeNode3.ImageIndex = 2;
            treeNode3.Name = "Silver";
            treeNode3.SelectedImageIndex = 2;
            treeNode3.Text = "Silver";
            treeNode4.ImageIndex = 3;
            treeNode4.Name = "Bronze";
            treeNode4.SelectedImageIndex = 3;
            treeNode4.Text = "Bronze";
            treeNode5.ImageKey = "all.png";
            treeNode5.Name = "All";
            treeNode5.SelectedImageKey = "all.png";
            treeNode5.Text = "All customers";
            this.tierTree.Nodes.AddRange(new System.Windows.Forms.TreeNode[] {
            treeNode5});
            this.tierTree.SelectedImageIndex = 0;
            this.tierTree.Size = new System.Drawing.Size(180, 490);
            this.tierTree.TabIndex = 0;
            this.tierTree.AfterSelect += new System.Windows.Forms.TreeViewEventHandler(this.TierTree_AfterSelect);
            //
            // imageList
            //
            this.imageList.ColorDepth = System.Windows.Forms.ColorDepth.Depth32Bit;
            this.imageList.ImageStream = ((System.Windows.Forms.ImageListStreamer)(resources.GetObject("imageList.ImageStream")));
            this.imageList.TransparentColor = System.Drawing.Color.Transparent;
            this.imageList.Images.SetKeyName(0, "gold.png");
            this.imageList.Images.SetKeyName(1, "platinum.png");
            this.imageList.Images.SetKeyName(2, "silver.png");
            this.imageList.Images.SetKeyName(3, "bronze.png");
            this.imageList.Images.SetKeyName(4, "all.png");
            //
            // tabControl
            //
            this.tabControl.Controls.Add(this.gridPage);
            this.tabControl.Controls.Add(this.detailsPage);
            this.tabControl.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tabControl.Location = new System.Drawing.Point(0, 0);
            this.tabControl.Name = "tabControl";
            this.tabControl.SelectedIndex = 0;
            this.tabControl.Size = new System.Drawing.Size(720, 490);
            this.tabControl.TabIndex = 0;
            //
            // gridPage
            //
            this.gridPage.Controls.Add(this.customerGrid);
            this.gridPage.Location = new System.Drawing.Point(4, 24);
            this.gridPage.Name = "gridPage";
            this.gridPage.Padding = new System.Windows.Forms.Padding(3);
            this.gridPage.Size = new System.Drawing.Size(712, 462);
            this.gridPage.TabIndex = 0;
            this.gridPage.Text = "Customers";
            this.gridPage.UseVisualStyleBackColor = true;
            //
            // customerGrid
            //
            this.customerGrid.AllowUserToAddRows = false;
            dataGridViewCellStyle1.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(245)))), ((int)(((byte)(248)))), ((int)(((byte)(252)))));
            this.customerGrid.AlternatingRowsDefaultCellStyle = dataGridViewCellStyle1;
            this.customerGrid.AutoGenerateColumns = false;
            this.customerGrid.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.Fill;
            this.customerGrid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.customerGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.idColumn,
            this.nameColumn,
            this.cityColumn,
            this.countryColumn,
            this.sinceColumn,
            this.creditColumn,
            this.activeColumn,
            this.tierColumn});
            this.customerGrid.ContextMenuStrip = this.gridContextMenu;
            this.customerGrid.DataSource = this.customerBindingSource;
            this.customerGrid.Dock = System.Windows.Forms.DockStyle.Fill;
            this.customerGrid.Location = new System.Drawing.Point(3, 3);
            this.customerGrid.Name = "customerGrid";
            this.customerGrid.RowHeadersWidth = 28;
            this.customerGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.customerGrid.Size = new System.Drawing.Size(706, 456);
            this.customerGrid.TabIndex = 0;
            this.customerGrid.DataError += new System.Windows.Forms.DataGridViewDataErrorEventHandler(this.CustomerGrid_DataError);
            //
            // idColumn
            //
            this.idColumn.DataPropertyName = "Id";
            this.idColumn.FillWeight = 30F;
            this.idColumn.HeaderText = "Id";
            this.idColumn.Name = "idColumn";
            this.idColumn.ReadOnly = true;
            //
            // nameColumn
            //
            this.nameColumn.DataPropertyName = "Name";
            this.nameColumn.FillWeight = 160F;
            this.nameColumn.HeaderText = "Name";
            this.nameColumn.Name = "nameColumn";
            //
            // cityColumn
            //
            this.cityColumn.DataPropertyName = "City";
            this.cityColumn.HeaderText = "City";
            this.cityColumn.Name = "cityColumn";
            //
            // countryColumn
            //
            this.countryColumn.DataPropertyName = "Country";
            this.countryColumn.HeaderText = "Country";
            this.countryColumn.Name = "countryColumn";
            //
            // sinceColumn
            //
            this.sinceColumn.DataPropertyName = "Since";
            dataGridViewCellStyle2.Format = "d";
            this.sinceColumn.DefaultCellStyle = dataGridViewCellStyle2;
            this.sinceColumn.FillWeight = 80F;
            this.sinceColumn.HeaderText = "Customer since";
            this.sinceColumn.Name = "sinceColumn";
            //
            // creditColumn
            //
            this.creditColumn.DataPropertyName = "Credit";
            this.creditColumn.FillWeight = 70F;
            this.creditColumn.HeaderText = "Credit";
            this.creditColumn.Name = "creditColumn";
            //
            // activeColumn
            //
            this.activeColumn.DataPropertyName = "Active";
            this.activeColumn.FillWeight = 45F;
            this.activeColumn.HeaderText = "Active";
            this.activeColumn.Name = "activeColumn";
            //
            // tierColumn
            //
            this.tierColumn.DataPropertyName = "Tier";
            this.tierColumn.FillWeight = 70F;
            this.tierColumn.HeaderText = "Tier";
            this.tierColumn.Name = "tierColumn";
            //
            // gridContextMenu
            //
            this.gridContextMenu.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.deleteRowMenuItem});
            this.gridContextMenu.Name = "gridContextMenu";
            this.gridContextMenu.Size = new System.Drawing.Size(165, 26);
            //
            // deleteRowMenuItem
            //
            this.deleteRowMenuItem.Name = "deleteRowMenuItem";
            this.deleteRowMenuItem.ShortcutKeys = System.Windows.Forms.Keys.Delete;
            this.deleteRowMenuItem.Size = new System.Drawing.Size(164, 22);
            this.deleteRowMenuItem.Text = "&Delete customer";
            this.deleteRowMenuItem.Click += new System.EventHandler(this.DeleteCustomer_Click);
            //
            // customerBindingSource
            //
            this.customerBindingSource.DataSource = typeof(CustomerDesk.Customer);
            this.customerBindingSource.CurrentChanged += new System.EventHandler(this.CustomerBindingSource_CurrentChanged);
            //
            // detailsPage
            //
            this.detailsPage.Controls.Add(this.detailsLayout);
            this.detailsPage.Location = new System.Drawing.Point(4, 24);
            this.detailsPage.Name = "detailsPage";
            this.detailsPage.Padding = new System.Windows.Forms.Padding(8);
            this.detailsPage.Size = new System.Drawing.Size(712, 462);
            this.detailsPage.TabIndex = 1;
            this.detailsPage.Text = "Details";
            this.detailsPage.UseVisualStyleBackColor = true;
            //
            // detailsLayout
            //
            this.detailsLayout.ColumnCount = 3;
            this.detailsLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 110F));
            this.detailsLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.detailsLayout.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Absolute, 130F));
            this.detailsLayout.Controls.Add(this.nameLabel, 0, 0);
            this.detailsLayout.Controls.Add(this.nameBox, 1, 0);
            this.detailsLayout.Controls.Add(this.cityLabel, 0, 1);
            this.detailsLayout.Controls.Add(this.cityBox, 1, 1);
            this.detailsLayout.Controls.Add(this.tierLabel, 0, 2);
            this.detailsLayout.Controls.Add(this.tierCombo, 1, 2);
            this.detailsLayout.Controls.Add(this.sinceLabel, 0, 3);
            this.detailsLayout.Controls.Add(this.sincePicker, 1, 3);
            this.detailsLayout.Controls.Add(this.creditLabel, 0, 4);
            this.detailsLayout.Controls.Add(this.creditUpDown, 1, 4);
            this.detailsLayout.Controls.Add(this.activeCheck, 1, 5);
            this.detailsLayout.Controls.Add(this.contactGroup, 1, 6);
            this.detailsLayout.Controls.Add(this.logoBox, 2, 0);
            this.detailsLayout.Controls.Add(this.websiteLink, 2, 4);
            this.detailsLayout.Controls.Add(this.notesBox, 0, 7);
            this.detailsLayout.Dock = System.Windows.Forms.DockStyle.Fill;
            this.detailsLayout.Location = new System.Drawing.Point(8, 8);
            this.detailsLayout.Name = "detailsLayout";
            this.detailsLayout.RowCount = 8;
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 30F));
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 28F));
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 60F));
            this.detailsLayout.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.detailsLayout.Size = new System.Drawing.Size(696, 446);
            this.detailsLayout.TabIndex = 0;
            //
            // nameLabel
            //
            this.nameLabel.Anchor = System.Windows.Forms.AnchorStyles.Left;
            this.nameLabel.AutoSize = true;
            this.nameLabel.Location = new System.Drawing.Point(3, 7);
            this.nameLabel.Name = "nameLabel";
            this.nameLabel.Size = new System.Drawing.Size(42, 15);
            this.nameLabel.TabIndex = 0;
            this.nameLabel.Text = "&Name:";
            //
            // nameBox
            //
            this.nameBox.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right)));
            this.nameBox.DataBindings.Add(new System.Windows.Forms.Binding("Text", this.customerBindingSource, "Name", true, System.Windows.Forms.DataSourceUpdateMode.OnPropertyChanged));
            this.nameBox.Location = new System.Drawing.Point(113, 3);
            this.nameBox.Name = "nameBox";
            this.nameBox.Size = new System.Drawing.Size(430, 23);
            this.nameBox.TabIndex = 1;
            this.toolTip.SetToolTip(this.nameBox, "The legal name of the customer");
            //
            // cityLabel
            //
            this.cityLabel.Anchor = System.Windows.Forms.AnchorStyles.Left;
            this.cityLabel.AutoSize = true;
            this.cityLabel.Location = new System.Drawing.Point(3, 37);
            this.cityLabel.Name = "cityLabel";
            this.cityLabel.Size = new System.Drawing.Size(31, 15);
            this.cityLabel.TabIndex = 2;
            this.cityLabel.Text = "&City:";
            //
            // cityBox
            //
            this.cityBox.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right)));
            this.cityBox.DataBindings.Add(new System.Windows.Forms.Binding("Text", this.customerBindingSource, "City", true));
            this.cityBox.Location = new System.Drawing.Point(113, 33);
            this.cityBox.Name = "cityBox";
            this.cityBox.Size = new System.Drawing.Size(430, 23);
            this.cityBox.TabIndex = 3;
            //
            // tierLabel
            //
            this.tierLabel.Anchor = System.Windows.Forms.AnchorStyles.Left;
            this.tierLabel.AutoSize = true;
            this.tierLabel.Location = new System.Drawing.Point(3, 67);
            this.tierLabel.Name = "tierLabel";
            this.tierLabel.Size = new System.Drawing.Size(29, 15);
            this.tierLabel.TabIndex = 4;
            this.tierLabel.Text = "&Tier:";
            //
            // tierCombo
            //
            this.tierCombo.DataBindings.Add(new System.Windows.Forms.Binding("SelectedItem", this.customerBindingSource, "Tier", true));
            this.tierCombo.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.tierCombo.FormattingEnabled = true;
            this.tierCombo.Location = new System.Drawing.Point(113, 63);
            this.tierCombo.Name = "tierCombo";
            this.tierCombo.Size = new System.Drawing.Size(160, 23);
            this.tierCombo.TabIndex = 5;
            //
            // sinceLabel
            //
            this.sinceLabel.Anchor = System.Windows.Forms.AnchorStyles.Left;
            this.sinceLabel.AutoSize = true;
            this.sinceLabel.Location = new System.Drawing.Point(3, 97);
            this.sinceLabel.Name = "sinceLabel";
            this.sinceLabel.Size = new System.Drawing.Size(92, 15);
            this.sinceLabel.TabIndex = 6;
            this.sinceLabel.Text = "Customer &since:";
            //
            // sincePicker
            //
            this.sincePicker.DataBindings.Add(new System.Windows.Forms.Binding("Value", this.customerBindingSource, "Since", true));
            this.sincePicker.Format = System.Windows.Forms.DateTimePickerFormat.Short;
            this.sincePicker.Location = new System.Drawing.Point(113, 93);
            this.sincePicker.Name = "sincePicker";
            this.sincePicker.Size = new System.Drawing.Size(160, 23);
            this.sincePicker.TabIndex = 7;
            //
            // creditLabel
            //
            this.creditLabel.Anchor = System.Windows.Forms.AnchorStyles.Left;
            this.creditLabel.AutoSize = true;
            this.creditLabel.Location = new System.Drawing.Point(3, 127);
            this.creditLabel.Name = "creditLabel";
            this.creditLabel.Size = new System.Drawing.Size(42, 15);
            this.creditLabel.TabIndex = 8;
            this.creditLabel.Text = "C&redit:";
            //
            // creditUpDown
            //
            this.creditUpDown.DataBindings.Add(new System.Windows.Forms.Binding("Value", this.customerBindingSource, "Credit", true));
            this.creditUpDown.DecimalPlaces = 2;
            this.creditUpDown.Increment = new decimal(new int[] {
            100,
            0,
            0,
            0});
            this.creditUpDown.Location = new System.Drawing.Point(113, 123);
            this.creditUpDown.Maximum = new decimal(new int[] {
            1000000,
            0,
            0,
            0});
            this.creditUpDown.Name = "creditUpDown";
            this.creditUpDown.Size = new System.Drawing.Size(160, 23);
            this.creditUpDown.TabIndex = 9;
            this.creditUpDown.ThousandsSeparator = true;
            //
            // activeCheck
            //
            this.activeCheck.AutoSize = true;
            this.activeCheck.DataBindings.Add(new System.Windows.Forms.Binding("Checked", this.customerBindingSource, "Active", true));
            this.activeCheck.Location = new System.Drawing.Point(113, 153);
            this.activeCheck.Name = "activeCheck";
            this.activeCheck.Size = new System.Drawing.Size(110, 19);
            this.activeCheck.TabIndex = 10;
            this.activeCheck.Text = "&Active customer";
            this.activeCheck.UseVisualStyleBackColor = true;
            //
            // contactGroup
            //
            this.contactGroup.Controls.Add(this.phoneRadio);
            this.contactGroup.Controls.Add(this.mailRadio);
            this.contactGroup.Location = new System.Drawing.Point(113, 181);
            this.contactGroup.Name = "contactGroup";
            this.contactGroup.Size = new System.Drawing.Size(260, 52);
            this.contactGroup.TabIndex = 11;
            this.contactGroup.TabStop = false;
            this.contactGroup.Text = "Preferred contact";
            //
            // phoneRadio
            //
            this.phoneRadio.AutoSize = true;
            this.phoneRadio.Location = new System.Drawing.Point(110, 22);
            this.phoneRadio.Name = "phoneRadio";
            this.phoneRadio.Size = new System.Drawing.Size(59, 19);
            this.phoneRadio.TabIndex = 1;
            this.phoneRadio.Text = "&Phone";
            this.phoneRadio.UseVisualStyleBackColor = true;
            //
            // mailRadio
            //
            this.mailRadio.AutoSize = true;
            this.mailRadio.Checked = true;
            this.mailRadio.Location = new System.Drawing.Point(12, 22);
            this.mailRadio.Name = "mailRadio";
            this.mailRadio.Size = new System.Drawing.Size(59, 19);
            this.mailRadio.TabIndex = 0;
            this.mailRadio.TabStop = true;
            this.mailRadio.Text = "E-&mail";
            this.mailRadio.UseVisualStyleBackColor = true;
            //
            // logoBox
            //
            this.logoBox.Anchor = System.Windows.Forms.AnchorStyles.Top;
            this.logoBox.Location = new System.Drawing.Point(583, 3);
            this.logoBox.Name = "logoBox";
            this.detailsLayout.SetRowSpan(this.logoBox, 4);
            this.logoBox.Size = new System.Drawing.Size(96, 96);
            this.logoBox.SizeMode = System.Windows.Forms.PictureBoxSizeMode.Zoom;
            this.logoBox.TabIndex = 12;
            this.logoBox.TabStop = false;
            //
            // websiteLink
            //
            this.websiteLink.Anchor = System.Windows.Forms.AnchorStyles.None;
            this.websiteLink.AutoSize = true;
            this.websiteLink.Location = new System.Drawing.Point(585, 127);
            this.websiteLink.Name = "websiteLink";
            this.websiteLink.Size = new System.Drawing.Size(92, 15);
            this.websiteLink.TabIndex = 13;
            this.websiteLink.TabStop = true;
            this.websiteLink.Text = "Open web page";
            this.websiteLink.LinkClicked += new System.Windows.Forms.LinkLabelLinkClickedEventHandler(this.WebsiteLink_LinkClicked);
            //
            // notesBox
            //
            this.detailsLayout.SetColumnSpan(this.notesBox, 3);
            this.notesBox.Dock = System.Windows.Forms.DockStyle.Fill;
            this.notesBox.Location = new System.Drawing.Point(3, 241);
            this.notesBox.Multiline = true;
            this.notesBox.Name = "notesBox";
            this.notesBox.ReadOnly = true;
            this.notesBox.ScrollBars = System.Windows.Forms.ScrollBars.Vertical;
            this.notesBox.Size = new System.Drawing.Size(690, 202);
            this.notesBox.TabIndex = 14;
            //
            // errorProvider
            //
            this.errorProvider.ContainerControl = this;
            this.errorProvider.DataSource = this.customerBindingSource;
            //
            // clockTimer
            //
            this.clockTimer.Interval = 1000;
            this.clockTimer.Tick += new System.EventHandler(this.ClockTimer_Tick);
            //
            // openFileDialog
            //
            this.openFileDialog.DefaultExt = "csv";
            this.openFileDialog.Filter = "Customer lists (*.csv)|*.csv|All files (*.*)|*.*";
            this.openFileDialog.Title = "Open a customer list";
            //
            // saveFileDialog
            //
            this.saveFileDialog.DefaultExt = "csv";
            this.saveFileDialog.Filter = "Customer lists (*.csv)|*.csv";
            //
            // fontDialog
            //
            this.fontDialog.ShowColor = true;
            //
            // MainForm
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(904, 561);
            this.Controls.Add(this.splitContainer);
            this.Controls.Add(this.statusStrip);
            this.Controls.Add(this.toolStrip);
            this.Controls.Add(this.menuStrip);
            this.Icon = ((System.Drawing.Icon)(resources.GetObject("$this.Icon")));
            this.MainMenuStrip = this.menuStrip;
            this.MinimumSize = new System.Drawing.Size(640, 400);
            this.Name = "MainForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "CustomerDesk";
            this.FormClosing += new System.Windows.Forms.FormClosingEventHandler(this.MainForm_FormClosing);
            this.Load += new System.EventHandler(this.MainForm_Load);
            this.menuStrip.ResumeLayout(false);
            this.menuStrip.PerformLayout();
            this.toolStrip.ResumeLayout(false);
            this.toolStrip.PerformLayout();
            this.statusStrip.ResumeLayout(false);
            this.statusStrip.PerformLayout();
            this.splitContainer.Panel1.ResumeLayout(false);
            this.splitContainer.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer)).EndInit();
            this.splitContainer.ResumeLayout(false);
            this.tabControl.ResumeLayout(false);
            this.gridPage.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.customerGrid)).EndInit();
            this.gridContextMenu.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.customerBindingSource)).EndInit();
            this.detailsPage.ResumeLayout(false);
            this.detailsLayout.ResumeLayout(false);
            this.detailsLayout.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.creditUpDown)).EndInit();
            this.contactGroup.ResumeLayout(false);
            this.contactGroup.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.logoBox)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.errorProvider)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.MenuStrip menuStrip;
        private System.Windows.Forms.ToolStripMenuItem fileMenu;
        private System.Windows.Forms.ToolStripMenuItem newMenuItem;
        private System.Windows.Forms.ToolStripMenuItem openMenuItem;
        private System.Windows.Forms.ToolStripMenuItem saveMenuItem;
        private System.Windows.Forms.ToolStripSeparator fileSeparator;
        private System.Windows.Forms.ToolStripMenuItem exitMenuItem;
        private System.Windows.Forms.ToolStripMenuItem editMenu;
        private System.Windows.Forms.ToolStripMenuItem colorMenuItem;
        private System.Windows.Forms.ToolStripMenuItem fontMenuItem;
        private System.Windows.Forms.ToolStripMenuItem preferencesMenuItem;
        private System.Windows.Forms.ToolStripMenuItem helpMenu;
        private System.Windows.Forms.ToolStripMenuItem aboutMenuItem;
        private System.Windows.Forms.ToolStrip toolStrip;
        private System.Windows.Forms.ToolStripButton openButton;
        private System.Windows.Forms.ToolStripButton saveButton;
        private System.Windows.Forms.ToolStripSeparator toolSeparator;
        private System.Windows.Forms.ToolStripButton addButton;
        private System.Windows.Forms.ToolStripLabel filterLabel;
        private System.Windows.Forms.ToolStripTextBox filterBox;
        private System.Windows.Forms.StatusStrip statusStrip;
        private System.Windows.Forms.ToolStripStatusLabel statusLabel;
        private System.Windows.Forms.ToolStripStatusLabel countLabel;
        private System.Windows.Forms.ToolStripProgressBar progressBar;
        private System.Windows.Forms.SplitContainer splitContainer;
        private System.Windows.Forms.TreeView tierTree;
        private System.Windows.Forms.ImageList imageList;
        private System.Windows.Forms.TabControl tabControl;
        private System.Windows.Forms.TabPage gridPage;
        private System.Windows.Forms.DataGridView customerGrid;
        private System.Windows.Forms.DataGridViewTextBoxColumn idColumn;
        private System.Windows.Forms.DataGridViewTextBoxColumn nameColumn;
        private System.Windows.Forms.DataGridViewTextBoxColumn cityColumn;
        private System.Windows.Forms.DataGridViewTextBoxColumn countryColumn;
        private System.Windows.Forms.DataGridViewTextBoxColumn sinceColumn;
        private System.Windows.Forms.DataGridViewTextBoxColumn creditColumn;
        private System.Windows.Forms.DataGridViewCheckBoxColumn activeColumn;
        private System.Windows.Forms.DataGridViewComboBoxColumn tierColumn;
        private System.Windows.Forms.ContextMenuStrip gridContextMenu;
        private System.Windows.Forms.ToolStripMenuItem deleteRowMenuItem;
        private System.Windows.Forms.BindingSource customerBindingSource;
        private System.Windows.Forms.TabPage detailsPage;
        private System.Windows.Forms.TableLayoutPanel detailsLayout;
        private System.Windows.Forms.Label nameLabel;
        private System.Windows.Forms.TextBox nameBox;
        private System.Windows.Forms.Label cityLabel;
        private System.Windows.Forms.TextBox cityBox;
        private System.Windows.Forms.Label tierLabel;
        private System.Windows.Forms.ComboBox tierCombo;
        private System.Windows.Forms.Label sinceLabel;
        private System.Windows.Forms.DateTimePicker sincePicker;
        private System.Windows.Forms.Label creditLabel;
        private System.Windows.Forms.NumericUpDown creditUpDown;
        private System.Windows.Forms.CheckBox activeCheck;
        private System.Windows.Forms.GroupBox contactGroup;
        private System.Windows.Forms.RadioButton phoneRadio;
        private System.Windows.Forms.RadioButton mailRadio;
        private System.Windows.Forms.PictureBox logoBox;
        private System.Windows.Forms.LinkLabel websiteLink;
        private System.Windows.Forms.TextBox notesBox;
        private System.Windows.Forms.ErrorProvider errorProvider;
        private System.Windows.Forms.ToolTip toolTip;
        private System.Windows.Forms.Timer clockTimer;
        private System.Windows.Forms.OpenFileDialog openFileDialog;
        private System.Windows.Forms.SaveFileDialog saveFileDialog;
        private System.Windows.Forms.ColorDialog colorDialog;
        private System.Windows.Forms.FontDialog fontDialog;
    }
}
