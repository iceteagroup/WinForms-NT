// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#pragma warning disable CS0169, CS0649, CS8618, IDE0051, IDE0052, IDE0044 // The fields are assigned by XamlLoader.

namespace System.Windows.Forms.Tests.Xaml.Design;

// The forms of Forms.Code.cs designed in XAML: MainForm.Designer.xaml, BaseForm.Designer.xaml, ...

public class MainForm : Form
{
    private readonly System.ComponentModel.IContainer components;
    private ToolTip toolTip1;
    private Timer timer1;
    private BindingSource customers;
    private BindingSource orders;
    private ContextMenuStrip contextMenu1;
    private ToolStripMenuItem menuCopy;
    private ToolStripMenuItem menuMore;
    private ToolStripMenuItem menuPaste;
    private MenuStrip menuStrip1;
    private ToolStripMenuItem menuFile;
    private SplitContainer splitContainer1;
    private TreeView treeView1;
    private TabControl tabControl1;
    private TabPage tabGeneral;
    private TabPage tabOrders;
    private TableLayoutPanel tableLayoutPanel1;
    private TextBox textName;
    private TextBox textCredit;
    private ComboBox comboCountry;
    private NumericUpDown numericUpDown1;
    private DataGridView gridOrders;
    private DataGridViewTextBoxColumn colDate;
    private DataGridViewTextBoxColumn colTotal;
    private ListView listView1;
    private ColumnHeader columnFile;
    private ColumnHeader columnSize;
    private FlowLayoutPanel flowLayoutPanel1;
    private Button buttonSave;
    protected Button buttonCancel;
    private PictureBox pictureBox1;
    private Label labelTitle;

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
        components = XamlLoader.Load(this, typeof(MainForm));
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
    private readonly System.ComponentModel.IContainer components;
    protected Panel panelBody;
    private Label labelInfo;
    protected Button buttonOK;
    internal Control buttonClose;
    protected DataGridView gridBase;
    protected DataGridViewTextBoxColumn colBase;

    public string Log = "";

    private void buttonOK_Click(object? sender, EventArgs e) => Log += "base;";

    public BaseForm()
    {
        components = XamlLoader.Load(this, typeof(BaseForm));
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

public class XamlFromCode : Code.BaseForm
{
    private readonly System.ComponentModel.IContainer components;
    private ToolTip toolTip1;
    private TextBox textNotes;
    private Panel panelButtons;
    private DataGridViewTextBoxColumn colDerived;

    private void derived_Click(object? sender, EventArgs e) => Log += "derived;";

    public XamlFromCode()
    {
        components = XamlLoader.Load(this, typeof(XamlFromCode));
    }

    public void ClickOK() => buttonOK.PerformClick();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }
}

public class XamlFromXaml : BaseForm
{
    private readonly System.ComponentModel.IContainer components;
    private ToolTip toolTip1;
    private TextBox textNotes;
    private Panel panelButtons;
    private DataGridViewTextBoxColumn colDerived;

    private void derived_Click(object? sender, EventArgs e) => Log += "derived;";

    public XamlFromXaml()
    {
        components = XamlLoader.Load(this, typeof(XamlFromXaml));
    }

    public void ClickOK() => buttonOK.PerformClick();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }
}
