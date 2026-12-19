// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class ContactDetailView
	{
		private Panel panelHeader;
		private Avatar avatar;
		private Label labelName, labelTitleAt, labelOwner;
		private LinkLabel linkCompany;
		private ChipLabel chipStage;
		private FlowLayoutPanel flowSubtitle;
		private ToolStrip toolStrip;
		private TabControl tabControl;
		private TabPage tabPageOverview, tabPageActivity, tabPageDeals, tabPageTasks;
		private TextBox textBoxEmail, textBoxPhone, textBoxCompany, textBoxJobTitle, textBoxStage, textBoxLeadSource, textBoxOwner, textBoxLastContacted, textBoxCreated, textBoxTags;
		private Timeline timelineActivity;
		private EmptyState emptyActivity, emptyDeals, emptyTasks;
		private ActionCardList listDeals;
		private DataGridView gridTasks;
		private DataGridViewChipColumn colTaskStatus;

		private void InitializeComponent()
		{
			SuspendLayout();

			// panelHeader: back link, avatar, name, "Title at Company · Stage · Owner".
			LinkLabel linkBack = Ui.Link("linkBack", "‹ Back to contacts", linkBack_LinkClicked);
			linkBack.Location = new Point(16, 10);
			this.avatar = new Avatar { Name = "avatar", AvatarSize = 52, Bounds = new Rectangle(16, 34, 52, 52) };
			this.labelName = Ui.Label("labelName", "Name", "record-title");
			this.labelName.AutoSize = false;
			this.labelName.AutoEllipsis = true;
			this.labelName.Bounds = new Rectangle(80, 32, 860, 32);
			this.labelName.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
			this.labelTitleAt = Subtitle("labelTitleAt", "Title at");
			this.linkCompany = Ui.Link("linkCompany", "Company", linkCompany_LinkClicked);
			this.linkCompany.Margin = new Padding(0, 3, 4, 0);
			this.chipStage = new ChipLabel { Name = "chipStage", ChipSize = ChipSize.Small, Size = new Size(84, 22), Text = "Lead", Margin = new Padding(0, 0, 6, 0) };
			this.labelOwner = Subtitle("labelOwner", "Owner");
			this.flowSubtitle = new FlowLayoutPanel { Name = "flowSubtitle", Bounds = new Rectangle(80, 66, 860, 26), WrapContents = false, BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
			this.flowSubtitle.Controls.AddRange(new Control[] { this.labelTitleAt, this.linkCompany, Subtitle("labelDot1", "·"), this.chipStage, Subtitle("labelDot2", "·"), this.labelOwner });
			// the width it has in the card of a 1000 px page: the anchored controls keep their place when it is docked.
			this.panelHeader = new Panel { Name = "panelHeader", Dock = DockStyle.Top, Bounds = new Rectangle(0, 0, 960, 100), BackColor = Color.Transparent };
			this.panelHeader.Controls.AddRange(new Control[] { linkBack, this.avatar, this.labelName, this.flowSubtitle });

			this.toolStrip = Ui.ToolBar("toolStrip",
				Ui.ToolButton("buttonLogActivity", "Log activity...", "journal-plus", buttonLogActivity_Click),
				Ui.ToolButton("buttonEdit", "Edit...", "pencil", buttonEdit_Click),
				Ui.ToolButton("buttonNewDeal", "New deal...", "briefcase", buttonNewDeal_Click),
				Ui.ToolButton("buttonAddTask", "Add task...", "check2-square", buttonAddTask_Click),
				Ui.Separator(),
				Ui.ToolButton("buttonDelete", "Delete", "trash", buttonDelete_Click));

			// Overview: the fields of the contact, read-only.
			this.textBoxEmail = Ui.Field("textBoxEmail");
			this.textBoxPhone = Ui.Field("textBoxPhone");
			this.textBoxCompany = Ui.Field("textBoxCompany");
			this.textBoxJobTitle = Ui.Field("textBoxJobTitle");
			this.textBoxStage = Ui.Field("textBoxStage");
			this.textBoxLeadSource = Ui.Field("textBoxLeadSource");
			this.textBoxOwner = Ui.Field("textBoxOwner");
			this.textBoxLastContacted = Ui.Field("textBoxLastContacted");
			this.textBoxCreated = Ui.Field("textBoxCreated");
			this.textBoxTags = Ui.Field("textBoxTags");
			TableLayoutPanel tableOverview = Ui.FieldGrid("tableOverview", 2,
				("Email", this.textBoxEmail), ("Lead source", this.textBoxLeadSource),
				("Phone", this.textBoxPhone), ("Owner", this.textBoxOwner),
				("Company", this.textBoxCompany), ("Last contacted", this.textBoxLastContacted),
				("Job title", this.textBoxJobTitle), ("Created", this.textBoxCreated),
				("Lifecycle stage", this.textBoxStage), ("Tags", this.textBoxTags));
			RcButton buttonEditOverview = Ui.Button("buttonEditOverview", "Edit details...", "pencil", "secondary", buttonEdit_Click);
			Panel panelEditOverview = new() { Name = "panelEditOverview", Dock = DockStyle.Top, Height = 56, Padding = new Padding(16, 8, 16, 12), BackColor = Color.Transparent };
			buttonEditOverview.Dock = DockStyle.Left;
			panelEditOverview.Controls.Add(buttonEditOverview);
			this.tabPageOverview = new TabPage("Overview") { Name = "tabPageOverview", AutoScroll = true };
			this.tabPageOverview.Controls.Add(panelEditOverview);
			this.tabPageOverview.Controls.Add(tableOverview);

			// Activity: the timeline.
			this.timelineActivity = new Timeline { Name = "timelineActivity", HasMoreItems = false, Dock = DockStyle.Fill, TimeFormat = "MMM d, yyyy  HH:mm", Font = Rc.Body };
			this.emptyActivity = Ui.Empty("emptyActivity", "calendar-event", "No activity yet. Log a call, an email, a meeting or a note.");
			this.tabPageActivity = Tab("tabPageActivity", "Activity", this.emptyActivity, this.timelineActivity,
				Ui.ToolBar("activityStrip", Ui.ToolButton("buttonLogActivityTab", "Log activity...", "journal-plus", buttonLogActivity_Click)));

			// Deals: one card per deal.
			this.listDeals = new ActionCardList { Name = "listDeals", Dock = DockStyle.Fill, ItemHeight = 80, ItemSpacing = 8, Font = Rc.Body };
			this.listDeals.ItemClick += listDeals_ItemClick;
			this.emptyDeals = Ui.Empty("emptyDeals", "briefcase", "No deals yet.");
			this.tabPageDeals = Tab("tabPageDeals", "Deals", this.emptyDeals, this.listDeals,
				Ui.ToolBar("dealsStrip", Ui.ToolButton("buttonNewDealTab", "New deal...", "briefcase", buttonNewDeal_Click)));

			// Tasks: a grid.
			this.colTaskStatus = Ui.Column(new DataGridViewChipColumn(), "colTaskStatus", "Status", "Status", 100);
			this.gridTasks = Ui.Grid("gridTasks",
				Ui.Column("colTaskTitle", "Task", "Title", 200, fill: true),
				Ui.Column("colTaskDue", "Due", "Due", 200),
				Ui.Column("colTaskPriority", "Priority", "Priority", 80),
				Ui.Column("colTaskAssignee", "Assignee", "Assignee", 150),
				this.colTaskStatus);
			this.gridTasks.CellDoubleClick += gridTasks_CellDoubleClick;
			this.emptyTasks = Ui.Empty("emptyTasks", "check2-square", "No tasks.");
			this.tabPageTasks = Tab("tabPageTasks", "Tasks", this.emptyTasks, this.gridTasks,
				Ui.ToolBar("tasksStrip", Ui.ToolButton("buttonAddTaskTab", "Add task...", "check2-square", buttonAddTask_Click)));

			this.tabControl = new TabControl { Name = "tabControl", Dock = DockStyle.Fill };
			this.tabControl.TabPages.AddRange(new[] { this.tabPageOverview, this.tabPageActivity, this.tabPageDeals, this.tabPageTasks });
			this.tabControl.Look = "tabs";

			Name = "ContactDetailView";
			Size = new Size(1000, 600);
			Ui.ListCard(this, this.tabControl, this.toolStrip, this.panelHeader);
			ResumeLayout(false);
		}

		private static Label Subtitle(string name, string text)
		{
			Label label = Ui.Label(name, text, "muted");
			label.Margin = new Padding(0, 3, 4, 0);
			return label;
		}

		/// <summary>A tab with a toolbar at the top and its content (an empty state over a list).</summary>
		internal static TabPage Tab(string name, string text, Control empty, Control content, ToolStrip strip)
		{
			TabPage page = new(text) { Name = name, Padding = new Padding(4) };
			page.Controls.Add(empty);
			page.Controls.Add(content);
			page.Controls.Add(strip);
			return page;
		}
	}
}
