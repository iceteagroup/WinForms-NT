// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class ContactsView
	{
		private ToolStrip toolStrip;
		private ToolStripButton buttonNew, buttonEdit, buttonDelete, buttonLogCall, buttonLogEmail, buttonFilter, buttonExport;
		private ToolStripDropDownButton dropDownColumns;
		private ToolStripLabel labelCount;
		private Panel panelFilters;
		private SearchBox textSearch;
		private ChipGroup segmentedQuick;
		private Label labelAdvanced;
		private RcButton buttonClearFilter;
		private DataGridView dataGridView;
		private DataGridViewAvatarColumn colName;
		private DataGridViewChipColumn colStage;
		private DataGridViewTextBoxColumn colLastContacted;
		private EmptyState emptyState;
		private ContextMenuStrip contextMenu;

		private void InitializeComponent()
		{
			SuspendLayout();

			this.buttonNew = Ui.ToolButton("buttonNew", "New contact...", "plus", buttonNew_Click);
			this.buttonEdit = Ui.ToolButton("buttonEdit", "Edit...", "pencil", menuEdit_Click);
			this.buttonDelete = Ui.ToolButton("buttonDelete", "Delete", "trash", menuDelete_Click);
			this.buttonLogCall = Ui.ToolButton("buttonLogCall", "Log call...", "telephone", menuLogCall_Click);
			this.buttonLogEmail = Ui.ToolButton("buttonLogEmail", "Log email...", "envelope", menuLogEmail_Click);
			this.buttonFilter = Ui.ToggleButton("buttonFilter", "Filter...", "funnel", buttonFilter_Click);
			this.buttonFilter.ToolTipText = "Advanced filter";
			this.dropDownColumns = Ui.DropDownButton("dropDownColumns", "Columns", "layout-three-columns");
			this.dropDownColumns.DropDownItems.Add(new ToolStripMenuItem("-"));
			this.dropDownColumns.DropDownOpening += dropDownColumns_DropDownOpening;
			this.buttonExport = Ui.ToolButton("buttonExport", "Export CSV", "download", buttonExport_Click);
			this.labelCount = Ui.ToolLabel("labelCount", "0 contacts");
			this.toolStrip = Ui.ToolBar("toolStrip", this.buttonNew, this.buttonEdit, this.buttonDelete, Ui.Separator(),
				this.buttonLogCall, this.buttonLogEmail, Ui.Separator(), this.buttonFilter, this.dropDownColumns, this.buttonExport, this.labelCount);

			this.textSearch = new SearchBox { Name = "textSearch", Dock = DockStyle.Left, Width = 300, PlaceholderText = "Name, title, company, email, phone or tag" };
			this.textSearch.TextChanged += textSearch_TextChanged;
			this.segmentedQuick = new ChipGroup { Name = "segmentedQuick", Dock = DockStyle.Left, Width = 580, Padding = new Padding(12, 0, 0, 0), ShowCounts = true, Font = Rc.Body };
			foreach (string text in new[] { "All", "Leads", "Prospects", "Customers", "My contacts" })
				this.segmentedQuick.Items.Add(new Segment { Text = text });
			this.segmentedQuick.SelectedIndexChanged += segmentedQuick_SelectedIndexChanged;
			this.labelAdvanced = Ui.Label("labelAdvanced", "", "muted", DockStyle.Fill);
			this.labelAdvanced.AutoEllipsis = true;
			this.labelAdvanced.Padding = new Padding(12, 0, 0, 0);
			this.buttonClearFilter = Ui.Button("buttonClearFilter", "Clear filters", "x-circle", "secondary", buttonClearFilter_Click);
			this.buttonClearFilter.Dock = DockStyle.Right;
			this.buttonClearFilter.Visible = false;
			this.panelFilters = Ui.FilterBar("panelFilters", this.labelAdvanced, this.buttonClearFilter, this.segmentedQuick, this.textSearch);

			this.colName = Ui.Column(new DataGridViewAvatarColumn { TextMember = "FullName" }, "colName", "Name", "FullName", 180, fill: true);
			this.colStage = Ui.Column(new DataGridViewChipColumn(), "colStage", "Stage", "Stage", 100);
			this.colLastContacted = Ui.Column("colLastContacted", "Last contacted", "LastContactedText", 110);
			this.dataGridView = Ui.Grid("dataGridView",
				this.colName,
				Ui.Column("colTitle", "Job title", "Title", 150),
				Ui.Column("colCompany", "Company", "Company", 170),
				Ui.Column("colEmail", "Email", "Email", 210),
				Ui.Column("colPhone", "Phone", "Phone", 120),
				this.colStage,
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "Owner" }, "colOwner", "Owner", "Owner", 150),
				this.colLastContacted);
			this.dataGridView.CellDoubleClick += dataGridView_CellDoubleClick;
			this.dataGridView.CellFormatting += dataGridView_CellFormatting;
			this.dataGridView.CellMouseDown += dataGridView_CellMouseDown;
			this.dataGridView.KeyDown += dataGridView_KeyDown;
			this.dataGridView.SelectionChanged += dataGridView_SelectionChanged;

			this.contextMenu = Ui.Menu("contextMenu",
				Ui.MenuItem("menuOpen", "&Open", menuOpen_Click, null, bold: true),
				new ToolStripSeparator(),
				Ui.MenuItem("menuLogCall", "Log &call...", menuLogCall_Click, "telephone"),
				Ui.MenuItem("menuLogEmail", "Log &email...", menuLogEmail_Click, "envelope"),
				new ToolStripSeparator(),
				Ui.MenuItem("menuEdit", "E&dit...", menuEdit_Click, "pencil"),
				Ui.MenuItem("menuDelete", "De&lete", menuDelete_Click, "trash"));
			this.contextMenu.Opening += contextMenu_Opening;
			this.dataGridView.ContextMenuStrip = this.contextMenu;

			this.emptyState = Ui.Empty("emptyState", "person", "No contacts match the search and the filters.");
			this.emptyState.ActionText = "Clear the filters";
			this.emptyState.Kind = EmptyStateKind.NoResults;
			this.emptyState.ActionClick += emptyState_ActionClick;
			this.emptyState.Compact = false;

			Name = "ContactsView";
			Size = new Size(1000, 640);
			Ui.ListCard(this, this.emptyState, this.dataGridView, this.panelFilters, this.toolStrip);
			ResumeLayout(false);
		}
	}
}
