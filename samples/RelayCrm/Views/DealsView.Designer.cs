// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class DealsView
	{
		private ToolStrip toolStrip;
		private ToolStripButton buttonNew, buttonBoard, buttonList, buttonRefresh;
		private ToolStripLabel labelSummary;
		private FlowLayoutPanel panelFilters;
		private ComboBox comboBoxOwner;
		private DateTimePicker dateTimePickerFrom, dateTimePickerTo;
		private TextBox textBoxMin, textBoxMax;
		private Panel panelCaption;
		private Label labelCaption;
		private KanbanBoard kanbanBoard;
		private Panel panelList;
		private DataGridView dataGridView;
		private DataGridViewChipColumn colStage;
		private EmptyState emptyState;
		private ContextMenuStrip contextMenu;
		private ToolStripMenuItem menuMoveTo;

		private void InitializeComponent()
		{
			SuspendLayout();

			this.buttonNew = Ui.ToolButton("buttonNew", "New deal...", "plus", buttonNew_Click);
			this.buttonBoard = Ui.ToggleButton("buttonBoard", "Board", "layout-three-columns", buttonMode_Click);
			this.buttonBoard.Checked = true;
			this.buttonList = Ui.ToggleButton("buttonList", "List", "briefcase", buttonMode_Click);
			this.buttonRefresh = Ui.ToolButton("buttonRefresh", "Refresh", "arrow-clockwise", buttonRefresh_Click);
			this.labelSummary = Ui.ToolLabel("labelSummary", "0 deals");
			this.toolStrip = Ui.ToolBar("toolStrip", this.buttonNew, Ui.Separator(), this.buttonBoard, this.buttonList, Ui.Separator(), this.buttonRefresh, this.labelSummary);

			// panelFilters: owner, close date range and amount range.
			this.comboBoxOwner = new ComboBox { Name = "comboBoxOwner", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Font = Rc.Body };
			this.comboBoxOwner.SelectedIndexChanged += filter_Changed;
			this.dateTimePickerFrom = DatePicker("dateTimePickerFrom");
			this.dateTimePickerTo = DatePicker("dateTimePickerTo");
			this.textBoxMin = Amount("textBoxMin");
			this.textBoxMax = Amount("textBoxMax");
			LinkLabel linkClear = Ui.Link("linkClear", "Clear filters", linkClear_LinkClicked);
			linkClear.Margin = new Padding(8, 10, 0, 0);
			this.panelFilters = new FlowLayoutPanel { Name = "panelFilters", Dock = DockStyle.Top, Height = 50, Padding = new Padding(12, 8, 12, 4), WrapContents = false, BackColor = Color.Transparent };
			this.panelFilters.Controls.AddRange(new Control[]
			{
				Caption("labelOwner", "&Owner:"), this.comboBoxOwner,
				Caption("labelFrom", "Close &from:"), this.dateTimePickerFrom,
				Caption("labelTo", "&to:"), this.dateTimePickerTo,
				Caption("labelMin", "Amount &min:"), this.textBoxMin,
				Caption("labelMax", "m&ax:"), this.textBoxMax,
				linkClear,
			});

			// panelCaption: the drill-down condition ("Open deals in Proposal (4 deals)") and "Show all deals".
			this.labelCaption = Ui.Label("labelCaption", "Caption", "strong", DockStyle.Fill);
			this.labelCaption.AutoEllipsis = true;
			LinkLabel linkCaptionClear = Ui.Link("linkCaptionClear", "Show all deals", linkClear_LinkClicked);
			linkCaptionClear.Dock = DockStyle.Right;
			linkCaptionClear.AutoSize = false;
			linkCaptionClear.Width = 110;
			linkCaptionClear.TextAlign = ContentAlignment.MiddleRight;
			this.panelCaption = new Panel { Name = "panelCaption", Dock = DockStyle.Top, Height = 34, Padding = new Padding(12, 0, 12, 0), Visible = false };
			this.panelCaption.Controls.Add(this.labelCaption);
			this.panelCaption.Controls.Add(linkCaptionClear);
			this.panelCaption.Paint += (s, e) => e.Graphics.Clear(Rc.PrimarySoft);

			this.contextMenu = Ui.Menu("contextMenu",
				Ui.MenuItem("menuOpen", "&Open...", menuOpen_Click, null, bold: true),
				Ui.MenuItem("menuEdit", "&Edit...", menuEdit_Click, "pencil"),
				this.menuMoveTo = Ui.MenuItem("menuMoveTo", "&Move to stage", null, "layout-three-columns"),
				new ToolStripSeparator(),
				Ui.MenuItem("menuDelete", "&Delete", menuDelete_Click, "trash"));
			this.menuMoveTo.DropDownItems.Add(new ToolStripMenuItem("-"));
			this.contextMenu.Opening += contextMenu_Opening;

			// kanbanBoard: one column per stage, the cards move between them.
			this.kanbanBoard = new KanbanBoard
			{
				Name = "kanbanBoard",
				Dock = DockStyle.Fill,
				AllowDrag = true,
				AllowReorder = true,
				AutoSizeColumns = true,
				ColumnWidth = 220,
				StatusMember = "Status",
				OrderMember = "BoardOrder",
				TitleMember = "Title",
				MetaMember = "Meta",
				TagMember = "CloseTag",
				TagToneMember = "CloseTone",
				AvatarMember = "OwnerName",
				ContextMenuStrip = this.contextMenu,
				Font = Rc.Body,
			};
			this.kanbanBoard.CardMoving += kanbanBoard_CardMoving;
			this.kanbanBoard.CardMoved += kanbanBoard_CardMoved;
			this.kanbanBoard.CardClick += kanbanBoard_CardClick;
			this.kanbanBoard.CardDoubleClick += kanbanBoard_CardDoubleClick;
			this.kanbanBoard.Resize += kanbanBoard_Resize;

			// panelList: the deals as a list.
			DataGridViewTextBoxColumn colTitle = Ui.Column("colTitle", "Deal", "Title", 200, fill: true);
			colTitle.DefaultCellStyle.Font = Rc.BodyStrong;
			this.colStage = Ui.Column(new DataGridViewChipColumn(), "colStage", "Stage", "StageName", 130);
			this.dataGridView = Ui.Grid("dataGridView",
				colTitle,
				Ui.Column("colCompany", "Company", "CompanyName", 170),
				Ui.Column("colAmount", "Amount", "Amount", 100, "C0", right: true),
				this.colStage,
				Ui.Column("colProbability", "Probability", "ProbabilityText", 90, right: true),
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "OwnerName" }, "colOwner", "Owner", "OwnerName", 150),
				Ui.Column("colClose", "Expected close", "ExpectedCloseDate", 120, "MMM d, yyyy"),
				Ui.Column(new DataGridViewChipColumn { ToneMember = "CloseTone" }, "colCloseTag", "Status", "CloseTag", 160));
			this.dataGridView.ContextMenuStrip = this.contextMenu;
			this.dataGridView.CellDoubleClick += dataGridView_CellDoubleClick;
			this.dataGridView.CellMouseDown += dataGridView_CellMouseDown;
			this.dataGridView.KeyDown += dataGridView_KeyDown;
			this.emptyState = Ui.Empty("emptyState", "briefcase", "No deals match the filters.");
			this.emptyState.ActionText = "Clear filters";
			this.emptyState.Kind = EmptyStateKind.NoResults;
			this.emptyState.Compact = false;
			this.emptyState.ActionClick += emptyState_ActionClick;
			this.panelList = new Panel { Name = "panelList", Dock = DockStyle.Fill, Visible = false, BackColor = Color.Transparent };
			this.panelList.Controls.Add(this.emptyState);
			this.panelList.Controls.Add(this.dataGridView);

			Name = "DealsView";
			Size = new Size(1000, 640);
			Ui.ListCard(this, this.panelList, this.kanbanBoard, this.panelCaption, this.panelFilters, this.toolStrip);
			ResumeLayout(false);
		}

		private static Label Caption(string name, string text)
		{
			Label label = Ui.Label(name, text, "muted");
			label.UseMnemonic = true;
			label.Margin = new Padding(10, 7, 4, 0);
			return label;
		}

		private DateTimePicker DatePicker(string name)
		{
			DateTimePicker picker = new() { Name = name, Format = DateTimePickerFormat.Short, ShowCheckBox = true, Checked = false, Width = 140, Font = Rc.Body, Margin = new Padding(0, 3, 4, 0) };
			picker.ValueChanged += filter_Changed;
			return picker;
		}

		private TextBox Amount(string name)
		{
			TextBox box = new() { Name = name, Width = 90, TextAlign = HorizontalAlignment.Right, Font = Rc.Body, Margin = new Padding(0, 4, 4, 0) };
			box.Leave += amount_Leave;
			box.KeyDown += amount_KeyDown;
			return box;
		}
	}
}
