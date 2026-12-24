// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests.Xaml.Code;

// The forms of this folder with the code the designer generates: what the forms of Forms.Xaml.cs must be equal to.

public class MainForm : Form
{
    private readonly System.ComponentModel.IContainer components;
    private readonly ToolTip toolTip1;
    private readonly Timer timer1;
    private readonly BindingSource customers;
    private readonly BindingSource orders;
    private readonly ContextMenuStrip contextMenu1;
    private readonly ToolStripMenuItem menuCopy;
    private readonly ToolStripMenuItem menuMore;
    private readonly ToolStripMenuItem menuPaste;
    private readonly MenuStrip menuStrip1;
    private readonly ToolStripMenuItem menuFile;
    private readonly SplitContainer splitContainer1;
    private readonly TreeView treeView1;
    private readonly TabControl tabControl1;
    private readonly TabPage tabGeneral;
    private readonly TabPage tabOrders;
    private readonly TableLayoutPanel tableLayoutPanel1;
    private readonly TextBox textName;
    private readonly TextBox textCredit;
    private readonly ComboBox comboCountry;
    private readonly NumericUpDown numericUpDown1;
    private readonly DataGridView gridOrders;
    private readonly DataGridViewTextBoxColumn colDate;
    private readonly DataGridViewTextBoxColumn colTotal;
    private readonly ListView listView1;
    private readonly ColumnHeader columnFile;
    private readonly ColumnHeader columnSize;
    private readonly FlowLayoutPanel flowLayoutPanel1;
    private readonly Button buttonSave;
    protected readonly Button buttonCancel;
    private readonly PictureBox pictureBox1;
    private readonly Label labelTitle;

    public string Log = "";

    private void any_Changed(object? sender, EventArgs e) => Log += "changed;";

    private static void timer1_Tick(object? sender, EventArgs e)
    {
    }

    private void buttonSave_Click(object? sender, EventArgs e) => Log += "save;";

    protected virtual void buttonCancel_Click(object? sender, EventArgs e) => Log += "cancel;";

    private void MainForm_Load(object? sender, EventArgs e) => Log += "load;";

    public MainForm()
    {
        components = new System.ComponentModel.Container();
        toolTip1 = new ToolTip(components);
        timer1 = new Timer(components);
        customers = new BindingSource(components);
        orders = new BindingSource(components);
        contextMenu1 = new ContextMenuStrip(components);
        menuCopy = new ToolStripMenuItem();
        menuMore = new ToolStripMenuItem();
        menuPaste = new ToolStripMenuItem();
        splitContainer1 = new SplitContainer();
        treeView1 = new TreeView();
        tabControl1 = new TabControl();
        tabGeneral = new TabPage();
        tableLayoutPanel1 = new TableLayoutPanel();
        textName = new TextBox();
        textCredit = new TextBox();
        comboCountry = new ComboBox();
        numericUpDown1 = new NumericUpDown();
        tabOrders = new TabPage();
        gridOrders = new DataGridView();
        colDate = new DataGridViewTextBoxColumn();
        colTotal = new DataGridViewTextBoxColumn();
        listView1 = new ListView();
        columnFile = new ColumnHeader();
        columnSize = new ColumnHeader();
        flowLayoutPanel1 = new FlowLayoutPanel();
        buttonSave = new Button();
        buttonCancel = new Button();
        pictureBox1 = new PictureBox();
        labelTitle = new Label();
        menuStrip1 = new MenuStrip();
        menuFile = new ToolStripMenuItem();
        ((System.ComponentModel.ISupportInitialize)customers).BeginInit();
        ((System.ComponentModel.ISupportInitialize)orders).BeginInit();
        contextMenu1.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();
        splitContainer1.Panel1.SuspendLayout();
        splitContainer1.Panel2.SuspendLayout();
        splitContainer1.SuspendLayout();
        tabControl1.SuspendLayout();
        tabGeneral.SuspendLayout();
        tableLayoutPanel1.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)numericUpDown1).BeginInit();
        tabOrders.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridOrders).BeginInit();
        flowLayoutPanel1.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)pictureBox1).BeginInit();
        menuStrip1.SuspendLayout();
        SuspendLayout();
        toolTip1.InitialDelay = 250;
        timer1.Interval = 5000;
        timer1.Tick += timer1_Tick;
        customers.DataSource = typeof(Customer);
        orders.DataMember = "Orders";
        orders.DataSource = customers;
        contextMenu1.Items.AddRange(new ToolStripItem[] { menuCopy, menuMore });
        contextMenu1.Name = "contextMenu1";
        menuCopy.Name = "menuCopy";
        menuCopy.ShortcutKeys = Keys.Control | Keys.C;
        menuCopy.Text = "Copy";
        menuMore.DropDownItems.AddRange(new ToolStripItem[] { menuPaste });
        menuMore.Name = "menuMore";
        menuMore.Text = "More";
        menuPaste.Name = "menuPaste";
        menuPaste.Text = "Paste";
        splitContainer1.Dock = DockStyle.Fill;
        splitContainer1.Name = "splitContainer1";
        splitContainer1.Panel1.BackColor = Color.FromArgb(240, 244, 248);
        splitContainer1.Panel1.Controls.Add(treeView1);
        splitContainer1.Panel2.Controls.Add(tabControl1);
        splitContainer1.Size = new Size(800, 480);
        splitContainer1.SplitterDistance = 220;
        splitContainer1.TabIndex = 0;
        treeView1.ContextMenuStrip = contextMenu1;
        treeView1.Dock = DockStyle.Fill;
        treeView1.Name = "treeView1";
        treeView1.Nodes.AddRange(new TreeNode[] { new("Customers", new TreeNode[] { new("Orders") { Name = "nodeOrders" } }) { Name = "nodeCustomers" } });
        tabControl1.Controls.Add(tabGeneral);
        tabControl1.Controls.Add(tabOrders);
        tabControl1.Dock = DockStyle.Fill;
        tabControl1.Name = "tabControl1";
        tabControl1.SelectedIndex = 1;
        tabControl1.SelectedIndexChanged += any_Changed;
        tabGeneral.Controls.Add(tableLayoutPanel1);
        tabGeneral.Name = "tabGeneral";
        tabGeneral.Padding = new Padding(3);
        tabGeneral.Text = "General";
        tableLayoutPanel1.ColumnCount = 2;
        tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60F));
        tableLayoutPanel1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
        tableLayoutPanel1.Controls.Add(textName, 0, 0);
        tableLayoutPanel1.Controls.Add(textCredit, 1, 0);
        tableLayoutPanel1.Controls.Add(comboCountry, 0, 1);
        tableLayoutPanel1.Controls.Add(numericUpDown1, 0, 2);
        tableLayoutPanel1.Dock = DockStyle.Fill;
        tableLayoutPanel1.Name = "tableLayoutPanel1";
        tableLayoutPanel1.RowCount = 3;
        tableLayoutPanel1.RowStyles.Add(new RowStyle(SizeType.Absolute, 60F));
        tableLayoutPanel1.RowStyles.Add(new RowStyle(SizeType.Absolute, 60F));
        tableLayoutPanel1.RowStyles.Add(new RowStyle());
        textName.DataBindings.Add(new Binding("Text", customers, "Name"));
        textName.Dock = DockStyle.Fill;
        textName.Name = "textName";
        toolTip1.SetToolTip(textName, "The name of the customer");
        textName.TextChanged += any_Changed;
        textCredit.DataBindings.Add(new Binding("Text", customers, "Credit", true, DataSourceUpdateMode.OnPropertyChanged, "", "#,##0.00"));
        textCredit.Font = new Font("Segoe UI", 13F, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
        textCredit.Name = "textCredit";
        textCredit.TextAlign = HorizontalAlignment.Right;
        tableLayoutPanel1.SetColumnSpan(comboCountry, 2);
        comboCountry.DataBindings.Add(new Binding("SelectedItem", customers, "Country", true));
        comboCountry.DropDownStyle = ComboBoxStyle.DropDownList;
        comboCountry.Items.AddRange(new object[] { "Italy", "United States", "France" });
        comboCountry.Name = "comboCountry";
        numericUpDown1.DecimalPlaces = 2;
        numericUpDown1.Maximum = 1000.5M;
        numericUpDown1.Name = "numericUpDown1";
        numericUpDown1.Value = 750.25M;
        tabOrders.Controls.Add(gridOrders);
        tabOrders.Controls.Add(listView1);
        tabOrders.Name = "tabOrders";
        tabOrders.Text = "Orders";
        gridOrders.AutoGenerateColumns = false;
        gridOrders.Columns.AddRange(new DataGridViewColumn[] { colDate, colTotal });
        gridOrders.DataSource = orders;
        gridOrders.Dock = DockStyle.Fill;
        gridOrders.Name = "gridOrders";
        colDate.DataPropertyName = "Date";
        colDate.HeaderText = "Date";
        colDate.Name = "colDate";
        colTotal.DataPropertyName = "Total";
        colTotal.DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "C2" };
        colTotal.HeaderText = "Total";
        colTotal.Name = "colTotal";
        colTotal.Width = 120;
        listView1.Columns.AddRange(new ColumnHeader[] { columnFile, columnSize });
        listView1.Dock = DockStyle.Right;
        ListViewItem listViewItem1 = new(new string[] { "readme.md", "12 KB" }) { ImageKey = "file" };
        listView1.Items.AddRange(new ListViewItem[] { listViewItem1 });
        listView1.Name = "listView1";
        listView1.Size = new Size(240, 300);
        listView1.View = View.Details;
        columnFile.Name = "columnFile";
        columnFile.Text = "File";
        columnFile.Width = 160;
        columnSize.Name = "columnSize";
        columnSize.Text = "Size";
        columnSize.TextAlign = HorizontalAlignment.Right;
        flowLayoutPanel1.Controls.Add(buttonSave);
        flowLayoutPanel1.Controls.Add(buttonCancel);
        flowLayoutPanel1.Dock = DockStyle.Bottom;
        flowLayoutPanel1.Name = "flowLayoutPanel1";
        flowLayoutPanel1.Size = new Size(800, 48);
        buttonSave.FlatAppearance.BorderSize = 3;
        flowLayoutPanel1.SetFlowBreak(buttonSave, true);
        buttonSave.Name = "buttonSave";
        buttonSave.Size = new Size(100, 32);
        buttonSave.TabIndex = 1;
        buttonSave.Text = "Save";
        toolTip1.SetToolTip(buttonSave, "Save <b>and</b> close");
        buttonSave.Click += buttonSave_Click;
        buttonCancel.DialogResult = DialogResult.Cancel;
        buttonCancel.Name = "buttonCancel";
        buttonCancel.Size = new Size(100, 32);
        buttonCancel.TabIndex = 2;
        buttonCancel.Text = "Cancel";
        buttonCancel.Click += buttonCancel_Click;
        pictureBox1.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        pictureBox1.Image = Images.Logo;
        pictureBox1.Location = new Point(740, 4);
        pictureBox1.Name = "pictureBox1";
        pictureBox1.Size = new Size(48, 40);
        labelTitle.AutoSize = true;
        labelTitle.Location = new Point(16, 12);
        labelTitle.Name = "labelTitle";
        labelTitle.Tag = "  indented ";
        labelTitle.Text = "{0} customers";
        menuStrip1.Items.AddRange(new ToolStripItem[] { menuFile });
        menuStrip1.Location = new Point(0, 0);
        menuStrip1.Name = "menuStrip1";
        menuStrip1.Size = new Size(800, 24);
        menuFile.Name = "menuFile";
        menuFile.Text = "&File";
        AcceptButton = buttonSave;
        CancelButton = buttonCancel;
        ClientSize = new Size(800, 576);
        Controls.Add(splitContainer1);
        Controls.Add(flowLayoutPanel1);
        Controls.Add(pictureBox1);
        Controls.Add(labelTitle);
        Controls.Add(menuStrip1);
        MainMenuStrip = menuStrip1;
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Customers";
        Load += MainForm_Load;
        ((System.ComponentModel.ISupportInitialize)customers).EndInit();
        ((System.ComponentModel.ISupportInitialize)orders).EndInit();
        contextMenu1.ResumeLayout(false);
        splitContainer1.Panel1.ResumeLayout(false);
        splitContainer1.Panel2.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)splitContainer1).EndInit();
        splitContainer1.ResumeLayout(false);
        tabControl1.ResumeLayout(false);
        tabGeneral.ResumeLayout(false);
        tableLayoutPanel1.ResumeLayout(false);
        tableLayoutPanel1.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)numericUpDown1).EndInit();
        tabOrders.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)gridOrders).EndInit();
        flowLayoutPanel1.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)pictureBox1).EndInit();
        menuStrip1.ResumeLayout(false);
        menuStrip1.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }
}

public class BaseForm : Form
{
    protected readonly Panel panelBody;
    private readonly Label labelInfo;
    protected readonly Button buttonOK;
    internal readonly Control buttonClose;
    protected readonly DataGridView gridBase;
    protected readonly DataGridViewTextBoxColumn colBase;

    public string Log = "";

    private void buttonOK_Click(object? sender, EventArgs e) => Log += "base;";

    public BaseForm()
    {
        panelBody = new Panel();
        gridBase = new DataGridView();
        colBase = new DataGridViewTextBoxColumn();
        labelInfo = new Label();
        buttonOK = new Button();
        buttonClose = new Button();
        panelBody.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridBase).BeginInit();
        SuspendLayout();
        panelBody.Controls.Add(gridBase);
        panelBody.Controls.Add(labelInfo);
        panelBody.Dock = DockStyle.Fill;
        panelBody.Name = "panelBody";
        panelBody.Size = new Size(500, 300);
        gridBase.Columns.AddRange(new DataGridViewColumn[] { colBase });
        gridBase.Dock = DockStyle.Bottom;
        gridBase.Name = "gridBase";
        gridBase.Size = new Size(500, 120);
        colBase.HeaderText = "Base";
        colBase.Name = "colBase";
        labelInfo.Dock = DockStyle.Top;
        labelInfo.Name = "labelInfo";
        labelInfo.Size = new Size(500, 24);
        labelInfo.Text = "Private in the base";
        buttonOK.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        buttonOK.Location = new Point(280, 260);
        buttonOK.Name = "buttonOK";
        buttonOK.Size = new Size(100, 32);
        buttonOK.Text = "OK";
        buttonOK.Click += buttonOK_Click;
        buttonClose.Location = new Point(390, 260);
        buttonClose.Name = "buttonClose";
        buttonClose.Size = new Size(100, 32);
        buttonClose.Text = "Close";
        ClientSize = new Size(500, 300);
        Controls.Add(panelBody);
        Controls.Add(buttonOK);
        Controls.Add(buttonClose);
        Name = "BaseForm";
        Text = "Base";
        panelBody.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)gridBase).EndInit();
        ResumeLayout(false);
    }
}

public class DerivedForm : BaseForm
{
    private readonly System.ComponentModel.IContainer components;
    private readonly ToolTip toolTip1;
    private readonly TextBox textNotes;
    private readonly Panel panelButtons;
    private readonly DataGridViewTextBoxColumn colDerived;

    private void derived_Click(object? sender, EventArgs e) => Log += "derived;";

    public DerivedForm()
    {
        components = new System.ComponentModel.Container();
        toolTip1 = new ToolTip(components);
        colDerived = new DataGridViewTextBoxColumn();
        textNotes = new TextBox();
        panelButtons = new Panel();
        panelBody.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridBase).BeginInit();
        panelButtons.SuspendLayout();
        SuspendLayout();
        panelBody.BackColor = Color.White;
        panelBody.Controls.Add(textNotes);
        panelBody.Controls.SetChildIndex(textNotes, 0);
        gridBase.Columns.AddRange(new DataGridViewColumn[] { colDerived });
        colBase.HeaderText = "Changed";
        colDerived.HeaderText = "Derived";
        colDerived.Name = "colDerived";
        textNotes.Dock = DockStyle.Fill;
        textNotes.Name = "textNotes";
        buttonOK.Text = "Save";
        toolTip1.SetToolTip(buttonOK, "Save the notes");
        buttonOK.Click += derived_Click;
        panelButtons.Controls.Add(buttonClose);
        panelButtons.Dock = DockStyle.Bottom;
        panelButtons.Name = "panelButtons";
        panelButtons.Size = new Size(500, 48);
        buttonClose.Location = new Point(8, 8);
        AcceptButton = buttonOK;
        Controls.Add(panelButtons);
        Name = "DerivedForm";
        Text = "Derived";
        panelBody.ResumeLayout(false);
        panelBody.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)gridBase).EndInit();
        panelButtons.ResumeLayout(false);
        ResumeLayout(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>DerivedForm over the base form designed in XAML.</summary>
public class CodeFromXaml : Design.BaseForm
{
    private readonly System.ComponentModel.IContainer components;
    private readonly ToolTip toolTip1;
    private readonly TextBox textNotes;
    private readonly Panel panelButtons;
    private readonly DataGridViewTextBoxColumn colDerived;

    private void derived_Click(object? sender, EventArgs e) => Log += "derived;";

    public CodeFromXaml()
    {
        components = new System.ComponentModel.Container();
        toolTip1 = new ToolTip(components);
        colDerived = new DataGridViewTextBoxColumn();
        textNotes = new TextBox();
        panelButtons = new Panel();
        panelBody.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)gridBase).BeginInit();
        panelButtons.SuspendLayout();
        SuspendLayout();
        panelBody.BackColor = Color.White;
        panelBody.Controls.Add(textNotes);
        panelBody.Controls.SetChildIndex(textNotes, 0);
        gridBase.Columns.AddRange(new DataGridViewColumn[] { colDerived });
        colBase.HeaderText = "Changed";
        colDerived.HeaderText = "Derived";
        colDerived.Name = "colDerived";
        textNotes.Dock = DockStyle.Fill;
        textNotes.Name = "textNotes";
        buttonOK.Text = "Save";
        toolTip1.SetToolTip(buttonOK, "Save the notes");
        buttonOK.Click += derived_Click;
        panelButtons.Controls.Add(buttonClose);
        panelButtons.Dock = DockStyle.Bottom;
        panelButtons.Name = "panelButtons";
        panelButtons.Size = new Size(500, 48);
        buttonClose.Location = new Point(8, 8);
        AcceptButton = buttonOK;
        Controls.Add(panelButtons);
        Name = "DerivedForm";
        Text = "Derived";
        panelBody.ResumeLayout(false);
        panelBody.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)gridBase).EndInit();
        panelButtons.ResumeLayout(false);
        ResumeLayout(false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }
}
