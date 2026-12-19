// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class CompanyDetailView
	{
		private Panel panelHeader;
		private Avatar avatar;
		private Label labelName, labelSubtitle, labelOwner, labelTags, labelDot3;
		private LinkLabel linkWebsite;
		private FlowLayoutPanel flowSubtitle;
		private ToolStrip toolStrip;
		private TableLayoutPanel tableKpis;
		private KpiPanel kpiOpenPipeline, kpiWonThisYear, kpiContacts, kpiLastActivity;
		private TabControl tabControl;
		private TabPage tabOverview, tabContacts, tabDeals, tabActivity, tabTasks;
		private TextBox textBoxIndustry, textBoxSize, textBoxRevenue, textBoxWebsite, textBoxPhone, textBoxOwner, textBoxAddress, textBoxCity, textBoxCountry, textBoxTagList, textBoxCreated, textBoxUpdated;
		private DataGridView gridContacts, gridDeals, gridTasks;
		private DataGridViewChipColumn colContactStage, colDealStage, colTaskStatus;
		private EmptyState emptyContacts, emptyDeals, emptyActivity, emptyTasks;
		private Timeline timelineActivity;
		private ToolStripLabel labelActivityCount;

		private void InitializeComponent()
		{
			SuspendLayout();

			// panelHeader: back link, logo, name, "Industry · City, Country · website · Owner · tags".
			LinkLabel linkBack = Ui.Link("linkBack", "‹ Back to companies", linkBack_LinkClicked);
			linkBack.Location = new Point(16, 10);
			this.avatar = new Avatar { Name = "avatar", AvatarSize = 52, Shape = AvatarShape.Rounded, Bounds = new Rectangle(16, 34, 52, 52) };
			this.labelName = Ui.Label("labelName", "Name", "record-title");
			this.labelName.AutoSize = false;
			this.labelName.AutoEllipsis = true;
			this.labelName.Bounds = new Rectangle(80, 32, 860, 32);
			this.labelName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
			this.labelSubtitle = Subtitle("labelSubtitle", "Industry · City, Country");
			this.linkWebsite = Ui.Link("linkWebsite", "www.example.com", linkWebsite_LinkClicked);
			this.linkWebsite.Margin = new Padding(0, 3, 4, 0);
			this.labelOwner = Subtitle("labelOwner", "Owner");
			this.labelDot3 = Subtitle("labelDot3", "·");
			this.labelTags = Subtitle("labelTags", "Tags");
			this.flowSubtitle = new FlowLayoutPanel { Name = "flowSubtitle", Bounds = new Rectangle(80, 66, 860, 26), WrapContents = false, BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
			this.flowSubtitle.Controls.AddRange(new Control[] { this.labelSubtitle, Subtitle("labelDot1", "·"), this.linkWebsite, Subtitle("labelDot2", "·"), this.labelOwner, this.labelDot3, this.labelTags });
			// the width it has in the card of a 1000 px page: the anchored controls keep their place when it is docked.
			this.panelHeader = new Panel { Name = "panelHeader", Dock = DockStyle.Top, Bounds = new Rectangle(0, 0, 960, 100), BackColor = Color.Transparent };
			this.panelHeader.Controls.AddRange(new Control[] { linkBack, this.avatar, this.labelName, this.flowSubtitle });

			this.toolStrip = Ui.ToolBar("toolStrip",
				Ui.ToolButton("buttonLogActivity", "Log activity...", "journal-plus", buttonLogActivity_Click),
				Ui.ToolButton("buttonNewContact", "New contact...", "person", buttonNewContact_Click),
				Ui.ToolButton("buttonNewDeal", "New deal...", "briefcase", buttonNewDeal_Click),
				Ui.ToolButton("buttonAddTask", "Add task...", "check2-square", buttonAddTask_Click),
				Ui.Separator(),
				Ui.ToolButton("buttonEdit", "Edit...", "pencil", buttonEdit_Click),
				Ui.ToolButton("buttonDelete", "Delete", "trash", buttonDelete_Click));

			// tableKpis: open pipeline, won this year, contacts and the last activity.
			this.kpiOpenPipeline = Kpi("kpiOpenPipeline", "Open pipeline", "funnel", KpiTone.Primary);
			this.kpiWonThisYear = Kpi("kpiWonThisYear", "Won this year", "trophy", KpiTone.Success);
			this.kpiContacts = Kpi("kpiContacts", "Contacts", "people", KpiTone.Neutral);
			this.kpiLastActivity = Kpi("kpiLastActivity", "Last activity", "clock-history", KpiTone.Neutral);
			this.tableKpis = new TableLayoutPanel { Name = "tableKpis", Dock = DockStyle.Top, Height = 158, ColumnCount = 4, RowCount = 1, Padding = new Padding(10, 4, 10, 8), BackColor = Color.Transparent };
			for (int i = 0; i < 4; i++)
				this.tableKpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
			this.tableKpis.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
			this.tableKpis.Controls.Add(this.kpiOpenPipeline, 0, 0);
			this.tableKpis.Controls.Add(this.kpiWonThisYear, 1, 0);
			this.tableKpis.Controls.Add(this.kpiContacts, 2, 0);
			this.tableKpis.Controls.Add(this.kpiLastActivity, 3, 0);

			// Overview: the fields of the company, read-only.
			this.textBoxIndustry = Ui.Field("textBoxIndustry");
			this.textBoxSize = Ui.Field("textBoxSize");
			this.textBoxRevenue = Ui.Field("textBoxRevenue");
			this.textBoxWebsite = Ui.Field("textBoxWebsite");
			this.textBoxPhone = Ui.Field("textBoxPhone");
			this.textBoxOwner = Ui.Field("textBoxOwner");
			this.textBoxAddress = Ui.Field("textBoxAddress");
			this.textBoxCity = Ui.Field("textBoxCity");
			this.textBoxCountry = Ui.Field("textBoxCountry");
			this.textBoxTagList = Ui.Field("textBoxTagList");
			this.textBoxCreated = Ui.Field("textBoxCreated");
			this.textBoxUpdated = Ui.Field("textBoxUpdated");
			TableLayoutPanel tableOverview = Ui.FieldGrid("tableOverview", 2,
				("Industry", this.textBoxIndustry), ("Address", this.textBoxAddress),
				("Size", this.textBoxSize), ("City", this.textBoxCity),
				("Annual revenue", this.textBoxRevenue), ("Country", this.textBoxCountry),
				("Website", this.textBoxWebsite), ("Tags", this.textBoxTagList),
				("Phone", this.textBoxPhone), ("Created", this.textBoxCreated),
				("Owner", this.textBoxOwner), ("Last updated", this.textBoxUpdated));
			this.tabOverview = new TabPage("Overview") { Name = "tabOverview", AutoScroll = true };
			this.tabOverview.Controls.Add(tableOverview);

			// Contacts.
			this.colContactStage = Ui.Column(new DataGridViewChipColumn(), "colContactStage", "Stage", "Stage", 100);
			this.gridContacts = Ui.Grid("gridContacts",
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "FullName" }, "colContactName", "Name", "FullName", 160, fill: true),
				Ui.Column("colContactTitle", "Job title", "Title", 160),
				Ui.Column("colContactEmail", "Email", "Email", 210),
				Ui.Column("colContactPhone", "Phone", "Phone", 130),
				this.colContactStage,
				Ui.Column("colContactLast", "Last contacted", "LastContacted", 120));
			this.gridContacts.CellDoubleClick += gridContacts_CellDoubleClick;
			this.emptyContacts = Ui.Empty("emptyContacts", "people", "No contacts yet.");
			this.tabContacts = ContactDetailView.Tab("tabContacts", "Contacts", this.emptyContacts, this.gridContacts,
				Ui.ToolBar("contactsStrip", Ui.ToolButton("buttonNewContactTab", "New contact...", "person", buttonNewContact_Click)));

			// Deals.
			this.colDealStage = Ui.Column(new DataGridViewChipColumn(), "colDealStage", "Stage", "Stage", 110);
			this.gridDeals = Ui.Grid("gridDeals",
				Ui.Column("colDealTitle", "Deal", "Title", 200, fill: true),
				this.colDealStage,
				Ui.Column("colDealAmount", "Amount", "Amount", 100, "C0", right: true),
				Ui.Column("colDealClose", "Close date", "CloseDate", 110, "MMM d, yyyy"),
				Ui.Column("colDealProbability", "Probability", "Probability", 90, "0'%'", right: true),
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "OwnerName" }, "colDealOwner", "Owner", "OwnerName", 140));
			this.gridDeals.CellDoubleClick += gridDeals_CellDoubleClick;
			this.emptyDeals = Ui.Empty("emptyDeals", "briefcase", "No deals yet.");
			this.tabDeals = ContactDetailView.Tab("tabDeals", "Deals", this.emptyDeals, this.gridDeals,
				Ui.ToolBar("dealsStrip", Ui.ToolButton("buttonNewDealTab", "New deal...", "briefcase", buttonNewDeal_Click)));

			// Activity.
			this.timelineActivity = new Timeline { Name = "timelineActivity", HasMoreItems = false, Dock = DockStyle.Fill, TimeFormat = "MMM d, yyyy  HH:mm", Font = Rc.Body };
			this.emptyActivity = Ui.Empty("emptyActivity", "calendar-event", "No activities yet.");
			this.labelActivityCount = Ui.ToolLabel("labelActivityCount", "No activities yet");
			this.tabActivity = ContactDetailView.Tab("tabActivity", "Activity", this.emptyActivity, this.timelineActivity,
				Ui.ToolBar("activityStrip", Ui.ToolButton("buttonLogActivityTab", "Log activity...", "journal-plus", buttonLogActivity_Click), this.labelActivityCount));

			// Tasks.
			this.colTaskStatus = Ui.Column(new DataGridViewChipColumn(), "colTaskStatus", "Status", "Status", 100);
			this.gridTasks = Ui.Grid("gridTasks",
				Ui.Column("colTaskTitle", "Task", "Title", 200, fill: true),
				Ui.Column("colTaskDue", "Due", "DueDate", 120, "MMM d, yyyy"),
				Ui.Column("colTaskPriority", "Priority", "Priority", 80),
				this.colTaskStatus,
				Ui.Column(new DataGridViewAvatarColumn { TextMember = "AssigneeName" }, "colTaskAssignee", "Assignee", "AssigneeName", 150));
			this.gridTasks.CellDoubleClick += gridTasks_CellDoubleClick;
			this.emptyTasks = Ui.Empty("emptyTasks", "check2-square", "No tasks.");
			this.tabTasks = ContactDetailView.Tab("tabTasks", "Tasks", this.emptyTasks, this.gridTasks,
				Ui.ToolBar("tasksStrip", Ui.ToolButton("buttonAddTaskTab", "Add task...", "check2-square", buttonAddTask_Click)));

			this.tabControl = new TabControl { Name = "tabControl", Dock = DockStyle.Fill };
			this.tabControl.TabPages.AddRange(new[] { this.tabOverview, this.tabContacts, this.tabDeals, this.tabActivity, this.tabTasks });
			this.tabControl.Look = "tabs";

			Name = "CompanyDetailView";
			Size = new Size(1000, 600);
			Ui.ListCard(this, this.tabControl, this.tableKpis, this.toolStrip, this.panelHeader);
			ResumeLayout(false);
		}

		private static Label Subtitle(string name, string text)
		{
			Label label = Ui.Label(name, text, "muted");
			label.Margin = new Padding(0, 3, 4, 0);
			return label;
		}

		private static KpiPanel Kpi(string name, string title, string icon, KpiTone tone) => new()
		{
			Name = name,
			Title = title,
			Icon = Glyphs.Uri(icon, 20, Rc.Primary),
			Tone = tone,
			Value = "-",
			Dock = DockStyle.Fill,
			Margin = new Padding(6),
			Font = Rc.Body,
		};
	}
}
