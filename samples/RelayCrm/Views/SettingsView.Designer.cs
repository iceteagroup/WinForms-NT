// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Controls;

namespace RelayCrm.Views
{
	partial class SettingsView
	{
		private System.ComponentModel.IContainer components;
		private ErrorProvider errorProvider;
		private TabControl tabControl;
		private TabPage tabProfile, tabUsers, tabStages, tabTags, tabDemo;
		private TextBox textBoxProfileName, textBoxProfileEmail;
		private Button buttonColor1, buttonColor2, buttonColor3, buttonColor4, buttonColor5, buttonColor6, buttonColor7, buttonColor8;
		private Label labelProfileRole, labelPreviewName, labelPreviewEmail;
		private Avatar avatarProfile;
		private ToolStripButton buttonInvite, buttonMoveUp, buttonMoveDown, buttonSaveStages, buttonAddTag, buttonRemoveTag;
		private ToolStripLabel labelUsersTitle, labelUsersHint, labelStagesHint, labelNewTag, labelTagsTitle, labelTagsHint;
		private ToolStripSeparator stagesSeparator, tagsSeparator;
		private ToolStripControlHost textNewTagHost;
		private TextBox textNewTag;
		private DataGridView dataGridUsers, dataGridStages, dataGridTags;
		private DataGridViewComboBoxColumn colUserRole;
		private DataGridViewCheckBoxColumn colUserActive;
		private DataGridViewTextBoxColumn colStageOrder, colStageName, colStageProbability, colStageKind, colStageDeals;
		private Label labelDemoNote;
		private RcButton buttonResetDemo;

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				this.components?.Dispose();
			base.Dispose(disposing);
		}

		private void InitializeComponent()
		{
			this.components = new System.ComponentModel.Container();
			this.errorProvider = new ErrorProvider(this.components) { BlinkStyle = ErrorBlinkStyle.NeverBlink, ContainerControl = null };
			SuspendLayout();

			Label labelSubtitle = Ui.Label("labelSubtitle", "Your profile, the team, the pipeline stages and the tags.", "muted", DockStyle.Top);
			labelSubtitle.Height = 36;
			labelSubtitle.Padding = new Padding(12, 0, 0, 0);

			// Profile: name, email, the avatar colour and a preview card.
			this.tabProfile = new TabPage("Profile") { Name = "tabProfile" };
			Label labelProfileTitle = Ui.Label("labelProfileTitle", "Your profile", "card-title");
			labelProfileTitle.Font = Rc.Font(15, 600);
			labelProfileTitle.Location = new Point(20, 18);
			Label labelProfileHint = Ui.Label("labelProfileHint", "How the team sees you in Relay: on records, tasks and activities.", "muted");
			labelProfileHint.Location = new Point(20, 46);
			this.textBoxProfileName = new TextBox { Name = "textBoxProfileName", Bounds = new Rectangle(150, 80, 280, 30), Font = Rc.Body };
			this.textBoxProfileName.TextChanged += textBoxProfile_TextChanged;
			this.textBoxProfileEmail = new TextBox { Name = "textBoxProfileEmail", Bounds = new Rectangle(150, 118, 280, 30), Font = Rc.Body };
			this.textBoxProfileEmail.TextChanged += textBoxProfile_TextChanged;
			this.buttonColor1 = Swatch("buttonColor1", 0);
			this.buttonColor2 = Swatch("buttonColor2", 1);
			this.buttonColor3 = Swatch("buttonColor3", 2);
			this.buttonColor4 = Swatch("buttonColor4", 3);
			this.buttonColor5 = Swatch("buttonColor5", 4);
			this.buttonColor6 = Swatch("buttonColor6", 5);
			this.buttonColor7 = Swatch("buttonColor7", 6);
			this.buttonColor8 = Swatch("buttonColor8", 7);
			this.labelProfileRole = Ui.Label("labelProfileRole", "Role", "muted");
			this.labelProfileRole.Location = new Point(150, 196);
			RcButton buttonSaveProfile = Ui.Button("buttonSaveProfile", "&Save", null, "primary", buttonSaveProfile_Click);
			buttonSaveProfile.Location = new Point(150, 228);

			Card groupPreview = new() { Name = "groupPreview", Text = "Preview", Bounds = new Rectangle(480, 72, 320, 112) };
			this.avatarProfile = new Avatar { Name = "avatarProfile", AvatarSize = 56, Bounds = new Rectangle(16, 44, 56, 56) };
			this.labelPreviewName = Ui.Label("labelPreviewName", "Your name", "strong");
			this.labelPreviewName.Font = Rc.Font(15, 600);
			this.labelPreviewName.AutoSize = false;
			this.labelPreviewName.Bounds = new Rectangle(86, 48, 220, 24);
			this.labelPreviewEmail = Ui.Label("labelPreviewEmail", "", "muted");
			this.labelPreviewEmail.AutoSize = false;
			this.labelPreviewEmail.Bounds = new Rectangle(86, 74, 220, 20);
			groupPreview.Controls.AddRange(new Control[] { this.avatarProfile, this.labelPreviewName, this.labelPreviewEmail });

			this.tabProfile.Controls.AddRange(new Control[]
			{
				labelProfileTitle, labelProfileHint,
				Caption("labelProfileName", "&Name:", 86), this.textBoxProfileName,
				Caption("labelProfileEmail", "&Email:", 124), this.textBoxProfileEmail,
				Caption("labelColor", "Avatar colour:", 162),
				this.buttonColor1, this.buttonColor2, this.buttonColor3, this.buttonColor4, this.buttonColor5, this.buttonColor6, this.buttonColor7, this.buttonColor8,
				this.labelProfileRole, buttonSaveProfile, groupPreview,
			});

			// Users: the team, their roles and whether they are active.
			this.buttonInvite = Ui.ToolButton("buttonInvite", "Invite user...", "plus", buttonInvite_Click);
			this.labelUsersTitle = Ui.ToolLabel("labelUsersTitle", "Team");
			this.labelUsersTitle.Font = Rc.BodyStrong;
			this.labelUsersTitle.ForeColor = Rc.Text;
			this.labelUsersHint = Ui.ToolLabel("labelUsersHint", "Invite people, change their role, or deactivate who left the team.");
			ToolStrip usersStrip = Ui.ToolBar("usersStrip", this.buttonInvite, this.labelUsersTitle, this.labelUsersHint);
			this.colUserRole = Ui.Column(new DataGridViewComboBoxColumn { DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton }, "colUserRole", "Role", "Role", 120);
			this.colUserRole.Items.AddRange("Admin", "Manager", "Sales");
			this.colUserActive = Ui.Column(new DataGridViewCheckBoxColumn(), "colUserActive", "Active", "Active", 70);
			DataGridViewAvatarColumn colUserName = Ui.Column(new DataGridViewAvatarColumn { TextMember = "Name" }, "colUserName", "Name", "Name", 220);
			colUserName.ReadOnly = true;
			DataGridViewTextBoxColumn colUserEmail = Ui.Column("colUserEmail", "Email", "Email", 200, fill: true);
			colUserEmail.ReadOnly = true;
			DataGridViewTextBoxColumn colUserOwned = Ui.Column("colUserOwned", "Owned records", "OwnedText", 260);
			colUserOwned.ReadOnly = true;
			this.dataGridUsers = EditGrid("dataGridUsers", colUserName, colUserEmail, this.colUserRole, this.colUserActive, colUserOwned);
			this.dataGridUsers.CellFormatting += dataGridUsers_CellFormatting;
			this.dataGridUsers.CellValueChanged += dataGridUsers_CellValueChanged;
			this.dataGridUsers.CurrentCellDirtyStateChanged += (s, e) =>
			{
				// the check box and the role commit at once, as in the browser.
				if (this.dataGridUsers.IsCurrentCellDirty)
					this.dataGridUsers.CommitEdit(DataGridViewDataErrorContexts.Commit);
			};
			this.tabUsers = Tab("tabUsers", "Users", this.dataGridUsers, usersStrip);

			// Pipeline stages: name, probability and order.
			this.buttonMoveUp = Ui.ToolButton("buttonMoveUp", "Move up", "arrow-up", buttonMoveUp_Click);
			this.buttonMoveDown = Ui.ToolButton("buttonMoveDown", "Move down", "arrow-down", buttonMoveDown_Click);
			this.buttonSaveStages = Ui.ToolButton("buttonSaveStages", "Save", "check-lg", buttonSaveStages_Click);
			this.stagesSeparator = Ui.Separator();
			this.labelStagesHint = Ui.ToolLabel("labelStagesHint", "Rename, reorder and set the win probability. Won and Lost stay last; open deals get the new probability.");
			ToolStrip stagesStrip = Ui.ToolBar("stagesStrip", this.buttonMoveUp, this.buttonMoveDown, this.buttonSaveStages, this.stagesSeparator, this.labelStagesHint);
			this.colStageOrder = Ui.Column("colStageOrder", "#", "Order", 50, right: true);
			this.colStageOrder.ReadOnly = true;
			this.colStageName = Ui.Column("colStageName", "Name", "Name", 200);
			this.colStageProbability = Ui.Column("colStageProbability", "Probability %", "Probability", 110, right: true);
			this.colStageKind = Ui.Column("colStageKind", "Type", "Kind", 90);
			this.colStageKind.ReadOnly = true;
			this.colStageDeals = Ui.Column("colStageDeals", "Deals", "Deals", 80, right: true);
			this.colStageDeals.ReadOnly = true;
			this.dataGridStages = EditGrid("dataGridStages", this.colStageOrder, this.colStageName, this.colStageProbability, this.colStageKind, this.colStageDeals);
			foreach (DataGridViewColumn column in this.dataGridStages.Columns)
				column.SortMode = DataGridViewColumnSortMode.NotSortable;
			this.dataGridStages.CellFormatting += dataGridStages_CellFormatting;
			this.dataGridStages.CellValidating += dataGridStages_CellValidating;
			this.dataGridStages.CellValueChanged += dataGridStages_CellValueChanged;
			this.dataGridStages.CurrentCellChanged += dataGridStages_CurrentCellChanged;
			this.tabStages = Tab("tabStages", "Pipeline stages", this.dataGridStages, stagesStrip);

			// Tags: add and remove.
			this.labelNewTag = Ui.ToolLabel("labelNewTag", "New tag:");
			this.textNewTag = new TextBox { Name = "textNewTag", Font = Rc.Body };
			this.textNewTag.KeyDown += textNewTag_KeyDown;
			this.textNewTagHost = Ui.Host(this.textNewTag, 170);
			this.buttonAddTag = Ui.ToolButton("buttonAddTag", "Add tag", "plus", buttonAddTag_Click);
			this.buttonRemoveTag = Ui.ToolButton("buttonRemoveTag", "Remove", "trash", buttonRemoveTag_Click);
			this.tagsSeparator = Ui.Separator();
			this.labelTagsTitle = Ui.ToolLabel("labelTagsTitle", "Tags");
			this.labelTagsTitle.Font = Rc.BodyStrong;
			this.labelTagsTitle.ForeColor = Rc.Text;
			this.labelTagsHint = Ui.ToolLabel("labelTagsHint", "Tags label companies and contacts. Removing a tag takes it off every record.");
			ToolStrip tagsStrip = Ui.ToolBar("tagsStrip", this.labelNewTag, this.textNewTagHost, this.buttonAddTag, this.buttonRemoveTag, this.tagsSeparator, this.labelTagsTitle, this.labelTagsHint);
			this.dataGridTags = Ui.Grid("dataGridTags",
				Ui.Column(new DataGridViewChipColumn(), "colTagName", "Tag", "Name", 200),
				Ui.Column("colTagUsage", "Used by", "UsageText", 200, fill: true),
				Ui.Column("colTagCount", "Records", "Usage", 90, right: true));
			this.dataGridTags.CellFormatting += dataGridTags_CellFormatting;
			this.dataGridTags.KeyDown += dataGridTags_KeyDown;
			this.tabTags = Tab("tabTags", "Tags", this.dataGridTags, tagsStrip);

			// Demo data: reset everything to the sample data.
			this.tabDemo = new TabPage("Demo data") { Name = "tabDemo" };
			Label labelDemoTitle = Ui.Label("labelDemoTitle", "Demo data", "card-title");
			labelDemoTitle.Font = Rc.Font(15, 600);
			labelDemoTitle.Location = new Point(20, 18);
			Label labelDemoText = Ui.Label("labelDemoText", "Relay ships with fictional sample data: users, companies, contacts, deals, activities and tasks. Resetting deletes everything you added or changed and creates the sample data again. This cannot be undone.", "text");
			labelDemoText.AutoSize = false;
			labelDemoText.TextAlign = ContentAlignment.TopLeft;
			labelDemoText.Bounds = new Rectangle(20, 50, 640, 44);
			this.labelDemoNote = Ui.Label("labelDemoNote", "Everyone using this database sees the reset data.", "muted");
			this.labelDemoNote.Location = new Point(20, 100);
			this.buttonResetDemo = Ui.Button("buttonResetDemo", "&Reset demo data...", "arrow-clockwise", "secondary", buttonResetDemo_Click);
			this.buttonResetDemo.Location = new Point(20, 132);
			this.tabDemo.Controls.AddRange(new Control[] { labelDemoTitle, labelDemoText, this.labelDemoNote, this.buttonResetDemo });

			this.tabControl = new TabControl { Name = "tabControl", Dock = DockStyle.Fill };
			this.tabControl.TabPages.AddRange(new[] { this.tabProfile, this.tabUsers, this.tabStages, this.tabTags, this.tabDemo });
			this.tabControl.Look = "tabs";

			Name = "SettingsView";
			Size = new Size(1000, 600);
			Ui.ListCard(this, this.tabControl, labelSubtitle);
			this.errorProvider.ContainerControl = this;
			ResumeLayout(false);
		}

		private static Label Caption(string name, string text, int y)
		{
			Label label = Ui.Label(name, text, "muted");
			label.UseMnemonic = true;
			label.Location = new Point(20, y);
			return label;
		}

		private Button Swatch(string name, int index)
		{
			Button button = new()
			{
				Name = name,
				Bounds = new Rectangle(150 + index * 34, 158, 28, 28),
				FlatStyle = FlatStyle.Flat,
				Font = Rc.BodyStrong,
				Cursor = Cursors.Hand,
				TabStop = true,
			};
			button.FlatAppearance.BorderSize = 0;
			button.Click += buttonColor_Click;
			return button;
		}

		private DataGridView EditGrid(string name, params DataGridViewColumn[] columns)
		{
			// the columns after ReadOnly = false: read-only columns of a read-only grid are a state the grid does not expect.
			DataGridView grid = Ui.Grid(name);
			grid.ReadOnly = false;
			grid.Columns.AddRange(columns);
			grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
			grid.EditMode = DataGridViewEditMode.EditOnEnter;
			grid.DataError += grid_DataError;
			return grid;
		}

		private static TabPage Tab(string name, string text, Control grid, ToolStrip strip)
		{
			TabPage page = new(text) { Name = name, Padding = new Padding(8) };
			page.Controls.Add(grid);
			page.Controls.Add(strip);
			return page;
		}
	}
}
