// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class TasksView
	{
		private ToolStrip toolStrip;
		private ToolStripButton buttonNew, buttonMine, buttonEveryone, buttonEdit, buttonComplete, buttonDelete;
		private ToolStripLabel labelCount;
		private ListView listView;
		private EmptyState emptyState;
		private ContextMenuStrip contextMenu;
		private ToolStripMenuItem menuToggle, menuOpenRelated;

		private void InitializeComponent()
		{
			SuspendLayout();

			this.buttonNew = Ui.ToolButton("buttonNew", "New task...", "plus", buttonNew_Click);
			this.buttonMine = Ui.ToggleButton("buttonMine", "My tasks", null, buttonScope_Click);
			this.buttonMine.Checked = true;
			this.buttonEveryone = Ui.ToggleButton("buttonEveryone", "Everyone", null, buttonScope_Click);
			this.buttonEdit = Ui.ToolButton("buttonEdit", "Edit...", "pencil", menuEdit_Click);
			this.buttonComplete = Ui.ToolButton("buttonComplete", "Mark done", "check-lg", menuToggle_Click);
			this.buttonDelete = Ui.ToolButton("buttonDelete", "Delete", "trash", menuDelete_Click);
			this.labelCount = Ui.ToolLabel("labelCount", "0 open");
			this.toolStrip = Ui.ToolBar("toolStrip", this.buttonNew, Ui.Separator(), this.buttonMine, this.buttonEveryone, Ui.Separator(),
				this.buttonEdit, this.buttonComplete, this.buttonDelete, this.labelCount);

			this.contextMenu = Ui.Menu("contextMenu",
				Ui.MenuItem("menuEdit", "&Edit...", menuEdit_Click, "pencil", bold: true),
				this.menuOpenRelated = Ui.MenuItem("menuOpenRelated", "&Open related record", menuOpenRelated_Click),
				this.menuToggle = Ui.MenuItem("menuToggle", "&Mark done", menuToggle_Click, "check-lg"),
				new ToolStripSeparator(),
				Ui.MenuItem("menuDelete", "&Delete", menuDelete_Click, "trash"));
			this.contextMenu.Opening += contextMenu_Opening;

			this.listView = new ListView
			{
				Name = "listView",
				Dock = DockStyle.Fill,
				View = View.Details,
				CheckBoxes = true,
				FullRowSelect = true,
				MultiSelect = false,
				ShowGroups = true,
				ShowItemToolTips = true,
				BorderStyle = BorderStyle.None,
				HeaderStyle = ColumnHeaderStyle.Nonclickable,
				Font = Rc.Body,
				ContextMenuStrip = this.contextMenu,
			};
			// rows of 28 px as in the browser: the height of the (empty) small images.
			this.listView.SmallImageList = new ImageList { ImageSize = new Size(1, 28) };
			this.listView.Columns.Add("Task", 360);
			this.listView.Columns.Add("Priority", 80);
			this.listView.Columns.Add("Due", 130);
			this.listView.Columns.Add("Assignee", 150);
			this.listView.Columns.Add("Related to", 320);
			this.listView.ItemChecked += listView_ItemChecked;
			this.listView.ItemActivate += listView_ItemActivate;
			this.listView.SelectedIndexChanged += listView_SelectedIndexChanged;

			this.emptyState = Ui.Empty("emptyState", "check2-square", "No tasks.", "New tasks appear here, grouped by due date.");
			this.emptyState.Compact = false;

			Panel panelList = new() { Name = "panelList", Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 0), BackColor = Color.Transparent };
			panelList.Controls.Add(this.emptyState);
			panelList.Controls.Add(this.listView);

			Name = "TasksView";
			Size = new Size(1000, 600);
			Ui.ListCard(this, panelList, this.toolStrip);
			ResumeLayout(false);
		}
	}
}
