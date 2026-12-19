// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Data;
using RelayCrm.Services;

namespace RelayCrm.Dialogs
{
	/// <summary>
	///  A deal: header (title, company, amount, stage chip, owner), the stage path (Stepper), the fields, the related
	///  contacts, the activities (Timeline) and the tasks. Opened by <see cref="Navigator.OpenDeal"/>.
	/// </summary>
	public class DealDetailDialog : Form
	{
		private int dealId;
		private DealDetail detail;

		// navigation to run once the dialog is closed (company or contact page).
		private Action afterClose;

		private Label labelTitle, labelAmount, labelOwner;
		private LinkLabel linkCompany, linkContact;
		private ChipLabel chipStage;
		private Stepper stepperStages;
		private ToolStrip toolStrip;
		private ToolStripButton buttonEdit, buttonDelete, buttonLogActivity, buttonAddTask;
		private Label labelAmountValue, labelCloseValue, labelProbabilityValue, labelCreatedValue, labelClosedValue, labelLostValue;
		private Label labelCapClosed, labelCapLost;
		private Card groupBoxDetails;
		private ListView listViewContacts, listViewTasks;
		private Label labelNoContacts;
		private TabControl tabControl;
		private TabPage tabPageActivity, tabPageTasks;
		private Timeline timelineActivity;

		public DealDetailDialog()
		{
			InitializeComponent();
		}

		/// <summary>True when anything was changed while the dialog was open.</summary>
		public bool Changed { get; private set; }

		private void InitializeComponent()
		{
			Ui.Dialog(this, "Deal", new Size(900, 680));
			Name = "DealDetailDialog";
			FormBorderStyle = FormBorderStyle.Sizable;
			MinimumSize = new Size(760, 520);

			// panelHeader: title and amount, company and stage, owner; the stage path under them.
			// the width of the client area: the anchored controls keep their place when the panel is docked.
			Panel panelHeader = new() { Name = "panelHeader", Dock = DockStyle.Top, Bounds = new Rectangle(0, 0, 900, 150), BackColor = Color.Transparent };
			this.labelTitle = Ui.Label("labelTitle", "Deal", "title");
			this.labelTitle.AutoSize = false;
			this.labelTitle.AutoEllipsis = true;
			this.labelTitle.Bounds = new Rectangle(18, 12, 600, 32);
			this.labelTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
			this.labelAmount = Ui.Label("labelAmount", "$0", "title");
			this.labelAmount.AutoSize = false;
			this.labelAmount.TextAlign = ContentAlignment.MiddleRight;
			this.labelAmount.Bounds = new Rectangle(640, 12, 240, 32);
			this.labelAmount.Anchor = AnchorStyles.Top | AnchorStyles.Right;
			this.chipStage = new ChipLabel { Name = "chipStage", ChipSize = ChipSize.Small, Location = new Point(20, 50), Size = new Size(84, 22), Text = "Lead" };
			this.linkCompany = Ui.Link("linkCompany", "Company", linkCompany_LinkClicked);
			this.linkCompany.Location = new Point(116, 52);
			this.labelOwner = Ui.Label("labelOwner", "Owner", "muted");
			this.labelOwner.AutoSize = false;
			this.labelOwner.TextAlign = ContentAlignment.MiddleRight;
			this.labelOwner.Bounds = new Rectangle(640, 48, 240, 24);
			this.labelOwner.Anchor = AnchorStyles.Top | AnchorStyles.Right;
			this.stepperStages = new Stepper { Name = "stepperStages", Bounds = new Rectangle(16, 80, 868, 64), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = Rc.Body };
			panelHeader.Controls.AddRange(new Control[] { this.labelTitle, this.labelAmount, this.chipStage, this.linkCompany, this.labelOwner, this.stepperStages });

			this.buttonEdit = Ui.ToolButton("buttonEdit", "Edit...", "pencil", buttonEdit_Click);
			this.buttonDelete = Ui.ToolButton("buttonDelete", "Delete", "trash", buttonDelete_Click);
			this.buttonLogActivity = Ui.ToolButton("buttonLogActivity", "Log activity...", "journal-plus", buttonLogActivity_Click);
			this.buttonAddTask = Ui.ToolButton("buttonAddTask", "Add task...", "check2-square", buttonAddTask_Click);
			this.toolStrip = Ui.ToolBar("toolStrip", this.buttonEdit, this.buttonDelete, Ui.Separator(), this.buttonLogActivity, this.buttonAddTask);

			// the details and the related contacts on the left, the activity and the tasks on the right.
			SplitContainer splitContainer = new() { Name = "splitContainer", Dock = DockStyle.Fill, BackColor = Rc.Page, SplitterWidth = 8, FixedPanel = FixedPanel.Panel1 };
			splitContainer.Panel1.Padding = new Padding(12, 12, 0, 12);
			splitContainer.Panel2.Padding = new Padding(0, 12, 12, 12);
			splitContainer.Panel1.Look = "page";
			splitContainer.Panel2.Look = "page";

			this.groupBoxDetails = new() { Name = "groupBoxDetails", Text = "Details", Dock = DockStyle.Top, Height = 252 };
			TableLayoutPanel tableDetails = new() { Name = "tableDetails", Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Color.Transparent };
			tableDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
			tableDetails.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			this.labelAmountValue = Value("labelAmountValue", "$0");
			this.labelCloseValue = Value("labelCloseValue", "-");
			this.labelProbabilityValue = Value("labelProbabilityValue", "0%");
			this.linkContact = Ui.Link("linkContact", "None", linkContact_LinkClicked);
			this.linkContact.Anchor = AnchorStyles.Left;
			this.labelCreatedValue = Value("labelCreatedValue", "-");
			this.labelClosedValue = Value("labelClosedValue", "-");
			this.labelLostValue = Value("labelLostValue", "-");
			AddDetail(tableDetails, "Amount", this.labelAmountValue);
			AddDetail(tableDetails, "Expected close", this.labelCloseValue);
			AddDetail(tableDetails, "Probability", this.labelProbabilityValue);
			AddDetail(tableDetails, "Primary contact", this.linkContact);
			AddDetail(tableDetails, "Created", this.labelCreatedValue);
			this.labelCapClosed = AddDetail(tableDetails, "Closed", this.labelClosedValue);
			this.labelCapLost = AddDetail(tableDetails, "Lost reason", this.labelLostValue);
			this.groupBoxDetails.Controls.Add(tableDetails);

			Card groupBoxContacts = new() { Name = "groupBoxContacts", Text = "Related contacts", Dock = DockStyle.Fill };
			this.listViewContacts = List("listViewContacts", ("Name", 150), ("Title", 140));
			this.listViewContacts.ItemActivate += listViewContacts_ItemActivate;
			this.labelNoContacts = Ui.Label("labelNoContacts", "No contacts at this company yet.", "muted", DockStyle.Top);
			this.labelNoContacts.Height = 28;
			groupBoxContacts.Controls.Add(this.listViewContacts);
			groupBoxContacts.Controls.Add(this.labelNoContacts);

			splitContainer.Panel1.Controls.Add(groupBoxContacts);
			splitContainer.Panel1.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent });
			splitContainer.Panel1.Controls.Add(this.groupBoxDetails);

			this.timelineActivity = new Timeline { Name = "timelineActivity", HasMoreItems = false, Dock = DockStyle.Fill, Font = Rc.Body };
			this.tabPageActivity = new TabPage("Activity") { Name = "tabPageActivity", Padding = new Padding(8) };
			this.tabPageActivity.Controls.Add(this.timelineActivity);
			this.listViewTasks = List("listViewTasks", ("Task", 230), ("Due", 140), ("Priority", 70), ("Assignee", 120));
			this.listViewTasks.SmallImageList = Glyphs.List(16, "square", "check2-square", "exclamation-circle");
			this.listViewTasks.ItemActivate += listViewTasks_ItemActivate;
			this.tabPageTasks = new TabPage("Tasks") { Name = "tabPageTasks", Padding = new Padding(8) };
			this.tabPageTasks.Controls.Add(this.listViewTasks);
			this.tabControl = new TabControl { Name = "tabControl", Dock = DockStyle.Fill };
			this.tabControl.TabPages.Add(this.tabPageActivity);
			this.tabControl.TabPages.Add(this.tabPageTasks);
			this.tabControl.Look = "tabs";
			splitContainer.Panel2.Controls.Add(this.tabControl);

			RcButton buttonClose = Ui.Button("buttonClose", "Close", null, "primary", (s, e) => Close());
			CancelButton = buttonClose;
			FlowLayoutPanel panelButtons = Ui.ButtonBar("panelButtons", buttonClose);

			Controls.Add(splitContainer);
			Controls.Add(this.toolStrip);
			Controls.Add(panelHeader);
			Controls.Add(panelButtons);
			splitContainer.SplitterDistance = 330;
			FormClosed += DealDetailDialog_FormClosed;
		}

		private static Label Value(string name, string text)
		{
			Label label = Ui.Label(name, text, "text");
			label.Anchor = AnchorStyles.Left;
			label.AutoEllipsis = true;
			return label;
		}

		private static Label AddDetail(TableLayoutPanel table, string caption, Control value)
		{
			int row = table.RowCount;
			table.RowCount = row + 1;
			table.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
			Label label = Ui.Label("labelCap" + caption.Replace(" ", ""), caption, "muted");
			label.Anchor = AnchorStyles.Left;
			table.Controls.Add(label, 0, row);
			table.Controls.Add(value, 1, row);
			return label;
		}

		private static ListView List(string name, params (string Text, int Width)[] columns)
		{
			ListView list = new() { Name = name, Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, BorderStyle = BorderStyle.None, Font = Rc.Body, HeaderStyle = ColumnHeaderStyle.Nonclickable };
			foreach ((string text, int width) in columns)
				list.Columns.Add(text, width);
			return list;
		}

		/// <summary>Loads the deal to show.</summary>
		public void LoadDeal(int dealId)
		{
			this.dealId = dealId;
			Reload();
		}

		private void Reload()
		{
			DealDetail loaded = null;
			if (!Notify.Try(() => loaded = DealService.Detail(this.dealId), "Loading the deal"))
				return;

			this.detail = loaded;
			if (loaded == null)
			{
				Text = "Deal not found";
				this.labelTitle.Text = "This deal no longer exists.";
				this.buttonEdit.Enabled = this.buttonDelete.Enabled = this.buttonLogActivity.Enabled = this.buttonAddTask.Enabled = false;
				return;
			}

			DealRow deal = loaded.Deal;
			Text = "Deal - " + deal.Title;
			ShowHeader(deal);
			ShowStages(loaded);
			ShowFields(loaded);
			ShowContacts(loaded);
			ShowActivities(loaded);
			ShowTasks(loaded);
		}

		private void ShowHeader(DealRow deal)
		{
			this.labelTitle.Text = deal.Title;
			this.linkCompany.Text = string.IsNullOrEmpty(deal.CompanyName) ? "No company" : deal.CompanyName;
			this.linkCompany.Enabled = deal.CompanyId != null;
			this.labelAmount.Text = deal.AmountText;
			this.chipStage.Text = deal.StageName;
			this.chipStage.Tone = ToneExtensions.DealStageTone(deal.IsWon, deal.IsLost).ToChip();
			this.chipStage.Width = TextRenderer.MeasureText(deal.StageName, Rc.Small).Width + 24;
			this.linkCompany.Left = this.chipStage.Right + 10;
			this.labelOwner.Text = "Owner: " + deal.OwnerName;
		}

		/// <summary>The open stages in order and the closing step (won or lost) as the steps of the stepper.</summary>
		private void ShowStages(DealDetail detail)
		{
			DealRow deal = detail.Deal;
			var open = detail.Stages.Where(s => !s.IsWon && !s.IsLost).OrderBy(s => s.Order).ToList();
			var won = detail.Stages.FirstOrDefault(s => s.IsWon);
			var lost = detail.Stages.FirstOrDefault(s => s.IsLost);
			int current = open.FindIndex(s => s.Id == deal.StageId);

			this.stepperStages.Steps.Clear();
			for (int i = 0; i < open.Count; i++)
			{
				StepState state = deal.IsWon || (!deal.IsLost && i < current) ? StepState.Completed : !deal.IsLost && i == current ? StepState.Active : StepState.Pending;
				this.stepperStages.Steps.Add(new Step { Text = open[i].Name, Description = open[i].Probability + "%", State = state });
			}

			if (deal.IsLost)
				this.stepperStages.Steps.Add(new Step { Text = lost?.Name ?? "Lost", Description = detail.ClosedDate == null ? "" : Fmt.Date(detail.ClosedDate.Value), State = StepState.Error });
			else
				this.stepperStages.Steps.Add(new Step { Text = won?.Name ?? "Won", Description = deal.IsWon && detail.ClosedDate != null ? Fmt.Date(detail.ClosedDate.Value) : "", State = deal.IsWon ? StepState.Completed : StepState.Pending });
			this.stepperStages.ActiveIndex = deal.IsLost || deal.IsWon ? open.Count : Math.Max(0, current);
		}

		private void ShowFields(DealDetail detail)
		{
			DealRow deal = detail.Deal;
			this.labelAmountValue.Text = deal.AmountText;
			this.labelCloseValue.Text = deal.IsOpen && deal.CloseTone != "Neutral"
				? deal.CloseText + "  (" + deal.CloseTag.Substring(deal.CloseTag.IndexOf('·') + 1).Trim() + ")"
				: deal.CloseText;
			this.labelCloseValue.ForeColor = deal.IsOpen && deal.CloseTone != "Neutral" ? ToneExtensions.ParseTone(deal.CloseTone).ToColor() : Rc.Text;
			this.labelProbabilityValue.Text = deal.Probability + "%";
			this.linkContact.Text = string.IsNullOrEmpty(deal.ContactName) ? "None" : deal.ContactName;
			this.linkContact.Enabled = deal.ContactId != null;
			this.labelCreatedValue.Text = Fmt.Date(detail.CreatedAt);

			bool closed = !deal.IsOpen && detail.ClosedDate != null;
			this.labelCapClosed.Visible = this.labelClosedValue.Visible = closed;
			this.labelClosedValue.Text = closed ? Fmt.Date(detail.ClosedDate.Value) : "";

			this.labelCapLost.Visible = this.labelLostValue.Visible = deal.IsLost;
			this.labelLostValue.Text = string.IsNullOrEmpty(detail.LostReason) ? "Not given" : detail.LostReason;

			// the card fits the rows shown (the closed date and the lost reason are the last two), the contacts get the rest.
			this.groupBoxDetails.Height = 196 + (closed ? 28 : 0) + (deal.IsLost ? 28 : 0);
		}

		private void ShowContacts(DealDetail detail)
		{
			this.listViewContacts.BeginUpdate();
			this.listViewContacts.Items.Clear();
			foreach (var contact in detail.Contacts)
			{
				ListViewItem item = new(contact.Name) { Tag = contact.Id };
				item.SubItems.Add(contact.Title ?? "");
				if (contact.Id == detail.Deal.ContactId)
					item.Font = Rc.BodyStrong;
				this.listViewContacts.Items.Add(item);
			}

			this.listViewContacts.EndUpdate();
			this.listViewContacts.Visible = detail.Contacts.Count > 0;
			this.labelNoContacts.Visible = detail.Contacts.Count == 0;
		}

		private void ShowActivities(DealDetail detail)
		{
			DateTime now = DateTime.Now;
			this.timelineActivity.Items.Clear();
			foreach (var activity in detail.Activities)
			{
				this.timelineActivity.Items.Add(new TimelineItem
				{
					Time = activity.Date,
					Title = string.IsNullOrEmpty(activity.Subject) ? activity.Type.ToString() : activity.Subject,
					Description = activity.Type + " · " + (activity.UserName ?? "") + (string.IsNullOrEmpty(activity.Body) ? "" : " · " + activity.Body),
					Icon = Glyphs.Uri(ActivityLogService.Icon(activity.Type)),
					// planned activities stand out.
					Tone = activity.Date > now ? TimelineTone.Primary : TimelineTone.Neutral,
					Tag = activity.Id,
				});
			}

			this.tabPageActivity.Text = detail.Activities.Count == 0 ? "Activity" : "Activity (" + detail.Activities.Count + ")";
		}

		private void ShowTasks(DealDetail detail)
		{
			this.listViewTasks.BeginUpdate();
			this.listViewTasks.Items.Clear();
			foreach (var task in detail.Tasks)
			{
				ListViewItem item = new(task.Title, task.Done ? "check2-square" : task.Overdue ? "exclamation-circle" : "square") { Tag = task.Id };
				item.SubItems.Add(task.DueText);
				item.SubItems.Add(task.Priority.ToString());
				item.SubItems.Add(task.AssigneeName ?? "");
				if (task.Done)
					item.ForeColor = Rc.Subtle;
				else if (task.Overdue)
					item.ForeColor = Tone.Danger.ToColor();
				this.listViewTasks.Items.Add(item);
			}

			this.listViewTasks.EndUpdate();
			int open = detail.Tasks.Count(t => !t.Done);
			this.tabPageTasks.Text = open == 0 ? "Tasks" : "Tasks (" + open + ")";
		}

		private void MarkChanged()
		{
			Changed = true;
			Reload();
		}

		private void buttonEdit_Click(object sender, EventArgs e)
		{
			if (DealEditDialog.Edit(this.dealId))
				MarkChanged();
		}

		private void buttonDelete_Click(object sender, EventArgs e)
		{
			if (this.detail == null)
				return;

			if (!ConfirmDialog.Ask("Delete deal", "Delete \"" + this.detail.Deal.Title + "\"? Its activities and tasks are kept.", "Delete"))
				return;

			if (Notify.Try(() => DealService.Delete(this.dealId), "Deleting the deal"))
			{
				Notify.Success("Deal deleted.");
				Changed = true;
				Close();
			}
		}

		private void buttonLogActivity_Click(object sender, EventArgs e)
		{
			if (this.detail == null)
				return;

			if (LogActivityDialog.Show(this.detail.Deal.ContactId, this.detail.Deal.CompanyId, this.dealId))
			{
				MarkChanged();
				this.tabControl.SelectedTab = this.tabPageActivity;
			}
		}

		private void buttonAddTask_Click(object sender, EventArgs e)
		{
			if (TaskEditDialog.Edit(null, null, null, this.dealId))
			{
				Navigator.RefreshBadges();
				MarkChanged();
				this.tabControl.SelectedTab = this.tabPageTasks;
			}
		}

		private void listViewTasks_ItemActivate(object sender, EventArgs e)
		{
			if (this.listViewTasks.SelectedItems.Count == 0)
				return;

			if (TaskEditDialog.Edit((int)this.listViewTasks.SelectedItems[0].Tag))
			{
				Navigator.RefreshBadges();
				MarkChanged();
			}
		}

		private void linkCompany_LinkClicked(object sender, EventArgs e)
		{
			int? companyId = this.detail?.Deal.CompanyId;
			if (companyId == null)
				return;

			this.afterClose = () => Navigator.OpenCompany(companyId.Value);
			Close();
		}

		private void linkContact_LinkClicked(object sender, EventArgs e)
		{
			int? contactId = this.detail?.Deal.ContactId;
			if (contactId == null)
				return;

			this.afterClose = () => Navigator.OpenContact(contactId.Value);
			Close();
		}

		private void listViewContacts_ItemActivate(object sender, EventArgs e)
		{
			if (this.listViewContacts.SelectedItems.Count == 0)
				return;

			int contactId = (int)this.listViewContacts.SelectedItems[0].Tag;
			this.afterClose = () => Navigator.OpenContact(contactId);
			Close();
		}

		private void DealDetailDialog_FormClosed(object sender, FormClosedEventArgs e)
		{
			Action action = this.afterClose;
			this.afterClose = null;
			// after ShowDialog returned: the page opens behind no modal window.
			if (action != null)
				MainForm.Instance?.BeginInvoke(action);
		}
	}
}
