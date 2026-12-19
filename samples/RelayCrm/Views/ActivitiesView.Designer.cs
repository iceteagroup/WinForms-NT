// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class ActivitiesView
	{
		private ToolStrip toolStrip;
		private ToolStripButton buttonLog, buttonCalendar, buttonList, buttonExport;
		private ToolStripLabel labelCount;
		private ComboBox comboType, comboUser;
		private SplitContainer splitCalendar;
		private SchedulerView schedulerView;
		private Label labelDay;
		private RcButton buttonLogOnDay;
		private Timeline timelineDay;
		private EmptyState emptyDay;
		private Panel panelList;
		private DataGridView grid;
		private DataGridViewLinkColumn colRelated;
		private EmptyState emptyList;
		private ContextMenuStrip contextMenu;

		private void InitializeComponent()
		{
			SuspendLayout();

			this.comboType = new ComboBox { Name = "comboType", DropDownStyle = ComboBoxStyle.DropDownList, Font = Rc.Body };
			this.comboType.SelectedIndexChanged += filter_Changed;
			this.comboUser = new ComboBox { Name = "comboUser", DropDownStyle = ComboBoxStyle.DropDownList, Font = Rc.Body };
			this.comboUser.SelectedIndexChanged += filter_Changed;
			this.buttonLog = Ui.ToolButton("buttonLog", "Log activity...", "journal-plus", buttonLog_Click);
			this.buttonCalendar = Ui.ToggleButton("buttonCalendar", "Calendar", "calendar-event", buttonMode_Click);
			this.buttonCalendar.Checked = true;
			this.buttonList = Ui.ToggleButton("buttonList", "List", "layout-three-columns", buttonMode_Click);
			this.buttonExport = Ui.ToolButton("buttonExport", "Export CSV...", "download", buttonExport_Click);
			this.buttonExport.Visible = false;
			this.labelCount = Ui.ToolLabel("labelCount", "0 activities");
			this.toolStrip = Ui.ToolBar("toolStrip", this.buttonLog, Ui.Separator(), this.buttonCalendar, this.buttonList, Ui.Separator(),
				Ui.ToolLabel("labelType", "Type:"), Ui.Host(this.comboType, 120), Ui.ToolLabel("labelUser", "User:"), Ui.Host(this.comboUser, 160),
				Ui.Separator(), this.buttonExport, this.labelCount);

			this.contextMenu = Ui.Menu("contextMenu",
				Ui.MenuItem("menuOpen", "&Open related record", menuOpen_Click, null, bold: true),
				new ToolStripSeparator(),
				Ui.MenuItem("menuDelete", "&Delete", menuDelete_Click, "trash"));
			this.contextMenu.Opening += contextMenu_Opening;

			// splitCalendar: the month on the left, the selected day on the right.
			this.schedulerView = new SchedulerView { Name = "schedulerView", Dock = DockStyle.Fill, View = SchedulerViewMode.Month, StartHour = 7, EndHour = 19, Font = Rc.Body };
			this.schedulerView.AppointmentClick += schedulerView_AppointmentClick;
			this.schedulerView.AppointmentDoubleClick += schedulerView_AppointmentDoubleClick;
			this.schedulerView.SlotDoubleClick += schedulerView_SlotDoubleClick;
			this.schedulerView.RangeChanged += schedulerView_RangeChanged;
			this.labelDay = Ui.Label("labelDay", "Today", "card-title", DockStyle.Top);
			this.labelDay.Height = 40;
			this.labelDay.Padding = new Padding(4, 0, 0, 0);
			this.buttonLogOnDay = Ui.Button("buttonLogOnDay", "Log activity on this day...", "journal-plus", "secondary", buttonLogOnDay_Click);
			this.buttonLogOnDay.Dock = DockStyle.Top;
			this.timelineDay = new Timeline { Name = "timelineDay", HasMoreItems = false, Dock = DockStyle.Fill, TimeFormat = "HH:mm", ContextMenuStrip = this.contextMenu, Font = Rc.Body };
			this.timelineDay.ItemClick += timelineDay_ItemClick;
			this.emptyDay = Ui.Empty("emptyDay", "calendar-event", "No activities on this day.", "Double-click a day of the calendar to log one.");
			this.splitCalendar = new SplitContainer { Name = "splitCalendar", Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2, BackColor = Color.Transparent };
			this.splitCalendar.Panel1.Padding = new Padding(8);
			this.splitCalendar.Panel1.Controls.Add(this.schedulerView);
			this.splitCalendar.Panel2.Padding = new Padding(8);
			this.splitCalendar.Panel2.Controls.Add(this.emptyDay);
			this.splitCalendar.Panel2.Controls.Add(this.timelineDay);
			this.splitCalendar.Panel2.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Color.Transparent });
			this.splitCalendar.Panel2.Controls.Add(this.buttonLogOnDay);
			this.splitCalendar.Panel2.Controls.Add(this.labelDay);

			// panelList: the activities as a list.
			this.colRelated = Ui.Column(new DataGridViewLinkColumn { LinkBehavior = LinkBehavior.HoverUnderline, TrackVisitedState = false }, "colRelated", "Related to", "RelatedText", 280);
			DataGridViewTextBoxColumn colSubject = Ui.Column("colSubject", "Subject", "Subject", 200, fill: true);
			colSubject.DefaultCellStyle.Font = Rc.BodyStrong;
			DataGridViewChipColumn colType = Ui.Column(new DataGridViewChipColumn(), "colType", "Type", "TypeName", 100);
			this.grid = Ui.Grid("grid",
				colType,
				colSubject,
				Ui.Column("colDetails", "Details", "Details", 120),
				this.colRelated,
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "UserName" }, "colUser", "User", "UserName", 150),
				Ui.Column("colDate", "Date", "Date", 150, "MMM d, yyyy  HH:mm"));
			this.grid.ContextMenuStrip = this.contextMenu;
			this.grid.CellClick += grid_CellContentClick;
			this.grid.CellDoubleClick += grid_CellDoubleClick;
			this.grid.CellMouseDown += grid_CellMouseDown;
			this.grid.KeyDown += grid_KeyDown;
			this.emptyList = Ui.Empty("emptyList", "calendar-event", "No activities match the filters.");
			this.emptyList.Kind = EmptyStateKind.NoResults;
			this.emptyList.Compact = false;
			this.panelList = new Panel { Name = "panelList", Dock = DockStyle.Fill, Visible = false, BackColor = Color.Transparent };
			this.panelList.Controls.Add(this.emptyList);
			this.panelList.Controls.Add(this.grid);

			Name = "ActivitiesView";
			Size = new Size(1000, 600);
			Ui.ListCard(this, this.panelList, this.splitCalendar, this.toolStrip);
			ResumeLayout(false);
		}

		private bool splitPlaced;

		protected override void OnLayout(LayoutEventArgs e)
		{
			base.OnLayout(e);
			// the day panel gets about 380 px once (FixedPanel keeps it), as the Wisej split (640 of 1000).
			if (!this.splitPlaced && this.splitCalendar != null && this.splitCalendar.Width > 700)
			{
				this.splitPlaced = true;
				this.splitCalendar.SplitterDistance = this.splitCalendar.Width - 380;
			}
		}
	}
}
