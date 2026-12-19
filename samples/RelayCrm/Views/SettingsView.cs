// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
// The logic of RelayCrm.Wisej/Views/SettingsView.cs (github.com/MatteoITG/modernization-test), ported to WinForms-NT.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Data;
using RelayCrm.Dialogs;
using RelayCrm.Services;

namespace RelayCrm.Views
{
	/// <summary>
	/// Settings: the profile of the signed in user, the team and their roles, the pipeline stages,
	/// the tags and the demo data.
	/// </summary>
	public partial class SettingsView : UserControl
	{
		// true while a grid is being filled, to ignore its value changes.
		private bool loading;

		private string profileColor;
		private List<StageRow> stages = new List<StageRow>();

		public SettingsView()
		{
			InitializeComponent();

		}

		/// <summary>
		/// Selects the Profile tab.
		/// </summary>
		public void ShowProfile()
		{
			this.tabControl.SelectedTab = this.tabProfile;
			this.textBoxProfileName.Focus();
		}

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			ApplyRoleRules();
			LoadProfile();
			if (SettingsService.CanSeeUsers)
				LoadUsers();
			LoadStages();
			LoadTags();
		}

		/// <summary>
		/// Admins change everything; Managers see the users read-only; Sales do not see the users
		/// and cannot change stages, tags or the demo data.
		/// </summary>
		private void ApplyRoleRules()
		{
			var admin = SettingsService.CanManageUsers;
			var editor = SettingsService.CanEditSettings;

			if (!SettingsService.CanSeeUsers)
				this.tabControl.TabPages.Remove(this.tabUsers);
			this.buttonInvite.Visible = admin;
			this.dataGridUsers.ReadOnly = !admin;
			this.labelUsersHint.Text = admin
				? "Invite people, change their role, or deactivate who left the team."
				: "Only Admins can invite users and change roles.";

			this.dataGridStages.ReadOnly = !editor;
			this.colStageOrder.ReadOnly = true;
			this.colStageKind.ReadOnly = true;
			this.colStageDeals.ReadOnly = true;
			this.buttonMoveUp.Visible = editor;
			this.buttonMoveDown.Visible = editor;
			this.buttonSaveStages.Visible = editor;
			this.stagesSeparator.Visible = editor;
			if (!editor)
				this.labelStagesHint.Text = "Only Managers and Admins can change the pipeline stages.";

			this.labelNewTag.Visible = editor;
			this.textNewTag.Visible = editor;
			this.buttonAddTag.Visible = editor;
			this.buttonRemoveTag.Visible = editor;
			this.tagsSeparator.Visible = editor;
			if (!editor)
				this.labelTagsHint.Text = "Only Managers and Admins can add and remove tags.";

			this.buttonResetDemo.Enabled = CurrentUser.IsAdmin;
			if (!CurrentUser.IsAdmin)
				this.labelDemoNote.Text = "Only Admins can reset the demo data.";
		}

		#region Profile

		private void LoadProfile()
		{
			this.textBoxProfileName.Text = CurrentUser.Name;
			this.textBoxProfileEmail.Text = CurrentUser.Email;
			this.labelProfileRole.Text = "Role: " + CurrentUser.Role + (CurrentUser.SeesAll ? " · sees all records" : " · sees own records by default");

			UserItem user = null;
			Notify.Try(() => user = LookupService.User(CurrentUser.Id), "Loading your profile");
			this.profileColor = user?.AvatarColor ?? SettingsService.AvatarPalette[0];

			var buttons = this.ColorButtons;
			for (var i = 0; i < buttons.Length; i++)
			{
				buttons[i].BackColor = Avatars.ParseColor(SettingsService.AvatarPalette[i]);
				buttons[i].ForeColor = Color.White;
				buttons[i].Tag = SettingsService.AvatarPalette[i];
				buttons[i].AccessibleName = "Avatar colour " + SettingsService.AvatarPalette[i];
			}
			UpdateProfilePreview();
		}

		private Button[] ColorButtons => new[] {
			this.buttonColor1, this.buttonColor2, this.buttonColor3, this.buttonColor4,
			this.buttonColor5, this.buttonColor6, this.buttonColor7, this.buttonColor8 };

		private void UpdateProfilePreview()
		{
			// raised by the text boxes while InitializeComponent runs.
			if (this.profileColor == null)
				return;

			var name = this.textBoxProfileName.Text.Trim();
			this.avatarProfile.Text = RelayCrm.Text.Initials(name);
			this.avatarProfile.Image = Avatars.Picture(name, this.profileColor);
			this.labelPreviewName.Text = name.Length == 0 ? "Your name" : name;
			this.labelPreviewEmail.Text = this.textBoxProfileEmail.Text.Trim();

			// the selected colour shows a check mark.
			foreach (var button in this.ColorButtons)
				button.Text = (string)button.Tag == this.profileColor ? "✓" : "";
		}

		private void buttonColor_Click(object sender, EventArgs e)
		{
			this.profileColor = (string)((Button)sender).Tag;
			UpdateProfilePreview();
		}

		private void textBoxProfile_TextChanged(object sender, EventArgs e)
		{
			this.errorProvider.SetError((Control)sender, "");
			UpdateProfilePreview();
		}

		private void buttonSaveProfile_Click(object sender, EventArgs e)
		{
			var name = this.textBoxProfileName.Text.Trim();
			if (name.Length == 0)
			{
				this.errorProvider.SetError(this.textBoxProfileName, "Enter your name.");
				this.textBoxProfileName.Focus();
				return;
			}

			string emailError = null;
			if (!Notify.Try(() => emailError = SettingsService.ValidateEmail(this.textBoxProfileEmail.Text, CurrentUser.Id), "Checking the email"))
				return;
			if (emailError != null)
			{
				this.errorProvider.SetError(this.textBoxProfileEmail, emailError);
				this.textBoxProfileEmail.Focus();
				return;
			}

			if (Notify.Try(() => SettingsService.SaveProfile(name, this.textBoxProfileEmail.Text, this.profileColor), "Saving your profile"))
			{
				Notify.Success("Profile saved.");
				if (SettingsService.CanSeeUsers)
					LoadUsers();
			}
		}

		#endregion

		#region Users

		private void LoadUsers()
		{
			List<UserRow> users = null;
			if (!Notify.Try(() => users = SettingsService.Users(), "Loading the users"))
				return;

			this.loading = true;
			try
			{
				this.dataGridUsers.DataSource = users;
				this.labelUsersTitle.Text = $"Team ({users.Count(u => u.Active)} active)";
			}
			finally
			{
				this.loading = false;
			}
		}

		private void buttonInvite_Click(object sender, EventArgs e)
		{
			if (InviteUserDialog.Show())
				LoadUsers();
		}

		private void dataGridUsers_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
		{
			var user = GridHelper.RowAt<UserRow>(this.dataGridUsers, e.RowIndex);
			if (user == null)
				return;

			if (!user.Active)
			{
				e.CellStyle.ForeColor = Rc.Subtle;
			}
		}

		private void dataGridUsers_CellValueChanged(object sender, DataGridViewCellEventArgs e)
		{
			if (this.loading || e.RowIndex < 0 || !SettingsService.CanManageUsers)
				return;

			var user = GridHelper.RowAt<UserRow>(this.dataGridUsers, e.RowIndex);
			if (user == null)
				return;

			var column = this.dataGridUsers.Columns[e.ColumnIndex];
			if (column == this.colUserRole)
			{
				var role = (UserRole)Enum.Parse(typeof(UserRole), user.Role);
				if (Notify.Try(() => SettingsService.ChangeRole(user.Id, role), "Changing the role"))
					Notify.Success($"{user.Name} is now {role}.");
			}
			else if (column == this.colUserActive)
			{
				var active = user.Active;
				if (Notify.Try(() => SettingsService.SetActive(user.Id, active), "Changing the user"))
					Notify.Success(user.Name + (active ? " was activated." : " was deactivated."));
			}
			else
			{
				return;
			}

			// reload after the grid finished the edit: shows the stored values (and undoes a refused change).
			BeginInvoke(new Action(LoadUsers));
		}

		private void grid_DataError(object sender, DataGridViewDataErrorEventArgs e)
		{
			var grid = (DataGridView)sender;
			var column = e.ColumnIndex >= 0 ? grid.Columns[e.ColumnIndex].HeaderText : "";
			Notify.Warning("The value of " + column + " is not valid: " + e.Exception?.Message);
			e.Cancel = true;
		}

		#endregion

		#region Stages

		private void LoadStages()
		{
			List<StageRow> rows = null;
			if (!Notify.Try(() => rows = SettingsService.Stages(), "Loading the stages"))
				return;

			this.stages = rows;
			BindStages(0);
			SetStagesDirty(false);
		}

		private void BindStages(int selectIndex)
		{
			for (var i = 0; i < this.stages.Count; i++)
				this.stages[i].Order = i + 1;

			this.loading = true;
			try
			{
				this.dataGridStages.DataSource = null;
				this.dataGridStages.DataSource = this.stages.ToList();
				if (selectIndex >= 0 && selectIndex < this.dataGridStages.Rows.Count)
					this.dataGridStages.CurrentCell = this.dataGridStages.Rows[selectIndex].Cells[this.colStageName.Index];
			}
			finally
			{
				this.loading = false;
			}
			UpdateMoveButtons();
		}

		private void SetStagesDirty(bool dirty)
		{
			this.buttonSaveStages.Enabled = dirty;
		}

		private int SelectedStageIndex => this.dataGridStages.CurrentRow?.Index ?? -1;

		private void UpdateMoveButtons()
		{
			var index = this.SelectedStageIndex;
			var open = this.stages.Count(s => !s.IsClosed);
			var movable = index >= 0 && index < this.stages.Count && !this.stages[index].IsClosed;
			this.buttonMoveUp.Enabled = movable && index > 0;
			this.buttonMoveDown.Enabled = movable && index < open - 1;
		}

		private void MoveStage(int delta)
		{
			if (!this.dataGridStages.EndEdit())
				return;

			var index = this.SelectedStageIndex;
			var target = index + delta;
			var open = this.stages.Count(s => !s.IsClosed);
			if (index < 0 || target < 0 || target >= open || this.stages[index].IsClosed)
				return;

			var stage = this.stages[index];
			this.stages.RemoveAt(index);
			this.stages.Insert(target, stage);
			BindStages(target);
			SetStagesDirty(true);
		}

		private void buttonMoveUp_Click(object sender, EventArgs e)
		{
			MoveStage(-1);
		}

		private void buttonMoveDown_Click(object sender, EventArgs e)
		{
			MoveStage(1);
		}

		private void buttonSaveStages_Click(object sender, EventArgs e)
		{
			if (!this.dataGridStages.EndEdit())
				return;

			var updated = 0;
			if (Notify.Try(() => updated = SettingsService.SaveStages(this.stages), "Saving the stages"))
			{
				Notify.Success(updated > 0
					? $"Stages saved. {updated} open deal{(updated == 1 ? "" : "s")} got the new probability."
					: "Stages saved.");
				LoadStages();
			}
		}

		private void dataGridStages_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
		{
			if (e.RowIndex < 0 || e.ColumnIndex != this.colStageKind.Index)
				return;

			switch (e.Value as string)
			{
				case "Won": e.CellStyle.ForeColor = Tone.Success.ToColor(); break;
				case "Lost": e.CellStyle.ForeColor = Tone.Danger.ToColor(); break;
				default: e.CellStyle.ForeColor = Rc.Subtle; break;
			}
		}

		private void dataGridStages_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
		{
			if (this.loading || e.RowIndex < 0)
				return;

			var column = this.dataGridStages.Columns[e.ColumnIndex];
			var text = Convert.ToString(e.FormattedValue)?.Trim() ?? "";
			var row = this.dataGridStages.Rows[e.RowIndex];

			if (column == this.colStageProbability)
			{
				if (!int.TryParse(text.TrimEnd('%').Trim(), out var value) || value < 0 || value > 100)
				{
					row.ErrorText = "Enter a probability between 0 and 100.";
					Notify.Warning(row.ErrorText);
					e.Cancel = true;
					return;
				}
			}
			else if (column == this.colStageName && text.Length == 0)
			{
				row.ErrorText = "Enter a name for the stage.";
				Notify.Warning(row.ErrorText);
				e.Cancel = true;
				return;
			}
			row.ErrorText = "";
		}

		private void dataGridStages_CellValueChanged(object sender, DataGridViewCellEventArgs e)
		{
			if (this.loading || e.RowIndex < 0)
				return;

			// the grid shows the same StageRow objects: the edit is already in this.stages.
			SetStagesDirty(true);
		}

		private void dataGridStages_CurrentCellChanged(object sender, EventArgs e)
		{
			UpdateMoveButtons();
		}

		#endregion

		#region Tags

		private void LoadTags()
		{
			List<TagRow> tags = null;
			if (!Notify.Try(() => tags = SettingsService.Tags(), "Loading the tags"))
				return;

			this.dataGridTags.DataSource = tags;
			this.labelTagsTitle.Text = $"Tags ({tags.Count})";
		}

		private void buttonAddTag_Click(object sender, EventArgs e)
		{
			var name = this.textNewTag.Text.Trim();
			if (name.Length == 0)
			{
				Notify.Warning("Enter a tag name.");
				this.textNewTag.Focus();
				return;
			}

			if (Notify.Try(() => SettingsService.AddTag(name), "Adding the tag"))
			{
				Notify.Success($"Tag \"{name}\" added.");
				this.textNewTag.Text = "";
				LoadTags();
			}
		}

		private void textNewTag_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Enter)
			{
				buttonAddTag_Click(sender, e);
			}
		}

		private void buttonRemoveTag_Click(object sender, EventArgs e)
		{
			var tag = GridHelper.Current<TagRow>(this.dataGridTags);
			if (tag == null || !SettingsService.CanEditSettings)
				return;

			var message = tag.Usage == 0
				? $"Remove the tag \"{tag.Name}\"?"
				: $"Remove the tag \"{tag.Name}\"? It is taken off {tag.Companies} companies and {tag.Contacts} contacts.";
			if (!ConfirmDialog.Ask("Remove tag", message, "Remove"))
				return;

			if (Notify.Try(() => SettingsService.RemoveTag(tag.Id), "Removing the tag"))
			{
				Notify.Success($"Tag \"{tag.Name}\" removed.");
				LoadTags();
			}
		}

		private void dataGridTags_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
		{
			var tag = GridHelper.RowAt<TagRow>(this.dataGridTags, e.RowIndex);
			if (tag != null && tag.Usage == 0)
				e.CellStyle.ForeColor = Rc.Subtle;
		}

		private void dataGridTags_KeyDown(object sender, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Delete)
			{
				e.Handled = true;
				buttonRemoveTag_Click(sender, e);
			}
		}

		#endregion

		#region Demo data

		private void buttonResetDemo_Click(object sender, EventArgs e)
		{
			if (!ConfirmDialog.Ask("Reset demo data",
				"All companies, contacts, deals, activities, tasks and users go back to the sample data. Every change made so far is lost.",
				"Reset"))
				return;

			if (Notify.Try(() => SettingsService.ResetDemoData(), "Resetting the demo data"))
			{
				// the seeded users get the same ids again: stay signed in when the user still exists.
				CurrentUser.Refresh();
				Notify.Success("Demo data reset.");
				Navigator.Reload();
			}
		}

		#endregion
	}
}
