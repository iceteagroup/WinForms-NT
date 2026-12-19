// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class CompaniesView
	{
		private ToolStrip toolStrip;
		private ToolStripButton buttonNew, buttonEdit, buttonDelete, buttonFilter, buttonExport;
		private ToolStripDropDownButton dropDownColumns;
		private ToolStripLabel labelCount;
		private Panel filterStrip;
		private SearchBox textSearch;
		private ChipGroup segmentedQuick;
		private Label labelAdvanced;
		private RcButton buttonClearFilter;
		private DataGridView grid;
		private DataGridViewAvatarColumn colName;
		private DataGridViewTextBoxColumn colOpenValue, colWonRevenue;
		private EmptyState emptyState;
		private ContextMenuStrip contextMenu;
		private Panel panelPaging;
		private Label labelPage;
		private RcButton buttonPrevious, buttonNext;

		private void InitializeComponent()
		{
			SuspendLayout();

			this.buttonNew = Ui.ToolButton("buttonNew", "New company...", "plus", buttonNew_Click);
			this.buttonEdit = Ui.ToolButton("buttonEdit", "Edit...", "pencil", menuEdit_Click);
			this.buttonDelete = Ui.ToolButton("buttonDelete", "Delete", "trash", menuDelete_Click);
			this.buttonFilter = Ui.ToggleButton("buttonFilter", "Filter...", "funnel", buttonFilter_Click);
			this.buttonFilter.ToolTipText = "Advanced filter";
			this.dropDownColumns = Ui.DropDownButton("dropDownColumns", "Columns", "layout-three-columns");
			this.dropDownColumns.DropDownItems.Add(new ToolStripMenuItem("-"));
			this.dropDownColumns.DropDownOpening += dropDownColumns_DropDownOpening;
			this.buttonExport = Ui.ToolButton("buttonExport", "Export CSV...", "download", buttonExport_Click);
			this.buttonExport.ToolTipText = "Exports every matching company, not only this page";
			this.labelCount = Ui.ToolLabel("labelCount", "0 companies");
			this.toolStrip = Ui.ToolBar("toolStrip", this.buttonNew, this.buttonEdit, this.buttonDelete, Ui.Separator(),
				this.buttonFilter, this.dropDownColumns, this.buttonExport, this.labelCount);

			this.textSearch = new SearchBox { Name = "textSearch", Dock = DockStyle.Left, Width = 300, PlaceholderText = "Name, industry, place, owner or tag" };
			this.textSearch.TextChanged += textSearch_TextChanged;
			this.segmentedQuick = new ChipGroup { Name = "segmentedQuick", Dock = DockStyle.Left, Width = 580, Padding = new Padding(12, 0, 0, 0), ShowCounts = true, Font = Rc.Body };
			foreach (string text in new[] { "All", "My companies", "With open deals", "Customers" })
				this.segmentedQuick.Items.Add(new Segment { Text = text });
			this.segmentedQuick.SelectedIndexChanged += segmentedQuick_SelectedIndexChanged;
			this.labelAdvanced = Ui.Label("labelAdvanced", "", "muted", DockStyle.Fill);
			this.labelAdvanced.AutoEllipsis = true;
			this.labelAdvanced.Padding = new Padding(12, 0, 0, 0);
			this.buttonClearFilter = Ui.Button("buttonClearFilter", "Clear filters", "x-circle", "secondary", buttonClearFilter_Click);
			this.buttonClearFilter.Dock = DockStyle.Right;
			this.buttonClearFilter.Visible = false;
			this.filterStrip = Ui.FilterBar("filterStrip", this.labelAdvanced, this.buttonClearFilter, this.segmentedQuick, this.textSearch);

			this.colName = Ui.Column(new DataGridViewAvatarColumn { Shape = AvatarShape.Rounded, TextMember = "Name", SubTextMember = "Industry" }, "colName", "Company", "Name", 160, fill: true);
			this.colOpenValue = Ui.Column("colOpenValue", "Open deals", "OpenValue", 104, "C0", right: true);
			this.colWonRevenue = Ui.Column("colWonRevenue", "Won revenue", "WonRevenue", 112, "C0", right: true);
			DataGridViewTextBoxColumn colTags = Ui.Column("colTags", "All tags", "Tags", 150);
			colTags.Visible = false;
			this.grid = Ui.Grid("grid",
				this.colName,
				Ui.Column("colIndustry", "Industry", "Industry", 100),
				Ui.Column("colCountry", "Country", "Country", 110),
				Ui.Column("colCity", "City", "City", 100),
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "OwnerName" }, "colOwner", "Owner", "OwnerName", 150),
				Ui.Column("colContacts", "Contacts", "Contacts", 84, right: true),
				this.colOpenValue,
				this.colWonRevenue,
				Ui.Column(new DataGridViewSparklineColumn(), "colWonTrend", "Won, 12 months", "WonTrend", 124),
				Ui.Column(new DataGridViewChipColumn(), "colTag", "Tag", "FirstTag", 110),
				colTags);
			this.grid.CellDoubleClick += grid_CellDoubleClick;
			this.grid.CellFormatting += grid_CellFormatting;
			this.grid.CellMouseDown += grid_CellMouseDown;
			this.grid.KeyDown += grid_KeyDown;
			this.grid.SelectionChanged += grid_SelectionChanged;

			this.contextMenu = Ui.Menu("contextMenu",
				Ui.MenuItem("menuOpen", "&Open", menuOpen_Click, null, bold: true),
				new ToolStripSeparator(),
				Ui.MenuItem("menuEdit", "E&dit...", menuEdit_Click, "pencil"),
				Ui.MenuItem("menuDelete", "De&lete", menuDelete_Click, "trash"));
			this.contextMenu.Opening += contextMenu_Opening;
			this.grid.ContextMenuStrip = this.contextMenu;

			this.emptyState = Ui.Empty("emptyState", "building", "No companies match the search and the filters.");
			this.emptyState.ActionText = "Clear the filters";
			this.emptyState.Kind = EmptyStateKind.NoResults;
			this.emptyState.Compact = false;
			this.emptyState.ActionClick += emptyState_ActionClick;

			// panelPaging: "1–50 of 120    Page 1 of 3" and the previous and next buttons.
			this.labelPage = Ui.Label("labelPage", "0 of 0", "muted", DockStyle.Fill);
			this.buttonPrevious = Ui.Button("buttonPrevious", "‹ Previous", null, "secondary", buttonPrevious_Click);
			this.buttonPrevious.Dock = DockStyle.Right;
			this.buttonPrevious.Height = 30;
			this.buttonNext = Ui.Button("buttonNext", "Next ›", null, "secondary", buttonNext_Click);
			this.buttonNext.Dock = DockStyle.Right;
			this.buttonNext.Height = 30;
			this.panelPaging = new Panel { Name = "panelPaging", Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(12, 6, 12, 6), BackColor = Color.Transparent };
			this.panelPaging.Controls.Add(this.labelPage);
			this.panelPaging.Controls.Add(this.buttonPrevious);
			this.panelPaging.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8, BackColor = Color.Transparent });
			this.panelPaging.Controls.Add(this.buttonNext);

			Name = "CompaniesView";
			Size = new Size(1000, 640);
			Ui.ListCard(this, this.emptyState, this.grid, this.panelPaging, this.filterStrip, this.toolStrip);
			ResumeLayout(false);
		}
	}
}
